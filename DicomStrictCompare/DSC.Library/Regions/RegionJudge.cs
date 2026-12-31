using System;
using System.Collections.Generic;
using System.Linq;
using DSC.Library.Profiles;

namespace DSC.Library.Regions
{
    public enum RegionVerdict
    {
        /// <summary>The region has no points, or the preset gives it no tolerance: reported only.</summary>
        NotJudged = 0,
        Pass,
        Fail,
    }

    /// <summary>
    /// What one region of one curve came to. <paramref name="Worst"/> is the number judged: the largest difference, sign
    /// kept, in the region's own unit (<paramref name="Unit"/>).
    /// </summary>
    /// <param name="Points">Reference points in the region that could be compared.</param>
    /// <param name="Mean">The mean of the signed differences; null for a distance.</param>
    /// <param name="OverRecommended">Points beyond the tolerance judged (the site's, or the report's recommended one).</param>
    /// <param name="OverHard">Points beyond the report's hard limit, when it has one.</param>
    /// <param name="WorstAtMm">Where the worst point is, in the curve's positions.</param>
    public sealed record RegionResult(CurveRegion Region, string Unit, int Points, double? Worst, double? Mean, int OverRecommended,
        int OverHard, double? WorstAtMm, RegionLimit? Limit, RegionVerdict Verdict)
    {
        public override string ToString() => Points == 0 ? $"{Region}: no points"
            : FormattableString.Invariant($"{Region}: {Worst:+0.00;-0.00} {Unit} at {WorstAtMm:0.#} mm over {Points} points")
              + (Limit is { } l ? FormattableString.Invariant($", limit {l.Judged:0.##}: {Verdict.ToString().ToLowerInvariant()}") : ", not judged");
    }

    /// <summary>A field edge on both curves: where each crosses 50%, and each one's 80% to 20% width.</summary>
    /// <param name="ShiftMm">Evaluated edge less reference edge, in mm; null when either curve ends before its edge.</param>
    public sealed record EdgeComparison(string Side, double ReferenceEdgeMm, double? EvaluatedEdgeMm, double? ShiftMm, double? ReferenceWidth8020Mm, double? EvaluatedWidth8020Mm);

    /// <summary>Every region of one pair of curves, and the worst verdict among those judged.</summary>
    public sealed record RegionReport(RegionPreset Preset, IReadOnlyList<RegionResult> Regions, IReadOnlyList<EdgeComparison> Edges, int NotCompared, IReadOnlyList<string> Notes)
    {
        public RegionResult? this[CurveRegion region] => Regions.FirstOrDefault(r => r.Region == region);

        /// <summary>A profile: the sides of the field whose edge both curves reach and whose penumbra was judged. Null for a depth dose.</summary>
        public (bool Low, bool High)? EdgesJudged { get; init; }

        /// <summary>Fail when any judged region fails, pass when at least one was judged and none failed.</summary>
        public RegionVerdict Verdict => Regions.Any(r => r.Verdict == RegionVerdict.Fail) ? RegionVerdict.Fail
            : Regions.Any(r => r.Verdict == RegionVerdict.Pass) ? RegionVerdict.Pass : RegionVerdict.NotJudged;
    }

