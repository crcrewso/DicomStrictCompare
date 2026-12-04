using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using DSC.Library.Results.DICOM;

namespace DSC.Library.Matching
{
    /// <summary>
    /// Pairs doses by what their beams deliver, as <see cref="BeamMatchSettings"/> chooses (DM2, crcrewso 2026-12-04).
    /// Each evaluated dose is tried against the reference doses on every parameter in use; one that pairs with nothing is
    /// tried again without the lowest parameter that needn't match, and so on. A pair found that way carries a note saying
    /// what was left out.
    /// </summary>
    public static class BeamParameterMatcher
    {
        private static readonly CultureInfo Ci = CultureInfo.InvariantCulture;

        public static DoseMatchResult Match(IEnumerable<RTDoseWithPlan> reference, IEnumerable<RTDoseWithPlan> evaluated,
            BeamMatchSettings settings, Func<RTDoseWithPlan, string?>? referenceAlgorithm = null,
            Func<RTDoseWithPlan, string?>? evaluatedAlgorithm = null, NameAliases? machines = null, NameAliases? energies = null)
        {
            ArgumentNullException.ThrowIfNull(reference);
            ArgumentNullException.ThrowIfNull(evaluated);
            ArgumentNullException.ThrowIfNull(settings);
            var unmatchedReference = new List<UnmatchedDose>();
            var unmatchedEvaluated = new List<UnmatchedDose>();
            var ambiguous = new List<string>();
            machines ??= NameAliases.None;
            energies ??= NameAliases.None;
            var refs = Facts(reference, referenceAlgorithm, machines, energies, unmatchedReference);
            var evals = Facts(evaluated, evaluatedAlgorithm, machines, energies, unmatchedEvaluated);
            bool mlcForJaws = settings.Pairing == BeamPairing.ManyToMany && settings[BeamParameter.Jaws] is { Use: true, Loose: true };
            var used = settings.Options.Where(o => o.Use).Select(o => o.Parameter).ToArray();

            var pairs = new List<MatchedDosePair>();
            var paired = new HashSet<BeamFacts>();
            var remaining = evals.OrderBy(e => e.Path, StringComparer.Ordinal).ToList();
            foreach (var level in settings.Levels())
            {
                if (remaining.Count == 0) break;
                var exact = level.Where(IsExact).ToArray();
                var buckets = refs.GroupBy(r => r.ExactKey(exact, settings)).ToDictionary(g => g.Key, g => g.ToArray());
                var dropped = used.Except(level).ToArray();
                var matched = new List<BeamFacts>();
                foreach (var e in remaining)
                {
                    if (!buckets.TryGetValue(e.ExactKey(exact, settings), out var bucket)) continue;
                    var candidates = bucket.Where(r => level.All(p => IsExact(p) || Agrees(p, r, e, settings, mlcForJaws))).ToArray();
                    if (candidates.Length == 0) continue;
                    matched.Add(e);
                    if (settings.Pairing == BeamPairing.ManyToMany)
                    {
                        foreach (var r in candidates) { pairs.Add(Pair(r, e, dropped, settings, mlcForJaws)); paired.Add(r); }
                        continue;
                    }
                    // Many to one: the closest reference, then the one whose names and grid agree, then by path.
                    var ranked = candidates.OrderBy(r => Distance(r, e, used, settings))
                        .ThenByDescending(r => r.Same(e)).ThenBy(r => r.Path, StringComparer.Ordinal).ToArray();
                    var best = ranked[0];
                    if (ranked.Length > 1 && Distance(ranked[1], e, used, settings) == Distance(best, e, used, settings) && ranked[1].Same(e) == best.Same(e))
                        ambiguous.Add($"evaluated: {e.File} matched {ranked.Length} reference doses equally; {best.File} kept");
                    pairs.Add(Pair(best, e, dropped, settings, mlcForJaws));
                    paired.Add(best);
                }
                remaining = remaining.Except(matched).ToList();
            }

            string must = string.Join(", ", settings.Options.Where(o => o.Use && o.MustMatch).Select(o => Name(o.Parameter)));
            foreach (var e in remaining)
                unmatchedEvaluated.Add(new UnmatchedDose(e.Dose, $"no reference dose matches it, even on {must} alone"));
            foreach (var r in refs.Where(r => !paired.Contains(r)).OrderBy(r => r.Path, StringComparer.Ordinal))
                unmatchedReference.Add(new UnmatchedDose(r.Dose, "no evaluated dose was matched to it"));
            return new DoseMatchResult(DoseMatchStrategy.BeamParameters, pairs, unmatchedReference, unmatchedEvaluated, ambiguous);
        }

