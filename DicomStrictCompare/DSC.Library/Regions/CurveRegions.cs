using System;
using System.Collections.Generic;
using System.Linq;
using DSC.Library.Profiles;

namespace DSC.Library.Regions
{
    /// <summary>The part of a beam a point of a curve lies in (D54). The names are MPPG 5.b's, with TG-53's build-up.</summary>
    public enum CurveRegion
    {
        /// <summary>Not sorted: the curve has no field the rules can find.</summary>
        Unclassified = 0,
        /// <summary>The central part of the field (a profile), or beyond the depth of maximum (a depth dose).</summary>
        HighDose,
        /// <summary>
        /// Between the central part and the penumbra, where the dose is still above 80% but already falling. Reported,
        /// never judged (crcrewso, 2026-12-30: "ignore the shoulder, and analyze only the penumbra and the flat for now").
        /// </summary>
        Shoulder,
        /// <summary>The field edge: from 80% of the level, or the preset's distance inside the 50% edge when that is nearer, to the preset's distance past it.</summary>
        Penumbra,
        /// <summary>Outside the penumbra, as far as the preset's distance from the field edge.</summary>
        LowDoseTail,
        /// <summary>Farther out than any report gives a tolerance for: reported, never judged.</summary>
        BeyondTail,
        /// <summary>A depth dose from the surface to the depth of maximum.</summary>
        Buildup,
    }

    /// <summary>One side of a profile's field, as the regions see it. Positions in mm, as the curve has them.</summary>
    /// <param name="Edge">Where the curve crosses 50% of the level; the curve's end when it stops before that.</param>
    /// <param name="Inner">The end of the high-dose region on this side; the field's centre when the field is too small to have one.</param>
    /// <param name="High">Where the curve crosses 80% of the level; null when it never does.</param>
    /// <param name="Low">Where it falls to 20% of the level; null when the curve ends first. For the width only: it bounds no region.</param>
    /// <param name="PenumbraStart">The inner end of the penumbra: <paramref name="High"/>, or the preset's distance inside the edge when that is nearer the edge.</param>
    /// <param name="PenumbraEnd">The outer end of the penumbra, where the tail begins: the preset's distance past the edge.</param>
    /// <param name="TailEnd">The outer end of the low-dose tail.</param>
    /// <param name="EdgeReached">False when the curve ends before it falls to 50%: that side has no edge to compare, and no penumbra.</param>
    public sealed record FieldSide(double Edge, double Inner, double? High, double? Low, double PenumbraStart, double PenumbraEnd, double TailEnd, bool EdgeReached = true)
    {
        /// <summary>The 80% to 20% width, in mm; null when either level isn't crossed.</summary>
        public double? Width8020 => High is { } h && Low is { } l ? Math.Abs(l - h) : null;
    }

    /// <summary>
    /// How far a curve goes, before a comparison cuts both to where they overlap, and whether it reaches its own field edge
    /// on each side. It is how a note says which curve ended (FX72). Positions in mm.
    /// </summary>
    public sealed record CurveReach(double Low, double High, bool LowEdge, bool HighEdge)
    {
        /// <summary>Of a scan, whole. A curve too short or flat to have a field counts as reaching no edge.</summary>
        public static CurveReach Of(Profile scan)
        {
            ArgumentNullException.ThrowIfNull(scan);
            var (low, high) = (false, false);
            try { (low, high) = ProfileMetrics.EdgesReached(ProfileLine.From(scan)); }
            catch (Exception ex) when (ex is InvalidOperationException or ArgumentException) { }
            return new CurveReach(scan.PositionRange.Min.Millimetres, scan.PositionRange.Max.Millimetres, low, high);
        }

        /// <summary>Of the dose along a scan: its end where the scan goes on past <paramref name="compared"/>, else farther than the scan.</summary>
        public static CurveReach OfDose(Profile scan, Profile compared)
        {
            ArgumentNullException.ThrowIfNull(scan);
            ArgumentNullException.ThrowIfNull(compared);
            double low = compared.PositionRange.Min.Millimetres, high = compared.PositionRange.Max.Millimetres;
            return new CurveReach(scan.PositionRange.Min.Millimetres < low ? low : double.NegativeInfinity,
                scan.PositionRange.Max.Millimetres > high ? high : double.PositiveInfinity, true, true);
        }

        internal bool Edge(int direction) => direction > 0 ? HighEdge : LowEdge;

        /// <summary>How far it goes on a side, counted outward.</summary>
        internal double Outward(int direction) => direction > 0 ? High : -Low;
    }

