using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using DSC.Library.Results.DICOM;

namespace DSC.Library.Matching
{
    /// <summary>
    /// What a dose's beam delivers, as one string, for matching by beam parameters (crcrewso, 2026-12-03: "prototype a
    /// parameter to parameter match"). Names and UIDs are left out on purpose: two doses pair when their beams would put
    /// out the same radiation in the same place. A prototype: the parts and their rounding are a first guess, to be tried
    /// on real plan sets (see <c>MatchByParametersTests</c>).
    /// <list type="bullet">
    /// <item>The plan's frame of reference: the image set (phantom) it was planned on.</item>
    /// <item>Machine, radiation type, energy and FFF.</item>
    /// <item>Gantry, collimator and couch angles to 0.1°, and an arc's direction and end angle.</item>
    /// <item>Jaws and every control point's leaf positions to 0.1 mm, with the meterset weights (a hash; the count of
    /// control points shown).</item>
    /// <item>Wedge angle, type and orientation (not its ID, which systems name differently); applicator size; blocks.</item>
    /// <item>Isocentre to 1 mm and MU to 0.1: the same field set up elsewhere, or given other MU, is another beam.</item>
    /// </list>
    /// </summary>
    public static class BeamFingerprint
    {
        private static readonly CultureInfo Ci = CultureInfo.InvariantCulture;

        /// <summary>The beam's fingerprint, or null when the dose has no plan or no beam to read.</summary>
        public static string? Of(RTDoseWithPlan dose)
        {
            ArgumentNullException.ThrowIfNull(dose);
            if (dose.Plan is not { } plan || dose.Beam is not { } beam) return null;
            var parts = new List<string>
            {
                // The image set it was planned on, so the same field on two phantoms isn't one beam.
                $"FoR {Short(plan.FrameOfReferenceUID)}",
                beam.TreatmentMachineName ?? "?",
                $"{beam.RadiationType ?? "?"} {F(beam.NominalBeamEnergy, "0.#")}{(beam.IsFluenceModeFff == true ? " FFF" : "")}",
                $"G{F(beam.GantryAngle, "0.0")}" + (beam.IsArc ? $" {beam.GantryRotationDirection}→{F(LastGantry(beam), "0.0")}" : ""),
                $"C{F(beam.BeamLimitingDeviceAngle, "0.0")}",
                $"T{F(beam.PatientSupportAngle, "0.0")}",
            };
            var jaws = beam.LeafJawPositions;
            foreach (var axis in new[] { "X", "Y" })
                if (jaws.FirstOrDefault(kv => kv.Key is var k && (k == axis || k == "ASYM" + axis)).Value is { Count: 2 } j)
                    parts.Add($"{axis} {F(j[0], "0.0")}/{F(j[1], "0.0")}");
            var cps = beam.ControlPoints;
            if (cps.Any(cp => cp.Positions.Keys.Any(k => k.StartsWith("MLC", StringComparison.Ordinal))))
                parts.Add($"MLC {cps.Count} cp {Hash(cps)}");
            foreach (var w in beam.Wedges)
                parts.Add($"wedge {w.Type} {F(w.AngleDegrees, "0.#")}° {F(w.OrientationDegrees, "0")}");
            if (beam.ApplicatorSizeMm is { CrossplaneMm: { } ax, InplaneMm: { } ay }) parts.Add($"applicator {F(ax, "0")}x{F(ay, "0")}");
            if (beam.NumberOfBlocks is > 0) parts.Add($"blocks {beam.NumberOfBlocks} {Hash(beam.BlockOutlines.SelectMany(o => o))}");
            if (beam.IsocenterPosition is { Count: 3 } iso) parts.Add($"iso {F(iso[0], "0")},{F(iso[1], "0")},{F(iso[2], "0")}");
            if (beam.BeamNumber is { } n && plan.MonitorUnitsByBeamNumber.TryGetValue(n, out double mu)) parts.Add($"MU {F(mu, "0.0")}");
            return string.Join(" | ", parts);
        }

        private static string Short(string? uid) => uid is { Length: > 0 } u ? Hex(u) : "?";

        private static double? LastGantry(RTPlanBeam beam) => beam.ControlPoints.LastOrDefault(cp => cp.GantryAngle is not null)?.GantryAngle;

        private static string F(double? v, string format) => v is { } d && double.IsFinite(d) ? (Math.Round(d, 1) + 0.0).ToString(format, Ci) : "?";

        /// <summary>Every control point's weight and positions, rounded to 0.1 mm, as eight hex digits.</summary>
        private static string Hash(IReadOnlyList<RTPlanControlPoint> cps)
        {
            var sb = new StringBuilder();
            foreach (var cp in cps)
            {
                sb.Append(F(cp.CumulativeMetersetWeight, "0.0000")).Append(';');
                foreach (var (type, values) in cp.Positions.OrderBy(kv => kv.Key, StringComparer.Ordinal))
                    sb.Append(type).Append(':').Append(string.Join(",", values.Select(v => F(v, "0.0")))).Append(';');
                sb.Append('|');
            }
            return Hex(sb.ToString());
        }

        private static string Hash(IEnumerable<double> values) => Hex(string.Join(",", values.Select(v => F(v, "0.0"))));

        private static string Hex(string text) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)))[..8].ToLowerInvariant();
    }
}