        /// <summary>A parameter's name as the pop-up and the notes say it.</summary>
        public static string Name(BeamParameter p) => p switch
        {
            BeamParameter.ImageSet => "image set",
            BeamParameter.Energy => "radiation type and energy",
            BeamParameter.Gantry => "gantry",
            BeamParameter.Collimator => "collimator",
            BeamParameter.Couch => "couch",
            BeamParameter.Jaws => "jaws",
            BeamParameter.Mlc => "MLC leaves",
            BeamParameter.Wedge => "wedge",
            BeamParameter.Applicator => "applicator",
            BeamParameter.Blocks => "blocks",
            BeamParameter.Isocentre => "isocentre",
            BeamParameter.IsocentreDepth => "isocentre depth on the CAX",
            BeamParameter.MonitorUnits => "MU",
            BeamParameter.Grid => "dose grid spacing",
            BeamParameter.Algorithm => "algorithm",
            BeamParameter.Machine => "machine name",
            BeamParameter.PlanLabel => "plan label",
            BeamParameter.BeamName => "beam name",
            _ => p.ToString(),
        };

        /// <summary>An evaluated name with a trailing number taken off: "Plan-01", "Plan02", "Plan 3" give "Plan".</summary>
        public static string WithoutTrailingNumber(string name) => Regex.Replace(name, @"[\s_\-.]*\d+$", "");

        private static MatchedDosePair Pair(BeamFacts r, BeamFacts e, BeamParameter[] dropped, BeamMatchSettings s, bool mlcForJaws)
        {
            var notes = new List<string>();
            if (dropped.Length > 0) notes.Add("without " + string.Join(", ", dropped.Select(Name)));
            if (mlcForJaws && !(Agrees(BeamParameter.Jaws, r, e, s, false) && (!s[BeamParameter.Mlc].Use || Agrees(BeamParameter.Mlc, r, e, s, false))))
                notes.Add("MLC field for jaws");
            double scale = MuScale(r.MonitorUnits, e.MonitorUnits, s);
            if (scale != 1)
                notes.Add(string.Create(Ci, $"scaled × {scale:0.0000} (MU {r.MonitorUnits:0.##}/{e.MonitorUnits:0.##})"));
            var key = DoseMatchKey.ForBeamPair($"{r.Path} = {e.Path}", notes.Count == 0 ? null : string.Join("; ", notes));
            return new MatchedDosePair(key, r.Dose, e.Dose) { DoseScale = scale };
        }

        /// <summary>
        /// DM3: reference MU / evaluated MU when <see cref="BeamMatchSettings.ScaleByMu"/> is on and both are known, positive
        /// and differ by more than 0.001 MU; otherwise 1.
        /// </summary>
        internal static double MuScale(double? reference, double? evaluated, BeamMatchSettings s) =>
            s.ScaleByMu && reference is > 0 && evaluated is > 0 && Math.Abs(reference.Value - evaluated.Value) > 1e-3
                ? reference.Value / evaluated.Value : 1;

        private static bool IsExact(BeamParameter p) => p is BeamParameter.ImageSet or BeamParameter.Energy or BeamParameter.Wedge
            or BeamParameter.Applicator or BeamParameter.Blocks or BeamParameter.Algorithm or BeamParameter.Machine;