    /// <summary>
    /// Judges each region of a pair of curves by its own quantity (D54, stage 1): a percentage of the local dose in the
    /// high-dose region, a distance in mm in the penumbra and the build-up, a percentage of the field's maximum in the tail.
    /// The shoulder and whatever lies beyond the tail are reported and never judged.
    /// The reference's points are the ones judged, as everywhere in DSC. It adds to the pass rate; it changes none of it.
    /// <para>
    /// The distance is a true distance to agreement, exact along a line: from each reference point, how far along the
    /// curve the evaluated curve (straight between its samples) has that same dose, on the same side of the field.
    /// </para>
    /// </summary>
    public static class RegionJudge
    {
        /// <summary>
        /// The regions of one compared pair, as a comparison holds it: the measured and calculated curves, already normalized
        /// alike, and which of them is the reference. A depth dose is judged as one, anything else as a profile across the
        /// beam, at the scan's own positions. Null, with the reason, for what stage 1 leaves on the pass rate alone:
        /// electron beams (MPPG gives them one 3%/3 mm line and no regions) and curves of unknown kind.
        /// </summary>
        /// <param name="doseEndMm">A depth dose: the deepest position the calculated dose reaches; null when neither side is one.</param>
        /// <param name="measuredReach">How far each side went before both were cut to their overlap, so the notes can name the one that ended.</param>
        public static RegionReport? Of(Profile measured, Profile calculated, ProfileReference referenceSide, RegionPreset preset, out string? notJudged, double? doseEndMm = null,
            CurveReach? measuredReach = null, CurveReach? calculatedReach = null)
        {
            if (measured is null) throw new ArgumentNullException(nameof(measured));
            if (calculated is null) throw new ArgumentNullException(nameof(calculated));
            if (preset is null) throw new ArgumentNullException(nameof(preset));
            notJudged = measured.Beam.Modality == Modality.Electron ? "electron beam: the report gives no regions for it"
                : measured.Scan.CurveType == CurveType.Unknown ? "the curve's kind is unknown"
                : null;
            if (notJudged is not null) return null;
            var (reference, evaluated) = referenceSide == ProfileReference.Measured ? (measured, calculated) : (calculated, measured);
            try
            {
                var (r, e) = (ProfileLine.From(reference), ProfileLine.From(evaluated));
                (CurveReach, CurveReach)? reach = measuredReach is null || calculatedReach is null ? null
                    : referenceSide == ProfileReference.Measured ? (measuredReach, calculatedReach) : (calculatedReach, measuredReach);
                return measured.Scan.CurveType == CurveType.Pdd ? DepthDose(r, e, preset, doseEndMm) : Profile(r, e, preset, reach: reach);
            }
            catch (Exception ex) when (ex is ArgumentException or InvalidOperationException)
            {
                // A curve the rules can't sort (too few points, no field) is passed by, as the profile metrics pass it by.
                notJudged = ex.Message;
                return null;
            }
        }