    /// <summary>A profile's points sorted into regions, and where the lines were drawn.</summary>
    /// <param name="Level">What the 50%, 80% and 20% are percentages of: the central-axis value when the axis is inside the
    /// field, else the curve's maximum (an off-axis field), as <see cref="ProfileMetrics.FieldEdgeIndices"/> has it.</param>
    public sealed record ProfileRegionMap(CurveRegion[] Regions, double Centre, double Level, FieldSide Left, FieldSide Right, IReadOnlyList<string> Notes)
    {
        public int Count(CurveRegion region) => Regions.Count(r => r == region);
    }

    /// <summary>A depth dose's points sorted into build-up and beyond.</summary>
    public sealed record DepthDoseRegionMap(CurveRegion[] Regions, double DmaxMm);

    /// <summary>
    /// Sorts a curve's points into regions from the reference curve alone (D54, stage 1). Nothing here compares anything:
    /// see <see cref="RegionJudge"/>.
    /// <para>
    /// A profile, by the reference's own field: <b>high dose</b> within the central <see cref="RegionPreset.InnerFieldFraction"/>
    /// of the width between its 50% points, and at least <see cref="RegionPreset.HighDoseInsideEdgeMm"/> inside them;
    /// <b>penumbra</b> from where it falls to 80% of the level, but no farther than <see cref="RegionPreset.PenumbraInsideMm"/>
    /// inside the 50% edge, to <see cref="RegionPreset.PenumbraOutsideMm"/> past it; <b>shoulder</b> whatever lies between
    /// those two; <b>low-dose tail</b> from there to <see cref="RegionPreset.TailBeyondEdgeMm"/> past the edge; the rest
    /// <b>beyond the tail</b>.
    /// Every point gets exactly one region.
    /// </para>
    /// </summary>
    public static class CurveRegions
    {
        /// <summary>Positions this close are the same position: scaled positions carry rounding.</summary>
        internal const double Slack = 1e-9;

        /// <summary>The note of a profile none of whose points are high dose.</summary>
        internal const string TooSmall = "the field is too small to have a high-dose region";

        /// <param name="reach">How far the reference and the evaluated curve went before they were cut to their overlap, for the
        /// notes; null when <paramref name="reference"/> is the whole curve.</param>
        public static ProfileRegionMap OfProfile(ProfileLine reference, RegionPreset preset, double caxPosition = 0, (CurveReach Reference, CurveReach Evaluated)? reach = null)
        {
            if (reference is null) throw new ArgumentNullException(nameof(reference));
            if (preset is null) throw new ArgumentNullException(nameof(preset));
            var notes = new List<string>();

            var (l, r) = ProfileMetrics.FieldEdgeIndices(reference, caxPosition);
            bool axisInField = reference.Positions[l] < caxPosition && reference.Positions[r] > caxPosition;
            double level = axisInField ? reference.ValueAt(caxPosition) : reference.Values.Max();
            if (!(level > 0)) throw new InvalidOperationException("The reference curve has no positive level to take its field from.");
            if (!axisInField) notes.Add("the axis is outside the field, so levels are of the curve's maximum");

            double? leftFound = CrossOutward(reference, l, -1, 0.5 * level), rightFound = CrossOutward(reference, r, +1, 0.5 * level);
            double leftEdge = leftFound ?? reference.Positions[l], rightEdge = rightFound ?? reference.Positions[r];
            double centre = (leftEdge + rightEdge) / 2, half = (rightEdge - leftEdge) / 2;
            if (!(half > 0)) throw new InvalidOperationException("The reference curve has no field: its 50% points coincide.");

            FieldSide Side(int edgeSample, int direction, double edge, bool reached)
            {
                double inner = centre + direction * Math.Max(0, Math.Min(preset.InnerFieldFraction * half, half - preset.HighDoseInsideEdgeMm));
                double? low = CrossOutward(reference, edgeSample, direction, 0.2 * level);
                double? high = CrossInward(reference, edgeSample, direction, 0.8 * level);
                if (!reached)
                {
                    // Nothing outside the high-dose region can be placed without an edge: all of it is shoulder.
                    notes.Add($"{Ended(reach, direction, null)} before the field edge on the {(direction > 0 ? "high" : "low")}-position side: that edge and its penumbra aren't judged");
                    return new FieldSide(edge, inner, null, null, edge + direction, edge + direction, edge + direction, false);
                }
                double cap = edge - direction * preset.PenumbraInsideMm, end = edge + direction * preset.PenumbraOutsideMm;
                double start = high is { } p && Math.Abs(p - edge) < Math.Abs(cap - edge) ? p : cap;
                double last = direction > 0 ? reference.Positions[^1] : reference.Positions[0];
                if (direction > 0 ? last < end : last > end)
                    notes.Add($"{Ended(reach, direction, end)} before the penumbra does on the {(direction > 0 ? "high" : "low")}-position side");
                return new FieldSide(edge, inner, high, low, start, end, edge + direction * preset.TailBeyondEdgeMm);
            }
            var left = Side(l, -1, leftEdge, leftFound is not null);
            var right = Side(r, +1, rightEdge, rightFound is not null);

            bool tooSmall = half <= preset.HighDoseInsideEdgeMm;
            var regions = new CurveRegion[reference.Count];
            for (int i = 0; i < regions.Length; i++)
            {
                double x = reference.Positions[i];
                regions[i] = !tooSmall && x >= left.Inner - Slack && x <= right.Inner + Slack ? CurveRegion.HighDose
                    : (x <= left.Inner + Slack && x > left.PenumbraStart + Slack) || (x >= right.Inner - Slack && x < right.PenumbraStart - Slack) ? CurveRegion.Shoulder
                    : x >= left.PenumbraEnd - Slack && x <= right.PenumbraEnd + Slack ? CurveRegion.Penumbra
                    : x >= left.TailEnd - Slack && x <= right.TailEnd + Slack ? CurveRegion.LowDoseTail
                    : CurveRegion.BeyondTail;
            }
            if (!regions.Contains(CurveRegion.HighDose)) notes.Add(TooSmall);
            return new ProfileRegionMap(regions, centre, level, left, right, notes);
        }