        /// <summary>Whether reference and evaluated agree on a parameter that has a tolerance or a loose choice.</summary>
        internal static bool Agrees(BeamParameter p, BeamFacts r, BeamFacts e, BeamMatchSettings s, bool mlcForJaws)
        {
            double tol = s[p].Tolerance ?? 0;
            switch (p)
            {
                case BeamParameter.Gantry:
                    return Angle(r.Gantry, e.Gantry, tol) && r.ArcDirection == e.ArcDirection && Angle(r.ArcEnd, e.ArcEnd, tol);
                case BeamParameter.Collimator: return Angle(r.Collimator, e.Collimator, tol);
                case BeamParameter.Couch: return Angle(r.Couch, e.Couch, tol);
                case BeamParameter.Jaws:
                    return Within(r.Jaws, e.Jaws, tol) || (mlcForJaws && MlcStandsForJaws(r, e, tol));
                case BeamParameter.Mlc:
                    if (r.Leaves is null || e.Leaves is null)
                        return (r.Leaves is null && e.Leaves is null) || (mlcForJaws && MlcStandsForJaws(r, e, s[BeamParameter.Jaws].Tolerance ?? 0));
                    if (r.Leaves.Length != e.Leaves.Length) return (mlcForJaws && MlcStandsForJaws(r, e, s[BeamParameter.Jaws].Tolerance ?? 0));
                    for (int i = 0; i < r.Leaves.Length; i++)
                    {
                        if (Math.Abs(r.Weights[i] - e.Weights[i]) > 1e-4 || !Within(r.Leaves[i], e.Leaves[i], tol))
                            return mlcForJaws && MlcStandsForJaws(r, e, s[BeamParameter.Jaws].Tolerance ?? 0);
                    }
                    return true;
                case BeamParameter.Isocentre:
                    if (r.Isocentre is null || e.Isocentre is null) return r.Isocentre is null && e.Isocentre is null;
                    double d2 = 0;
                    for (int i = 0; i < 3; i++) d2 += (r.Isocentre[i] - e.Isocentre[i]) * (r.Isocentre[i] - e.Isocentre[i]);
                    return Math.Sqrt(d2) <= tol + 1e-9;
                case BeamParameter.MonitorUnits: return Near(r.MonitorUnits, e.MonitorUnits, tol);
                case BeamParameter.IsocentreDepth: return Near(r.IsocentreDepth.Value, e.IsocentreDepth.Value, tol);
                case BeamParameter.Grid: return Within(r.Grid, e.Grid, tol);
                case BeamParameter.PlanLabel: return Name(r.PlanLabel, e.PlanLabel, s[p].Loose);
                case BeamParameter.BeamName: return Name(r.BeamName, e.BeamName, s[p].Loose);
                default: return true;   // the exact ones are compared through ExactKey
            }

            static bool Name(string? r, string? e, bool loose) =>
                r is not null && e is not null && (r == e || (loose && WithoutTrailingNumber(e) == r));
        }

        /// <summary>
        /// The reference field is shaped by its jaws (no MLC, or the MLC open to the jaws), the evaluated one by a static,
        /// rectangular MLC opening, and the two openings agree to the tolerance on every edge (crcrewso, 2026-12-04).
        /// </summary>
        private static bool MlcStandsForJaws(BeamFacts r, BeamFacts e, double tol) =>
            r.Jaws is { Length: 4 } jaws && r.JawShaped(tol) && e.MlcOpening is { } opening && !e.JawShaped(tol) && Within(jaws, opening, tol);

