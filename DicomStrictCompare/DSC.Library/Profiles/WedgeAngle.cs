using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace DSC.Library.Profiles
{
    /// <summary>A depth dose's fall at 10 cm deep, -(1/D) dD/dz per cm, and the scan it came from.</summary>
    public sealed record DepthDoseFall(double PerCm, string Source);

    /// <summary>
    /// The wedge angle of a wedged profile, as if it had been scanned at 10 cm deep (PM4; crcrewso, 2026-12-21: "use the
    /// algorithm to get the angle as if that one scan was at D10").
    /// <para>
    /// tan(angle) = lateral slope / depth-dose fall at 10 cm. The lateral slope is a straight line fitted to ln(dose) over
    /// the central half of the field, widened to the scan's depth, per cm in the measurement plane.
    /// </para>
    /// <para>
    /// For enhanced dynamic wedges (EDW) at 6, 10 and 15 MV, 10 x 10 to 20 x 20 cm, SSD 100 cm and depths of 1.5 to 30 cm,
    /// the fall and the correction to 10 cm come from <see cref="Table"/>. Anything else takes the fall from the session's
    /// own depth dose, or the table's nearest, with no depth correction, and says so. Fields under 10 x 10 cm get no angle
    /// (crcrewso, 2026-12-23: outside the scope).
    /// </para>
    /// </summary>
    public static class WedgeAngle
    {
        public const double SmallestFieldMm = 100, LargestTableFieldMm = 200;
        private const double FieldToleranceMm = 0.5, SsdToleranceMm = 5, OffAxisToleranceMm = 5;

        /// <param name="FallPerCm">The open field's depth-dose fall at 10 cm.</param>
        /// <param name="At60">The slope over (fall x tan angle) at 10 cm for the 60 degree wedge; 1 for a vanishing wedge.
        /// It isn't quite 1 because the wedged beam's own depth dose differs a little from the open one's.</param>
        /// <param name="ByDepth">The slope at each of <see cref="DepthsMm"/> over the slope at 10 cm, for the same wedge.</param>
        private sealed record Row(double EnergyMv, double FieldMm, double FallPerCm, double At60, double[] ByDepth);

        private static readonly double[] DepthsMm = { 15, 50, 100, 150, 200, 300 };

        /// <summary>
        /// From crane's EGSnrc simulations of EDWs (C8 and C9, 2026-12-22 and 23; c9_wedge_table.csv, sha256 30356677db88),
        /// the directly simulated 60 degree wedges. ByDepth doesn't depend on the wedge angle: in the 10 MV runs, whose
        /// left-right tilt was averaged out, it holds within 0.3 degrees from 10 to 60 degrees at every depth. 6 MV and 15 MV
        /// use published golden segmented treatment tables (Papatheodorou 1999, doi:10.1088/0031-9155/44/2/016;
        /// Brezovich 2006, doi:10.1120/jacmp.v7i3.2186); 10 MV has none published and is fitted to crcrewso's measurements.
        /// </summary>
        private static readonly Row[] Table =
        {
            new(6, 100, 0.05455, 0.998, new[] { 1.126, 1.069, 1.000, 0.914, 0.873, 0.774 }),
            new(6, 200, 0.04843, 0.981, new[] { 1.114, 1.066, 1.000, 0.928, 0.875, 0.789 }),
            new(10, 100, 0.04568, 0.999, new[] { 1.095, 1.057, 1.000, 0.931, 0.887, 0.794 }),
            new(10, 200, 0.04213, 0.984, new[] { 1.069, 1.054, 1.000, 0.943, 0.891, 0.807 }),
            new(15, 100, 0.04343, 0.979, new[] { 1.095, 1.064, 1.000, 0.949, 0.907, 0.842 }),
            new(15, 200, 0.04008, 0.986, new[] { 1.065, 1.056, 1.000, 0.945, 0.889, 0.806 }),
        };

        /// <summary>
        /// How to turn a wedged profile's slope into its angle: from the scan's header, once for both curves of a pair.
        /// Null when the profile isn't of a wedged photon beam; <see cref="Reading.Problem"/> says why a wedged one gets no angle.
        /// </summary>
        /// <param name="fall">The session's depth dose, used only outside the table; null for none.</param>
        public static Reading? For(Profile scan, DepthDoseFall? fall = null)
        {
            ArgumentNullException.ThrowIfNull(scan);
            var curve = scan.Scan.CurveType;
            if (curve is not (CurveType.Crossplane or CurveType.Inplane)) return null;
            if (ScanDoseMatching.FromScan(scan).Setup is not { Modality: Modality.Photon, WedgeAngleDegrees: > 0 and < 90 } setup) return null;
            double header = setup.WedgeAngleDegrees!.Value;
            bool inplane = curve == CurveType.Inplane;
            double along = inplane ? setup.InplaneMm : setup.CrossplaneMm, across = inplane ? setup.CrossplaneMm : setup.InplaneMm;
            bool dynamic = RunsAlong(curve, setup.CollimatorDegrees);
            Reading No(string why) => new(header, double.NaN, double.NaN, 1, 1, dynamic, "", why);

            if (Math.Min(along, across) < SmallestFieldMm - FieldToleranceMm) return No("the field is under 10 x 10 cm");
            if (Math.Max(Math.Abs(setup.CentreCrossplaneMm), Math.Abs(setup.CentreInplaneMm)) > FieldToleranceMm) return No("the field isn't centred on the axis");
            double off = (inplane ? scan.Scan.OffAxisCrossplane : scan.Scan.OffAxisInplane)?.Millimetres ?? 0;
            if (Math.Abs(off) > OffAxisToleranceMm) return No("the profile is off the axis");
            if (scan.Scan.Depth is not { } nominalDepth) return No("the scan has no depth");
            if (setup.SsdMm is not > 0) return No("the scan has no SSD");
            double depth = nominalDepth.Millimetres + scan.Scan.DepthOffsetMm, ssd = setup.SsdMm.Value;
            double half = along / 4 * (ssd + depth) / ssd;

            var ci = CultureInfo.InvariantCulture;
            // A rectangle's depth dose is its equivalent square's.
            double side = 2 * along * across / (along + across);
            bool known = !setup.IsFff && Table.Any(r => r.EnergyMv == setup.Energy);
            if (known && dynamic && Math.Abs(ssd - 1000) <= SsdToleranceMm && Math.Max(along, across) <= LargestTableFieldMm + FieldToleranceMm
                && depth >= DepthsMm[0] - 1 && depth <= DepthsMm[^1] + 1)
            {
                double open = At(setup.Energy, side, r => r.FallPerCm);
                return new Reading(header, half, open, At(setup.Energy, side, r => r.At60), At(setup.Energy, side, r => Interpolate(DepthsMm, r.ByDepth, depth)), dynamic,
                    string.Create(ci, $"from the EDW table ({setup.Energy:0.#} MV{(setup.Energy == 10 ? ", fitted to measured wedges" : "")}, {side / 10:0.#} cm square, profile at {depth / 10:0.#} cm)"), null);
            }
            string uncorrected = Math.Abs(depth - 100) > 10 ? string.Create(ci, $", not corrected for the profile's depth of {depth / 10:0.#} cm") : "";
            if (fall is { PerCm: > 0 })
                return new Reading(header, half, fall.PerCm, 1, 1, dynamic, $"from the slope and the depth dose of {fall.Source}{uncorrected}", null);
            if (known)
                return new Reading(header, half, At(setup.Energy, side, r => r.FallPerCm), 1, 1, dynamic,
                    $"from the slope and a nominal {setup.Energy.ToString("0.#", ci)} MV depth dose{uncorrected}", null);
            return No("outside the EDW table, and its session has no depth dose of the beam");
        }

        /// <summary>
        /// Whether a profile runs along a dynamic wedge, which moves a Y jaw: inplane at collimator 0 or 180, crossplane at
        /// 90 or 270. No collimator angle is 0.
        /// </summary>
        internal static bool RunsAlong(CurveType curve, double? collimatorDegrees)
        {
            double sin = Math.Abs(Math.Sin((collimatorDegrees ?? 0) * Math.PI / 180));
            return curve == CurveType.Inplane ? sin < 0.01 : curve == CurveType.Crossplane && sin > 0.99;
        }

        /// <summary>One beam's way from slope to angle; see <see cref="For"/>.</summary>
        /// <param name="How">Where the angle comes from, for the notes.</param>
        /// <param name="Problem">Why there's no angle; null when there is one.</param>
        public sealed record Reading(double HeaderDegrees, double HalfWidthMm, double FallPerCm, double At60, double DepthFactor, bool AlongDynamicWedge,
            string How, string? Problem)
        {
            /// <summary>
            /// A curve's angle in degrees, or null: a curve that doesn't cover the central half, a reading that isn't positive,
            /// or a profile across the wedge rather than along it (off a dynamic wedge's direction, and sloping less than half
            /// the header's angle).
            /// </summary>
            public double? Of(Profile curve)
            {
                ArgumentNullException.ThrowIfNull(curve);
                if (Problem is not null || Slope(curve) is not { } slope) return null;
                double x = Math.Abs(slope) / FallPerCm / DepthFactor, tan = x;
                // The slope isn't quite proportional to the tangent (At60); a few rounds settle it.
                for (int i = 0; i < 6; i++) tan = x / (1 + (At60 - 1) * Math.Min(tan / Math.Sqrt(3), 1.2));
                double degrees = Math.Atan(tan) * 180 / Math.PI;
                return !AlongDynamicWedge && degrees < HeaderDegrees / 2 ? null : degrees;
            }

            /// <summary>The slope of ln(value) per cm over the central half of the field, by least squares.</summary>
            private double? Slope(Profile curve)
            {
                double n = 0, sx = 0, sy = 0, sxx = 0, sxy = 0, first = double.NaN, last = double.NaN;
                foreach (var p in curve.Points)
                {
                    double cm = p.Position.Millimetres / 10;
                    if (Math.Abs(cm) > HalfWidthMm / 10 + 1e-9) continue;
                    if (!(p.Value > 0) || !double.IsFinite(p.Value)) return null;
                    double y = Math.Log(p.Value);
                    if (n == 0) first = cm;
                    last = cm;
                    n++; sx += cm; sy += y; sxx += cm * cm; sxy += cm * y;
                }
                double spread = n * sxx - sx * sx, reach = 0.7 * HalfWidthMm / 10;   // an array's 8 mm spacing reaches 0.79 of 5 cm
                return n >= 3 && spread > 0 && first <= -reach && last >= reach ? (n * sxy - sx * sy) / spread : null;
            }
        }

        /// <summary>
        /// A depth dose's fall at 10 cm, from ln(dose) = a + b t + c t^2 fitted over 6 to 14 cm (t from 10 cm); null when the
        /// scan doesn't cover it.
        /// </summary>
        public static double? FallAt10Cm(Profile pdd)
        {
            ArgumentNullException.ThrowIfNull(pdd);
            if (pdd.Scan.CurveType != CurveType.Pdd) return null;
            var points = pdd.Points.Where(p => p.Position.Millimetres is >= 60 and <= 140 && p.Value > 0).ToArray();
            if (points.Length < 5 || points[0].Position.Millimetres > 70 || points[^1].Position.Millimetres < 130) return null;
            double[] fit = MathNet.Numerics.Fit.Polynomial(points.Select(p => p.Position.Millimetres / 10 - 10).ToArray(),
                points.Select(p => Math.Log(p.Value)).ToArray(), 2);
            return fit[1] < 0 ? -fit[1] : null;
        }

        /// <summary>
        /// Each wedged profile's depth dose from its measuring session (<see cref="ProfileBatch.SessionOf"/>): the same
        /// wedge's on the axis, else the open field's of the same energy, size and SSD. Scans with neither are left out.
        /// </summary>
        public static Dictionary<ScanRef, DepthDoseFall> SessionFalls(IEnumerable<ScanRef> scans)
        {
            ArgumentNullException.ThrowIfNull(scans);
            var result = new Dictionary<ScanRef, DepthDoseFall>(ReferenceEqualityComparer.Instance);
            foreach (var session in scans.GroupBy(ProfileBatch.SessionOf))
            {
                var all = session.Select(s => (Scan: s, Setup: ScanDoseMatching.FromScan(s.Profile).Setup)).Where(s => s.Setup?.Modality == Modality.Photon).ToArray();
                var pdds = all.Where(s => ProfileBatch.IsAxisPdd(s.Scan.Profile)).ToArray();
                if (pdds.Length == 0) continue;
                foreach (var (scan, setup) in all.Where(s => s.Setup!.WedgeAngleDegrees is > 0 && s.Scan.Profile.Scan.CurveType != CurveType.Pdd))
                {
                    var same = pdds.Where(p => p.Setup!.Energy == setup!.Energy && p.Setup.IsFff == setup.IsFff && p.Setup.CrossplaneMm == setup.CrossplaneMm
                        && p.Setup.InplaneMm == setup.InplaneMm && p.Setup.SsdMm == setup.SsdMm).ToArray();
                    foreach (var pdd in same.Where(p => p.Setup!.WedgeAngleDegrees == setup!.WedgeAngleDegrees).Concat(same.Where(p => p.Setup!.WedgeAngleDegrees is not > 0)))
                    {
                        if (FallAt10Cm(pdd.Scan.Profile) is not { } fall) continue;
                        result[scan] = new DepthDoseFall(fall, $"{Path.GetFileName(pdd.Scan.File)} scan {pdd.Scan.ScanNumber}"
                            + (pdd.Setup!.WedgeAngleDegrees is > 0 ? "" : " (open field)"));
                        break;
                    }
                }
            }
            return result;
        }

        private static double At(double energy, double sideMm, Func<Row, double> of)
        {
            var rows = Table.Where(r => r.EnergyMv == energy).ToArray();
            return Interpolate(rows.Select(r => r.FieldMm).ToArray(), rows.Select(of).ToArray(), sideMm);
        }

        /// <summary>Linear between the nodes, the end values beyond them.</summary>
        private static double Interpolate(double[] x, double[] y, double at)
        {
            if (at <= x[0]) return y[0];
            for (int i = 1; i < x.Length; i++)
                if (at <= x[i]) return y[i - 1] + (at - x[i - 1]) / (x[i] - x[i - 1]) * (y[i] - y[i - 1]);
            return y[^1];
        }
    }
}