        /// <summary>
        /// "the reference curve ends", "the evaluated curve ends" or "both curves end": the one that ends first on this side,
        /// and the other too when it also ends before <paramref name="needed"/>, or its own field edge when that is null.
        /// </summary>
        private static string Ended((CurveReach Reference, CurveReach Evaluated)? reach, int direction, double? needed)
        {
            if (reach is not { } both) return "the reference curve ends";
            double r = both.Reference.Outward(direction), e = both.Evaluated.Outward(direction);
            bool Short(CurveReach curve) => needed is { } n ? curve.Outward(direction) < direction * n - Slack : !curve.Edge(direction);
            bool reference = r <= e + Slack || Short(both.Reference), evaluated = e <= r + Slack || Short(both.Evaluated);
            return reference && evaluated ? "both curves end" : reference ? "the reference curve ends" : "the evaluated curve ends";
        }

        /// <summary>
        /// A depth dose: <b>build-up</b> from the surface to the depth of the reference's maximum, <b>high dose</b> from
        /// there on. The maximum is the first sample that holds it, as <see cref="DepthDoseMetrics"/> takes it.
        /// </summary>
        public static DepthDoseRegionMap OfDepthDose(ProfileLine reference)
        {
            if (reference is null) throw new ArgumentNullException(nameof(reference));
            int iMax = 0;
            for (int i = 1; i < reference.Count; i++) if (reference.Values[i] > reference.Values[iMax]) iMax = i;
            var regions = new CurveRegion[reference.Count];
            for (int i = 0; i < regions.Length; i++) regions[i] = i < iMax ? CurveRegion.Buildup : CurveRegion.HighDose;
            return new DepthDoseRegionMap(regions, reference.Positions[iMax]);
        }

        /// <summary>
        /// Going outward from a sample at or above <paramref name="level"/>, where the curve first falls to it, found
        /// linearly between samples. Null when the curve ends first.
        /// </summary>
        private static double? CrossOutward(ProfileLine line, int from, int direction, double level)
        {
            for (int i = from; i + direction >= 0 && i + direction < line.Count; i += direction)
            {
                double a = line.Values[i], b = line.Values[i + direction];
                if (b > level) continue;
                if (a <= level) return line.Positions[i];
                return line.Positions[i] + (level - a) * (line.Positions[i + direction] - line.Positions[i]) / (b - a);
            }
            return null;
        }

        /// <summary>
        /// Going inward from the edge sample (the outermost above half the level), where the curve first reaches
        /// <paramref name="level"/>. Null when it never does before the other side of the field.
        /// </summary>
        private static double? CrossInward(ProfileLine line, int from, int direction, double level)
        {
            if (line.Values[from] >= level) return CrossOutward(line, from, direction, level);
            for (int i = from; i - direction >= 0 && i - direction < line.Count; i -= direction)
            {
                double a = line.Values[i], b = line.Values[i - direction];
                if (b < level) continue;
                return line.Positions[i] + (level - a) * (line.Positions[i - direction] - line.Positions[i]) / (b - a);
            }
            return null;
        }
    }
}