        /// <summary>How far apart two beams are over the parameters in use, each difference over its tolerance.</summary>
        private static double Distance(BeamFacts r, BeamFacts e, BeamParameter[] used, BeamMatchSettings s)
        {
            double sum = 0;
            foreach (var p in used)
            {
                double scale = Math.Max(s[p].Tolerance ?? 1, 1e-3);
                double? d = p switch
                {
                    BeamParameter.Gantry => AngleDiff(r.Gantry, e.Gantry),
                    BeamParameter.Collimator => AngleDiff(r.Collimator, e.Collimator),
                    BeamParameter.Couch => AngleDiff(r.Couch, e.Couch),
                    BeamParameter.Jaws => MaxDiff(r.Jaws, e.Jaws),
                    BeamParameter.Isocentre => r.Isocentre is { } a && e.Isocentre is { } b
                        ? Math.Sqrt(a.Zip(b, (x, y) => (x - y) * (x - y)).Sum()) : null,
                    BeamParameter.MonitorUnits => r.MonitorUnits is { } x && e.MonitorUnits is { } y ? Math.Abs(x - y) : null,
                    BeamParameter.IsocentreDepth => r.IsocentreDepth.Value is { } x && e.IsocentreDepth.Value is { } y ? Math.Abs(x - y) : null,
                    BeamParameter.Grid => MaxDiff(r.Grid, e.Grid),
                    _ => 0,
                };
                sum += d is { } v ? v / scale : 1e3;
            }
            return Math.Round(sum, 9);
        }

        private static double? AngleDiff(double? a, double? b)
        {
            if (a is null || b is null) return a is null && b is null ? 0 : null;
            double d = Math.Abs(a.Value - b.Value) % 360;
            return Math.Min(d, 360 - d);
        }

        private static bool Angle(double? a, double? b, double tol) => AngleDiff(a, b) is { } d && d <= tol + 1e-9;

        private static bool Near(double? a, double? b, double tol) =>
            a is null || b is null ? a is null && b is null : Math.Abs(a.Value - b.Value) <= tol + 1e-9;

        private static double? MaxDiff(double[]? a, double[]? b) =>
            a is null || b is null ? (a is null && b is null ? 0 : null)
            : a.Length != b.Length ? null : a.Zip(b, (x, y) => Math.Abs(x - y)).DefaultIfEmpty(0).Max();

        private static bool Within(double[]? a, double[]? b, double tol) => MaxDiff(a, b) is { } d && d <= tol + 1e-9;

        private static List<BeamFacts> Facts(IEnumerable<RTDoseWithPlan> doses, Func<RTDoseWithPlan, string?>? algorithm, NameAliases machines, NameAliases energies,
            List<UnmatchedDose> unmatchable)
        {
            var facts = new List<BeamFacts>();
            foreach (var d in doses)
            {
                if (d.Plan is null || d.Beam is null)
                    unmatchable.Add(new UnmatchedDose(d, "cannot be matched by beam parameters: "
                        + (d.Plan is null ? "the plan was not found" : "the referenced beam was not in the plan")));
                else facts.Add(new BeamFacts(d, algorithm?.Invoke(d), machines, energies));
            }
            return facts;
        }

        /// <summary>What one dose's beam is, read once.</summary>
        internal sealed class BeamFacts
        {
            public RTDoseWithPlan Dose { get; }
            public string Path => Dose.Dose.SourcePath;
            public string File => System.IO.Path.GetFileName(Path);
            public string? ImageSet, Energy, Wedge, Applicator, Blocks, Algorithm, Machine, PlanLabel, BeamName, ArcDirection;
            public double? Gantry, ArcEnd, Collimator, Couch, MonitorUnits;
            /// <summary>X1, X2, Y1, Y2 in mm; null without both pairs.</summary>
            public double[]? Jaws;
            /// <summary>Each control point's leaf positions (MLCX then MLCY), carried forward; null without an MLC.</summary>
            public double[][]? Leaves;
            public double[] Weights = Array.Empty<double>();
            /// <summary>A static, rectangular MLC opening inside the jaws, as X1, X2, Y1, Y2; null otherwise.</summary>
            public double[]? MlcOpening;
            public double[]? Isocentre, Grid;
            /// <summary>The isocentre's depth on the central axis, read from the dose only when asked for.</summary>
            public readonly Lazy<double?> IsocentreDepth;

