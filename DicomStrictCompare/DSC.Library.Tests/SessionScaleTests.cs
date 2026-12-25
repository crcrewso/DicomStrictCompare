using System;
using System.Collections.Generic;
using System.Linq;
using DSC.Library.Profiles;
using DSC.Library.Units;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace DSC.Library.Tests
{
    /// <summary>
    /// MP7 (crcrewso, 2026-12-04): a measuring session's curves scaled by its PDD at dmax against the dose's 3 x 3
    /// central-axis value there, so a profile whose level is off at its depth fails instead of being normalized away.
    /// </summary>
    [TestClass]
    public class SessionScaleTests
    {
        // A smooth depth dose peaking near 13 mm, and a flat 100 mm field with 5 mm linear penumbrae.
        private static double Pdd(double depth) => depth <= 0 ? 0 : (1 - Math.Exp(-depth / 5)) * Math.Exp(-0.005 * depth);
        private static double Field(double p) => Math.Clamp((52.5 - Math.Abs(p)) / 5, 0, 1) * 0.98 + 0.02;

        /// <summary>Dose f(x, y, z) on a 1 mm grid, x and z -100 to 100, y (depth) -10 to 200; head-first supine, gantry 0.</summary>
        private static DoseMatrixOptimal Grid()
        {
            const double step = 1;
            int nx = 201, ny = 211, nz = 201;
            var values = new double[nx * ny * nz];
            for (int k = 0; k < nz; k++)
                for (int j = 0; j < ny; j++)
                    for (int i = 0; i < nx; i++)
                        values[i + j * nx + k * nx * ny] = Pdd(-10 + j * step) * Field(-100 + i * step) * Field(-100 + k * step);
            return new DoseMatrixOptimal(nx, ny, nz, -100, -10, -100, step, step, step, values);
        }

        private static readonly Lazy<DoseMatrixOptimal> TheGrid = new(Grid);

        private static readonly PhantomFrame Frame =
            new(0, 0, 0, ScanGeometry.HeadFirstSupineGantryZero, SurfaceSource.MeasuredSsd, null, 2);

        private static readonly BeamKey Beam = new(Modality.Photon, 6, false,
            Distance.FromMillimetres(100), Distance.FromMillimetres(100), Distance.FromMillimetres(1000));

        private static IEnumerable<double> Range(double from, double to, double step)
        {
            for (double p = from; p <= to + 1e-9; p += step) yield return Math.Round(p, 9);
        }

        /// <summary>A scan reading 2.5 units per unit of dose (an uncalibrated detector), times <paramref name="level"/>.</summary>
        /// <param name="deeper">The water read this many mm deeper than the scan's depths say (a setup offset).</param>
        private static Profile Scan(CurveType curve, double? depth, double level = 1, DateTime? at = null, string detector = "Semiflex",
            double deeper = 0)
        {
            var conditions = MeasurementConditions.Empty with
            {
                MeasuredAt = at ?? new DateTime(2026, 12, 4, 9, 0, 0),
                Detector = new DetectorConditions(Name: detector),
            };
            var points = curve == CurveType.Pdd
                ? Range(1, 190, 1).Select(d => (d, 2.5 * Pdd(d + deeper)))
                : Range(-70, 70, 1).Select(p => (p, 2.5 * level * Pdd(depth!.Value + deeper) * Field(p)));
            return new Profile(Beam, new ScanKey(curve, curve == CurveType.Pdd ? null : Distance.FromMillimetres(depth)),
                points.Select(p => new ProfilePoint(Distance.FromMillimetres(p.Item1), p.Item2, null)), conditions);
        }

        private static readonly ProfileComparisonOptions OneOne = new(1, 1, ProfileTest.Gamma, ProfileReference.Measured, 10, 10, false);

        [TestMethod]
        public void TheDmaxFitFindsTheTopOfTheDepthDose()
        {
            double best = Range(0.01, 60, 0.01).OrderByDescending(Pdd).First();
            var s = ProfileComparison.SessionFrom(Scan(CurveType.Pdd, null), "test")!;
            // A broad, lopsided peak: the parabola's top sits within a millimetre of the true dmax, and the reading there is
            // what matters, since the dose is taken at the same depth.
            Assert.AreEqual(best, s.DmaxDepthMm, 1.0, "dmax between the 1 mm samples");
            // The parabola smooths a noisy scan's peak; on this curve its top sits 0.02% above the curve itself.
            Assert.AreEqual(2.5 * Pdd(s.DmaxDepthMm), s.ScanReading, 2.5 * Pdd(s.DmaxDepthMm) * 5e-4, "the reading at that depth, to 0.05%");
            Assert.IsNull(ProfileComparison.SessionFrom(Scan(CurveType.Crossplane, 50), "test"), "not a depth dose");
        }

        [TestMethod]
        public void TheCentralAxisBlockIsTheDepthDoseThere()
        {
            // The field is flat across the 3 x 3 block, so the block is the depth dose at that depth, between planes too.
            Assert.AreEqual(Pdd(37.4), ProfileComparison.CentralAxisBlock(TheGrid.Value, Frame, 37.4)!.Value, 2e-4);
            Assert.IsNull(ProfileComparison.CentralAxisBlock(TheGrid.Value, Frame, 500), "outside the grid");
        }

        [TestMethod]
        public void ARightProfilePassesEitherWay()
        {
            var session = ProfileComparison.SessionFrom(Scan(CurveType.Pdd, null), "test");
            var scan = Scan(CurveType.Crossplane, 100);
            var alone = ProfileComparison.Compare(scan, TheGrid.Value, Frame, OneOne);
            var scaled = ProfileComparison.Compare(scan, TheGrid.Value, Frame, OneOne, session: session);
            Assert.AreEqual(NormalizationType.CentralAxis, alone.Normalization);
            Assert.AreEqual(NormalizationType.SessionDepthDose, scaled.Normalization);
            Assert.IsTrue(alone.Passes && scaled.Passes, $"{alone} / {scaled}");
            Assert.AreEqual(0, scaled.ConstancyPercent!.Value, 0.05);
            // The factor is the dose per unit of reading: 1 / 2.5 Gy.
            Assert.AreEqual(1 / 2.5, scaled.SessionFactor!.Value, 1e-3);
            Assert.AreEqual(session!.DmaxDepthMm, scaled.SessionDmaxMm!.Value, 1e-12);
            StringAssert.Contains(scaled.NormalizationNote, "scaled by the session's depth dose at dmax");
        }

        [TestMethod]
        public void AProfileTwoPercentLowAtItsDepthFailsOnlyWhenScaledBySession()
        {
            // The point of MP7: normalized on its own, a profile 2% low on the axis looks perfect.
            var session = ProfileComparison.SessionFrom(Scan(CurveType.Pdd, null), "test");
            var low = Scan(CurveType.Crossplane, 100, level: 0.98);
            var alone = ProfileComparison.Compare(low, TheGrid.Value, Frame, OneOne);
            var scaled = ProfileComparison.Compare(low, TheGrid.Value, Frame, OneOne, session: session);
            Assert.IsTrue(alone.Passes, alone.ToString());
            Assert.AreEqual(0, alone.ConstancyPercent!.Value, 0.05, "normalized on its own, the 2% is gone");
            Assert.IsFalse(scaled.Passes, scaled.ToString());
            Assert.AreEqual(2, scaled.ConstancyPercent!.Value, 0.1, "scaled by the session, the 2% shows");
        }

        [TestMethod]
        public void TheSessionsDepthShiftCarriesToItsProfiles()
        {
            // Measured 1 mm deeper than labelled: the PDD's shift, found against the dose, holds for the session's profiles.
            var session = ProfileComparison.SessionFrom(Scan(CurveType.Pdd, null, deeper: 1), "test");
            var profile = Scan(CurveType.Crossplane, 100, deeper: 1);
            var shifted = OneOne with { DepthShift = new DepthShiftSearch() };
            var withShift = ProfileComparison.Compare(profile, TheGrid.Value, Frame, shifted, session: session);
            var without = ProfileComparison.Compare(profile, TheGrid.Value, Frame, OneOne, session: session);
            Assert.AreEqual(-1, withShift.DepthShiftMm!.Value, 0.15, "the session's shift, reported on the profile");
            Assert.AreEqual(0, withShift.ConstancyPercent!.Value, 0.05, "with the shift the profile agrees");
            Assert.IsTrue(without.ConstancyPercent!.Value > 0.3, $"without it, the 1 mm shows as a level difference: {without.ConstancyPercent}");
            Assert.IsTrue(withShift.Notes.Any(n => n.Contains("session's depth shift")), string.Join("; ", withShift.Notes));
        }

        [TestMethod]
        public void ASessionIsAFileADetectorAndABeam()
        {
            ScanRef At(string file, int n, CurveType c, double? depth, DateTime day, string detector = "Semiflex") =>
                new($"/scans/6x/{file}.mcc", "6x", n, Scan(c, depth, at: day, detector: detector));
            var monday = new DateTime(2026, 12, 7, 15, 0, 0);
            var scans = new[]
            {
                At("set", 1, CurveType.Pdd, null, monday),
                At("set", 2, CurveType.Crossplane, 50, monday.AddHours(2)),         // scaled
                At("set", 3, CurveType.Crossplane, 50, monday.AddHours(10)),        // past midnight: scaled, nothing said
                At("set", 4, CurveType.Crossplane, 50, monday.AddDays(90)),         // a processed set: scaled, with a note
                At("set", 5, CurveType.Crossplane, 50, monday, detector: "Diode"),  // another detector: not scaled
                At("alone", 1, CurveType.Crossplane, 50, monday),                   // the PDD is in another file: not scaled
                At("two", 1, CurveType.Pdd, null, monday),
                At("two", 2, CurveType.Pdd, null, monday.AddHours(1)),              // two PDDs: not scaled
                At("two", 3, CurveType.Crossplane, 50, monday),
            };
            var s = ProfileBatch.SessionScales(scans);
            Assert.IsNotNull(s[scans[0]].Scale);
            foreach (int i in new[] { 1, 2, 3 }) Assert.AreSame(s[scans[0]].Scale, s[scans[i]].Scale, "one factor for the session");
            foreach (int i in new[] { 0, 1, 2 }) Assert.IsNull(s[scans[i]].Why);
            StringAssert.Contains(s[scans[3]].Why, "PDD is from another day (2026-12-07, this scan 2027-03-07)");
            StringAssert.Contains(s[scans[4]].Why, "no PDD");
            StringAssert.Contains(s[scans[5]].Why, "no PDD");
            StringAssert.Contains(s[scans[8]].Why, "2 PDDs");
            Assert.IsNull(s[scans[8]].Scale);
        }
    }
}