        /// <summary>A profile across the beam. Both curves must be on one scale already (as a comparison normalizes them).</summary>
        public static RegionReport Profile(ProfileLine reference, ProfileLine evaluated, RegionPreset preset, double caxPosition = 0,
            (CurveReach Reference, CurveReach Evaluated)? reach = null)
        {
            if (evaluated is null) throw new ArgumentNullException(nameof(evaluated));
            var map = CurveRegions.OfProfile(reference, preset, caxPosition, reach);
            var notes = new List<string>(map.Notes);
            double max = reference.Values.Max();

            var high = new Tally(CurveRegion.HighDose, "% of local dose", preset.HighDoseLocalPercent);
            var shoulder = new Tally(CurveRegion.Shoulder, "% of local dose", null);
            var penumbra = new Tally(CurveRegion.Penumbra, "mm", preset.PenumbraDistanceMm);
            var tail = new Tally(CurveRegion.LowDoseTail, "% of maximum", preset.TailPercentOfMaximum);
            var beyond = new Tally(CurveRegion.BeyondTail, "% of maximum", null);
            int notCompared = 0, unreached = 0;
            bool lowSide = false, highSide = false;   // a penumbra point judged there

            for (int i = 0; i < reference.Count; i++)
            {
                double x = reference.Positions[i], r = reference.Values[i];
                if (x < evaluated.Positions[0] || x > evaluated.Positions[^1]) { notCompared++; continue; }
                double e = evaluated.ValueAt(x);
                switch (map.Regions[i])
                {
                    case CurveRegion.HighDose:
                        if (r > 0) high.Add(100 * (e - r) / r, x); else notCompared++;
                        break;
                    case CurveRegion.Shoulder:
                        if (r > 0) shoulder.Add(100 * (e - r) / r, x); else notCompared++;
                        break;
                    case CurveRegion.Penumbra:
                        // Search this side of the field only, so one edge is never matched with the other.
                        bool leftSide = x < map.Centre;
                        double? d = SignedDistance(evaluated, x, r, leftSide ? double.NegativeInfinity : map.Centre, leftSide ? map.Centre : double.PositiveInfinity);
                        if (d is { } found) { penumbra.Add(found, x); lowSide |= leftSide; highSide |= !leftSide; }
                        else { unreached++; notCompared++; }
                        break;
                    case CurveRegion.LowDoseTail:
                        tail.Add(100 * (e - r) / max, x);
                        break;
                    case CurveRegion.BeyondTail:
                        beyond.Add(100 * (e - r) / max, x);
                        break;
                }
            }
            if (unreached > 0) notes.Add($"{unreached} penumbra point(s) have a dose the evaluated curve never takes on that side: not counted");

            var edges = new List<EdgeComparison>();
            ProfileRegionMap? other = null;
            try { other = CurveRegions.OfProfile(evaluated, preset, caxPosition); }
            catch (InvalidOperationException ex) { notes.Add("the evaluated curve's field edges weren't found: " + ex.Message); }
            edges.Add(Edge("low-position", map.Left, other?.Left));
            edges.Add(Edge("high-position", map.Right, other?.Right));
            foreach (var (side, own, evaluatedSide) in new[] { ("low", map.Left, other?.Left), ("high", map.Right, other?.Right) })
                if (own.EdgeReached && evaluatedSide is { EdgeReached: false })
                    notes.Add($"the evaluated curve ends before its field edge on the {side}-position side: no edge shift there");

            return new RegionReport(preset, new[] { high.Result(), shoulder.Result(), penumbra.Result(), tail.Result(), beyond.Result() }, edges, notCompared, notes)
            {
                EdgesJudged = (lowSide && edges[0].ShiftMm is not null, highSide && edges[1].ShiftMm is not null),
            };
        }

        /// <summary>
        /// A depth dose: the build-up by distance, and everything from the depth of maximum on as a percentage of the local
        /// dose. MPPG gives the build-up no tolerance, so under its presets that region is reported and not judged. Points
        /// within the preset's distance of <paramref name="doseEndMm"/>, where a calculated dose drops off, are left out.
        /// </summary>
        public static RegionReport DepthDose(ProfileLine reference, ProfileLine evaluated, RegionPreset preset, double? doseEndMm = null)
        {
            if (evaluated is null) throw new ArgumentNullException(nameof(evaluated));
            if (preset is null) throw new ArgumentNullException(nameof(preset));
            var map = CurveRegions.OfDepthDose(reference);
            var notes = new List<string>();

            var buildup = new Tally(CurveRegion.Buildup, "mm", preset.BuildupDistanceMm);
            var high = new Tally(CurveRegion.HighDose, "% of local dose", preset.HighDoseLocalPercent);
            // The evaluated curve's own rise: a build-up point is matched on the rising side only.
            int eMax = 0;
            for (int i = 1; i < evaluated.Count; i++) if (evaluated.Values[i] > evaluated.Values[eMax]) eMax = i;
            int notCompared = 0, unreached = 0, nearEnd = 0;

            for (int i = 0; i < reference.Count; i++)
            {
                double x = reference.Positions[i], r = reference.Values[i];
                if (x < evaluated.Positions[0] || x > evaluated.Positions[^1]) { notCompared++; continue; }
                if (doseEndMm is { } doseEnd && x > doseEnd - preset.DepthDoseEndMm + CurveRegions.Slack) { nearEnd++; notCompared++; continue; }
                if (map.Regions[i] == CurveRegion.Buildup)
                {
                    double? d = SignedDistance(evaluated, x, r, double.NegativeInfinity, evaluated.Positions[eMax]);
                    if (d is { } found) buildup.Add(found, x); else { unreached++; notCompared++; }
                }
                else if (r > 0) high.Add(100 * (evaluated.ValueAt(x) - r) / r, x);
                else notCompared++;
            }
            if (unreached > 0) notes.Add($"{unreached} build-up point(s) have a dose the evaluated curve never takes before its maximum: not counted");
            if (nearEnd > 0) notes.Add(FormattableString.Invariant($"{nearEnd} point(s) in the last {preset.DepthDoseEndMm:0.#} mm of the calculated dose: not judged"));
            if (preset.BuildupDistanceMm is null) notes.Add($"{preset.Name} gives the build-up no tolerance: reported, not judged");

            return new RegionReport(preset, new[] { buildup.Result(), high.Result() }, Array.Empty<EdgeComparison>(), notCompared, notes);
        }

