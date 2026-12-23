using System;
using System.Collections.Generic;
using System.Linq;
using DSC.Library.Profiles;
using DSC.Library.Units;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace DSC.Library.Tests
{
    /// <summary>PM4: the wedge angle at 10 cm deep, from one profile (crcrewso, 2026-12-21).</summary>
    [TestClass]
    public class WedgeAngleTests
    {
        /// <summary>A wedged profile whose ln(dose) slopes by <paramref name="slopePerCm"/> in the measurement plane, with penumbrae.</summary>
        private static Profile Wedged(double slopePerCm, double depthMm = 100, double fieldMm = 100, double energy = 6, double wedge = 30,
            CurveType curve = CurveType.Inplane, double collimator = 0, double ssdMm = 1000, bool fff = false, double offMm = 0, double step = 2,
            double scale = 1, string wedgeText = "", double? acrossMm = null)
        {
            var beam = new BeamKey(Modality.Photon, energy, fff, Distance.FromMillimetres(curve == CurveType.Inplane ? fieldMm : acrossMm ?? fieldMm),
                Distance.FromMillimetres(curve == CurveType.Inplane ? acrossMm ?? fieldMm : fieldMm), Distance.FromMillimetres(ssdMm), 0, collimator, wedge);
            double edge = fieldMm / 2 * (ssdMm + depthMm) / ssdMm;
            int n = (int)((edge + 30) / step);
            var points = Enumerable.Range(-n, 2 * n + 1).Select(i => i * step).Select(p => new ProfilePoint(Distance.FromMillimetres(p),
                scale * Math.Exp(slopePerCm * p / 10) / (1 + Math.Exp((Math.Abs(p) - edge) / 1.5)), null));
            var key = curve == CurveType.Inplane
                ? new ScanKey(curve, Distance.FromMillimetres(depthMm), offAxisCrossplane: Distance.FromMillimetres(offMm))
                : new ScanKey(curve, Distance.FromMillimetres(depthMm), offAxisInplane: Distance.FromMillimetres(offMm));
            return new Profile(beam, key, points, MeasurementConditions.Empty with { RawHeaders = new Dictionary<string, string> { ["WEDGE"] = wedgeText } });
        }

        private static double? Angle(Profile p, DepthDoseFall? fall = null) => WedgeAngle.For(p, fall)?.Of(p);

        /// <summary>
        /// crane's simulated 10 MV wedges (c9_wedge_table.csv): slope_iso at each depth, %/cm at the isocentre, and the true
        /// angle at 10 cm. The intermediate angles aren't in DSC's table, so they check its one factor per depth.
        /// </summary>
        [TestMethod]
        [DataRow(100, 8.86)]
        [DataRow(100, 27.01)]
        [DataRow(100, 56.85)]
        [DataRow(200, 9.75)]
        [DataRow(200, 29.18)]
        [DataRow(200, 59.27)]
        public void TheSimulatedWedgesReadTheirTrueAngleAtEveryDepth(int fieldMm, double trueDegrees)
        {
            var rows = SimulatedTenMv[(fieldMm, trueDegrees)];
            double[] depths = { 15, 50, 100, 150, 200, 300 };
            for (int i = 0; i < depths.Length; i++)
            {
                double local = rows[i] / 100 / (1 + depths[i] / 1000);
                Assert.AreEqual(trueDegrees, Angle(Wedged(local, depths[i], fieldMm, 10))!.Value, 0.35, $"{fieldMm} mm at {depths[i]} mm");
            }
        }

        private static readonly Dictionary<(int, double), double[]> SimulatedTenMv = new()
        {
            [(100, 8.86)] = new[] { -0.7931, -0.7914, -0.7865, -0.7641, -0.7621, -0.738 },
            [(100, 27.01)] = new[] { -2.5911, -2.5864, -2.5687, -2.497, -2.4879, -2.4107 },
            [(100, 56.85)] = new[] { -7.7604, -7.7518, -7.6839, -7.4782, -7.4311, -7.2108 },
            [(200, 9.75)] = new[] { -0.7838, -0.8004, -0.7978, -0.7876, -0.7748, -0.7676 },
            [(200, 29.18)] = new[] { -2.5436, -2.5961, -2.5854, -2.5517, -2.5121, -2.483 },
            [(200, 59.27)] = new[] { -7.563, -7.7138, -7.6674, -7.5566, -7.4498, -7.3161 },
        };

        [TestMethod]
        public void InAndOutAndAnyScaleReadTheSameAngle()
        {
            double angle = Angle(Wedged(-0.0268))!.Value;
            Assert.AreEqual(26.2, angle, 0.2, "atan(0.0268 / 0.05455)");
            Assert.AreEqual(angle, Angle(Wedged(0.0268))!.Value, 1e-9, "OUT");
            Assert.AreEqual(angle, Angle(Wedged(-0.0268, scale: 7.3))!.Value, 1e-9, "arbitrary units");
            Assert.AreEqual(angle, Angle(Wedged(-0.0268, step: 8))!.Value, 0.05, "an array's 8 mm spacing");
        }

        [TestMethod]
        public void OnlyAWedgedProfileAlongTheWedgeHasAnAngle()
        {
            Assert.IsNull(WedgeAngle.For(Wedged(0, wedge: 0)), "an open field");
            Assert.IsNull(Angle(Wedged(0.0002, curve: CurveType.Crossplane)), "across a dynamic wedge at collimator 0");
            Assert.IsNotNull(Angle(Wedged(0.0268, curve: CurveType.Crossplane, collimator: 90)), "along it at collimator 90");
            Assert.AreEqual(0.2, Angle(Wedged(0.0002))!.Value, 0.05, "a wedge that wasn't there reads near zero, not blank");
            Assert.IsNotNull(Angle(Wedged(0.0268, wedge: 0, wedgeText: "30 in")), "the header's WEDGE text alone");
        }

        [TestMethod]
        public void FieldsUnderTenCentimetresAndOffAxisProfilesGetNone()
        {
            foreach (var p in new[] { Wedged(0.0268, fieldMm: 50), Wedged(0.0268, fieldMm: 150, acrossMm: 80), Wedged(0.0268, offMm: 30) })
            {
                Assert.IsNull(Angle(p));
                Assert.IsNotNull(WedgeAngle.For(p)!.Problem);
            }
            Assert.IsNull(WedgeAngle.For(Wedged(0.0268, fieldMm: 200, acrossMm: 100))!.Problem, "a rectangle inside the range");
        }

        [TestMethod]
        public void OutsideTheTableTheSessionsDepthDoseServes()
        {
            var fall = new DepthDoseFall(0.05, "pdd.mcc scan 1");
            var eighteen = Wedged(0.05 * Math.Tan(Math.PI / 6), energy: 18);
            Assert.AreEqual(30, Angle(eighteen, fall)!.Value, 0.01);
            StringAssert.Contains(WedgeAngle.For(eighteen, fall)!.How, "pdd.mcc scan 1");
            Assert.IsNull(Angle(eighteen), "18 MV with no depth dose");
            var large = WedgeAngle.For(Wedged(0.0268, depthMm: 50, fieldMm: 300))!;
            StringAssert.Contains(large.How, "nominal 6 MV");
            StringAssert.Contains(large.How, "not corrected for the profile's depth of 5 cm");
            StringAssert.Contains(WedgeAngle.For(Wedged(0.0268), fall)!.How, "EDW table", "inside the table the session's isn't used");
        }

        [TestMethod]
        public void TheDepthDosesFallIsTakenAtTenCentimetres()
        {
            Profile Pdd(Func<double, double> f, double to) => new(new BeamKey(Modality.Photon, 6, false, Distance.FromMillimetres(100), Distance.FromMillimetres(100),
                Distance.FromMillimetres(1000)), new ScanKey(CurveType.Pdd), Enumerable.Range(1, (int)to).Select(d => new ProfilePoint(Distance.FromMillimetres(d), f(d / 10.0), null)));
            Assert.AreEqual(0.05, WedgeAngle.FallAt10Cm(Pdd(cm => Math.Exp(-0.05 * cm), 200))!.Value, 1e-9);
            Assert.AreEqual(0.05, WedgeAngle.FallAt10Cm(Pdd(cm => Math.Exp(-0.07 * cm + 0.001 * cm * cm), 200))!.Value, 1e-9, "a curved one, at 10 cm");
            Assert.IsNull(WedgeAngle.FallAt10Cm(Pdd(cm => Math.Exp(-0.05 * cm), 110)), "too short");
            Assert.IsNull(WedgeAngle.FallAt10Cm(Wedged(0.02)));
        }

        [TestMethod]
        public void AComparisonGivesBothSidesAndSaysHow()
        {
            var options = new ProfileComparisonOptions(1, 1, ProfileTest.Gamma, ProfileReference.Measured, 10, 10, false);
            var r = ProfileComparison.Compare(Wedged(0.0268), Wedged(0.0285), options);
            Assert.AreEqual(26.2, r.MeasuredMetrics!.WedgeAngleDegrees, 0.2);
            Assert.AreEqual(27.6, r.CalculatedMetrics!.WedgeAngleDegrees, 0.2);
            Assert.AreEqual(1, r.Notes.Count(n => n.StartsWith("wedge angle", StringComparison.Ordinal)));
            StringAssert.Contains(string.Join("; ", r.Notes), "the header says 30°");
            var mixed = ProfileComparison.Compare(Wedged(0.0268), Wedged(0.0285, wedge: 45), options);
            StringAssert.Contains(string.Join("; ", mixed.Notes), "the headers say 30° and 45°");
            r = ProfileComparison.Centred(r, 1.5, 0);
            Assert.AreEqual(r.MeasuredMetrics!.WedgeAngleDegrees, r.MeasuredMetricsCentred!.WedgeAngleDegrees);
            var open = ProfileComparison.Compare(Wedged(0, wedge: 0), Wedged(0, wedge: 0), options);
            Assert.IsNull(ProfileMetricChoice.Default.Value(open.MeasuredMetrics, ProfileMetric.WedgeAngle));
            Assert.IsFalse(open.Notes.Any(n => n.Contains("wedge", StringComparison.Ordinal)));
        }
    }
}