            public BeamFacts(RTDoseWithPlan dose, string? algorithm, NameAliases machines, NameAliases energies)
            {
                Dose = dose;
                var plan = dose.Plan!;
                var beam = dose.Beam!;
                ImageSet = plan.FrameOfReferenceUID;
                Energy = energies.Of(EnergyName(beam));
                Wedge = string.Join("; ", beam.Wedges.Select(w => $"{w.Type} {F(w.AngleDegrees)} {F(w.OrientationDegrees)}"));
                Applicator = beam.ApplicatorSizeMm is { CrossplaneMm: { } ax, InplaneMm: { } ay } ? $"{F(ax)}x{F(ay)}" : beam.ApplicatorID ?? "";
                Blocks = beam.NumberOfBlocks is > 0 ? $"{beam.NumberOfBlocks} {Hash(beam.BlockOutlines.SelectMany(o => o))}" : "";
                Algorithm = algorithm;
                Machine = machines.Of(beam.TreatmentMachineName);
                PlanLabel = plan.RTPlanLabel;
                BeamName = beam.BeamName;
                Gantry = beam.GantryAngle;
                if (beam.IsArc)
                {
                    ArcDirection = beam.GantryRotationDirection;
                    ArcEnd = beam.ControlPoints.LastOrDefault(cp => cp.GantryAngle is not null)?.GantryAngle;
                }
                Collimator = beam.BeamLimitingDeviceAngle;
                Couch = beam.PatientSupportAngle;
                MonitorUnits = beam.BeamNumber is { } n && plan.MonitorUnitsByBeamNumber.TryGetValue(n, out double mu) ? mu : dose.MonitorUnits;
                if (beam.IsocenterPosition is { Count: 3 } iso) Isocentre = iso.ToArray();
                var jaws = beam.LeafJawPositions;
                if (Pair(jaws, "X") is { } x && Pair(jaws, "Y") is { } y) Jaws = new[] { x.Lo, x.Hi, y.Lo, y.Hi };
                ReadLeaves(beam);
                var position = beam.ReferencedPatientSetupNumber is { } setup && plan.SetupsByNumber.TryGetValue(setup, out var s) ? s : null;
                IsocentreDepth = new Lazy<double?>(() => CentralAxis.IsocentreDepthMm(dose, beam, position));
                var spacing = dose.Dose.PixelSpacing;
                var offsets = dose.Dose.GridFrameOffsetVector;
                if (spacing.Count == 2) Grid = new[] { spacing[1], spacing[0], offsets.Count > 1 ? Math.Abs(offsets[1] - offsets[0]) : 0 };
            }

            /// <summary>The field is shaped by its jaws: no MLC, or an MLC whose opening is the jaws' own.</summary>
            public bool JawShaped(double tol) =>
                Leaves is null || (MlcOpening is { } o && Jaws is { } j && Within(o, j, tol));

            /// <summary>How many of plan label, beam name and grid agree, to prefer a dose's own twin.</summary>
            public int Same(BeamFacts e) => (PlanLabel == e.PlanLabel ? 1 : 0) + (BeamName == e.BeamName ? 1 : 0)
                + (Within(Grid, e.Grid, 1e-6) ? 1 : 0) + (Path == e.Path ? 1 : 0);

            /// <summary>The parameters that match exactly, as one string.</summary>
            public string ExactKey(BeamParameter[] exact, BeamMatchSettings s) => string.Join("|", exact.Select(p => p switch
            {
                BeamParameter.ImageSet => ImageSet,
                BeamParameter.Energy => Energy,
                BeamParameter.Wedge => Wedge,
                BeamParameter.Applicator => Applicator,
                BeamParameter.Blocks => Blocks,
                BeamParameter.Algorithm => Algorithm?.ToUpperInvariant(),
                BeamParameter.Machine => Machine?.ToUpperInvariant(),
                _ => "",
            } ?? "?"));