        private static EdgeComparison Edge(string side, FieldSide reference, FieldSide? evaluated) =>
            new(side, reference.Edge, evaluated?.Edge, evaluated is { EdgeReached: true } e && reference.EdgeReached ? e.Edge - reference.Edge : null, reference.Width8020, evaluated?.Width8020);

        /// <summary>
        /// From position <paramref name="x"/>, the nearest place between <paramref name="from"/> and <paramref name="to"/>
        /// where <paramref name="curve"/>, straight between its samples, has the value <paramref name="level"/>: that place
        /// less <paramref name="x"/>, in mm, so positive is toward higher positions. Null when it never has it there.
        /// </summary>
        internal static double? SignedDistance(ProfileLine curve, double x, double level, double from, double to)
        {
            double? best = null;
            void Offer(double at)
            {
                if (at < from - CurveRegions.Slack || at > to + CurveRegions.Slack) return;
                double d = at - x;
                if (best is null || Math.Abs(d) < Math.Abs(best.Value)) best = d;
            }
            for (int i = 0; i + 1 < curve.Count; i++)
            {
                double x0 = curve.Positions[i], x1 = curve.Positions[i + 1];
                if (x1 < from || x0 > to) continue;
                double v0 = curve.Values[i], v1 = curve.Values[i + 1];
                if ((level < v0 && level < v1) || (level > v0 && level > v1)) continue;
                if (v0 == v1)
                {
                    // A flat stretch at the level: its nearest point, kept inside the limits.
                    double lo = Math.Max(x0, from), hi = Math.Min(x1, to);
                    if (lo <= hi) Offer(Math.Clamp(x, lo, hi));
                }
                else Offer(x0 + (level - v0) * (x1 - x0) / (v1 - v0));
            }
            return best;
        }

        /// <summary>One region's running count: the worst difference by size, sign kept, and how many are over each limit.</summary>
        private sealed class Tally
        {
            private readonly CurveRegion _region;
            private readonly string _unit;
            private readonly RegionLimit? _limit;
            private int _points, _overRecommended, _overHard;
            private double _sum, _worst, _worstAt;
            private readonly bool _mean;

            public Tally(CurveRegion region, string unit, RegionLimit? limit)
            {
                (_region, _unit, _limit) = (region, unit, limit);
                _mean = unit != "mm";
            }

            public void Add(double value, double at)
            {
                _points++;
                _sum += value;
                if (_points == 1 || Math.Abs(value) > Math.Abs(_worst)) (_worst, _worstAt) = (value, at);
                // The slack keeps a difference built to sit exactly on a limit from failing by rounding.
                if (_limit is { } l && Math.Abs(value) > l.Judged + CurveRegions.Slack) _overRecommended++;
                if (_limit?.Hard is { } h && Math.Abs(value) > h + CurveRegions.Slack) _overHard++;
            }

            public RegionResult Result() => _points == 0
                ? new RegionResult(_region, _unit, 0, null, null, 0, 0, null, _limit, RegionVerdict.NotJudged)
                : new RegionResult(_region, _unit, _points, _worst, _mean ? _sum / _points : null, _overRecommended, _overHard, _worstAt, _limit,
                    _limit is null ? RegionVerdict.NotJudged : _overRecommended > 0 ? RegionVerdict.Fail : RegionVerdict.Pass);
        }
    }
}