            private void ReadLeaves(RTPlanBeam beam)
            {
                var cps = beam.ControlPoints;
                if (!cps.Any(cp => cp.Positions.Keys.Any(IsMlc))) return;
                var current = new Dictionary<string, IReadOnlyList<double>>();
                var leaves = new List<double[]>();
                var weights = new List<double>();
                foreach (var cp in cps)
                {
                    foreach (var (k, v) in cp.Positions) if (IsMlc(k)) current[k] = v;
                    leaves.Add(current.OrderBy(kv => kv.Key, StringComparer.Ordinal).SelectMany(kv => kv.Value).ToArray());
                    weights.Add(cp.CumulativeMetersetWeight ?? 0);
                }
                Leaves = leaves.ToArray();
                Weights = weights.ToArray();
                // A static opening: every control point's leaves where the first put them, and no arc.
                bool still = !beam.IsArc && leaves.All(l => l.Length == leaves[0].Length && l.Zip(leaves[0], (a, b) => Math.Abs(a - b)).All(d => d < 0.01));
                if (still && cps[0].Positions.TryGetValue("MLCX", out var mlcx)) MlcOpening = Rectangle(mlcx, beam.MlcxLeafBoundaries);
            }

            /// <summary>The MLCX's opening inside the jaws as X1, X2, Y1, Y2, when every open leaf pair has the same tips.</summary>
            private double[]? Rectangle(IReadOnlyList<double> leaves, IReadOnlyList<double>? boundaries)
            {
                int pairs = leaves.Count / 2;
                if (leaves.Count % 2 != 0 || boundaries is null || boundaries.Count != pairs + 1 || Jaws is not { } j) return null;
                var open = new List<(double A, double B, double Lo, double Hi)>();
                for (int i = 0; i < pairs; i++)
                {
                    double a = Math.Max(leaves[i], j[0]), b = Math.Min(leaves[pairs + i], j[1]);
                    double lo = Math.Max(Math.Min(boundaries[i], boundaries[i + 1]), j[2]), hi = Math.Min(Math.Max(boundaries[i], boundaries[i + 1]), j[3]);
                    if (b - a > 0.1 && hi - lo > 0.1) open.Add((a, b, lo, hi));
                }
                if (open.Count == 0) return null;
                double x1 = open.Min(o => o.A), x2 = open.Max(o => o.B);
                // Rectangular: every open pair reaches both edges (to 0.5 mm).
                if (open.Any(o => o.A - x1 > 0.5 || x2 - o.B > 0.5)) return null;
                return new[] { x1, x2, open.Min(o => o.Lo), open.Max(o => o.Hi) };
            }

            /// <summary>The energy as people write it: 6X, 6FFF, 9E; otherwise the radiation type and energy.</summary>
            public static string EnergyName(RTPlanBeam beam) => beam.RadiationType?.ToUpperInvariant() switch
            {
                "PHOTON" => F(beam.NominalBeamEnergy) + (beam.IsFluenceModeFff == true ? "FFF" : "X"),
                "ELECTRON" => F(beam.NominalBeamEnergy) + "E",
                var other => $"{other} {F(beam.NominalBeamEnergy)}",
            };

            private static bool IsMlc(string key) => key.StartsWith("MLC", StringComparison.Ordinal);

            private static (double Lo, double Hi)? Pair(IReadOnlyDictionary<string, IReadOnlyList<double>> jaws, string axis) =>
                (jaws.TryGetValue("ASYM" + axis, out var p) || jaws.TryGetValue(axis, out p)) && p.Count == 2
                    ? (Math.Min(p[0], p[1]), Math.Max(p[0], p[1])) : null;

            private static string F(double? v) => v is { } d && double.IsFinite(d) ? Math.Round(d, 1).ToString("0.#", Ci) : "?";

            private static string Hash(IEnumerable<double> values) =>
                Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join(",", values.Select(v => F(v))))))[..8];
        }
    }
}
