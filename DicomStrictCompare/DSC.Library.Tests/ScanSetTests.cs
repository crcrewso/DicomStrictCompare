using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using DSC.Library.Profiles;
using DSC.Library.Units;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace DSC.Library.Tests
{
    /// <summary>Scans vs scans (crcrewso, 2026-11-30): one scan against another of the same curve, and pairing two sets.</summary>
    [TestClass]
    public class ScanSetTests
    {
        private static readonly BeamKey SixMv = new(Modality.Photon, 6, false,
            Distance.FromMillimetres(100), Distance.FromMillimetres(100), Distance.FromMillimetres(1000));

        private static readonly BeamKey SixMvAt950 = new(Modality.Photon, 6, false,
            Distance.FromMillimetres(100), Distance.FromMillimetres(100), Distance.FromMillimetres(950));

        private static Profile Curve(CurveType type, double? depth, Func<double, double> f, double from, double to, double step = 1,
            BeamKey? beam = null) =>
            new(beam ?? SixMv, new ScanKey(type, Distance.FromMillimetres(depth)),
                Range(from, to, step).Select(p => new ProfilePoint(Distance.FromMillimetres(p), f(p), null)));

        private static IEnumerable<double> Range(double from, double to, double step)
        {
            for (double p = from; p <= to + 1e-9; p += step) yield return Math.Round(p, 9);
        }

        /// <summary>A flat field of the given half-width with 5 mm linear penumbrae.</summary>
        private static Func<double, double> Field(double halfWidth) => p => Math.Clamp((halfWidth + 2.5 - Math.Abs(p)) / 5, 0, 1) * 0.98 + 0.02;

        /// <summary>A depth dose: a build-up to 15 mm, then an exponential fall.</summary>
        private static double DepthDose(double d) => d < 15 ? 0.5 + 0.5 * d / 15 : Math.Exp(-(d - 15) / 200);

        private static ProfileComparisonOptions Options(ProfileTest test, double percent = 1, double mm = 1, bool shift = false) =>
            new(percent, mm, test, ProfileReference.Measured, 10, 10, false, DepthShift: shift ? new DepthShiftSearch() : null);

        [TestMethod]
        public void IdenticalScansPassEveryPoint()
        {
            var a = Curve(CurveType.Crossplane, 100, Field(50), -80, 80);
            var b = Curve(CurveType.Crossplane, 100, p => 1.7 * Field(50)(p), -80, 80);   // another detector's scale
            foreach (var test in new[] { ProfileTest.Gamma, ProfileTest.Strict })
            {
                var r = ProfileComparison.Compare(a, b, Options(test));
                Assert.IsTrue(r.Analyzed > 50, test.ToString());
                Assert.AreEqual(r.Analyzed, r.Passed, test.ToString());
                Assert.AreEqual(0, r.ConstancyPercent!.Value, 1e-9);
            }
        }

        /// <summary>
        /// FX6: a scan sampled unevenly, as a tank samples a penumbra more finely, against itself. Gamma must be 0 at every
        /// point: before the fix, the even grid gamma needs missed the measured points and gave up to 0.4 at the edges.
        /// </summary>
        [TestMethod]
        public void AnUnevenlySampledScanAgainstItselfHasGammaZero()
        {
            var positions = new List<double>();
            for (double p = -80; p < -55; p += 5) positions.Add(p);
            for (double p = -55; p < 55; p += 3) positions.Add(p);   // 3 mm across the field and its penumbrae
            for (double p = 55; p <= 80; p += 2) positions.Add(p);   // 2 mm beyond: the smallest step
            Func<double, double> steep = p => Math.Clamp((50.5 - Math.Abs(p)) / 1, 0, 1) * 0.98 + 0.02;   // 1 mm penumbrae
            Profile Make() => new(SixMv, new ScanKey(CurveType.Crossplane, Distance.FromMillimetres(100)),
                positions.Select(p => new ProfilePoint(Distance.FromMillimetres(p), steep(p), null)));
            var r = ProfileComparison.Compare(Make(), Make(), Options(ProfileTest.Gamma));
            Assert.AreEqual(r.Analyzed, r.Passed);
            Assert.AreEqual(0, r.MaxGammaFound!.Value, 0.02, "an identical scan's gamma");
        }

        /// <summary>FX6 on the committed PTW file: every one of its 11 scans against itself, gamma 1%/1 mm.</summary>
        [TestMethod]
        public void TheCommittedScanFileAgainstItselfHasGammaZero()
        {
            string folder = Path.Combine(TestData.ResourcesDirectory!, "ptw scans");
            if (!Directory.Exists(folder)) Assert.Inconclusive("resources/ptw scans not found");
            var result = ScanSetBatch.Run(folder, folder, new ScanSetOptions(Options(ProfileTest.Gamma)));
            Assert.AreEqual(11, result.Rows.Count);
            foreach (var row in result.Rows)
                Assert.AreEqual(0, row.Result!.MaxGammaFound!.Value, 0.02, $"scan {row.A.ScanNumber} ({row.A.Profile.Scan.CurveType})");
        }

        [TestMethod]
        public void AWiderFieldFailsAtItsEdges()
        {
            var a = Curve(CurveType.Crossplane, 100, Field(50), -80, 80);
            var b = Curve(CurveType.Crossplane, 100, Field(52), -80, 80);
            var r = ProfileComparison.Compare(a, b, Options(ProfileTest.Strict, 1, 0));
            Assert.IsTrue(r.Passed < r.Analyzed, "a 2 mm wider field passed a strict 1% test");
            var failing = r.PointPositionsMm.Where((x, i) => r.PointValues[i] == 1).ToArray();
            Assert.IsTrue(failing.All(x => Math.Abs(x) > 45), "only the penumbrae should fail: " + string.Join(", ", failing));
            Assert.IsTrue(r.MeasuredMetrics!.FieldSizeMm < r.CalculatedMetrics!.FieldSizeMm, "A's field is the narrower");
        }

        [TestMethod]
        public void ADepthShiftLinesUpADeeperDetector()
        {
            var a = Curve(CurveType.Pdd, null, DepthDose, 0, 250, 0.5);
            var b = Curve(CurveType.Pdd, null, d => DepthDose(d - 1.5), 0, 250, 0.5);   // the same curve 1.5 mm deeper
            var plain = ProfileComparison.Compare(a, b, Options(ProfileTest.Strict, 0.5, 0));
            Assert.IsTrue(plain.Passed < plain.Analyzed, "1.5 mm apart should fail a strict 0.5% test without a shift");
            var shifted = ProfileComparison.Compare(a, b, Options(ProfileTest.Strict, 0.5, 0, shift: true));
            Assert.AreEqual(-1.5, shifted.DepthShiftMm!.Value, 0.051);
            Assert.IsTrue(shifted.Passed >= 0.99 * shifted.Analyzed, $"{shifted.Passed} of {shifted.Analyzed} after the shift");
        }

        [TestMethod]
        public void DifferentCurvesAreNotCompared()
        {
            var a = Curve(CurveType.Crossplane, 100, Field(50), -80, 80);
            var b = Curve(CurveType.Inplane, 100, Field(50), -80, 80);
            Assert.ThrowsExactly<ArgumentException>(() => ProfileComparison.Compare(a, b, Options(ProfileTest.Gamma)));
        }

        [TestMethod]
        public void SetsPairByBeamAndCurve()
        {
            var tenMv = new BeamKey(Modality.Photon, 10, false,
                Distance.FromMillimetres(100), Distance.FromMillimetres(100), Distance.FromMillimetres(1000));
            ScanRef S(string file, Profile p) => new(file, ".", 1, p);
            var a = new[]
            {
                S("a1", Curve(CurveType.Pdd, null, DepthDose, 0, 200)),
                S("a2", Curve(CurveType.Crossplane, 100, Field(50), -80, 80)),
                S("a3", Curve(CurveType.Crossplane, 200, Field(50), -80, 80)),   // B didn't measure this depth
                S("a4", Curve(CurveType.Pdd, null, DepthDose, 0, 200, beam: tenMv)),   // nor this beam
                S("a5", Curve(CurveType.Pdd, null, DepthDose, 0, 200, beam: SixMvAt950)),   // B has 6 MV only at 1000 mm
            };
            var b = new[]
            {
                S("b1", Curve(CurveType.Pdd, null, DepthDose, 0, 200)),
                S("b2", Curve(CurveType.Pdd, null, DepthDose, 0, 200)),   // measured twice
                S("b3", Curve(CurveType.Crossplane, 100.00001, Field(50), -80, 80)),   // the same depth, spelled differently
                S("b4", Curve(CurveType.Inplane, 100, Field(50), -80, 80)),
            };
            var (pairs, unmatchedA, unmatchedB) = ScanSetBatch.Pair(a, b);

            CollectionAssert.AreEquivalent(new[] { "a1-b1", "a1-b2", "a2-b3" }, pairs.Select(p => $"{p.A.File}-{p.B.File}").ToArray());
            Assert.IsTrue(pairs.Where(p => p.A.File == "a1").All(p => p.Candidates == 2));
            CollectionAssert.AreEquivalent(new[] { "a3", "a4", "a5" }, unmatchedA.Select(u => u.Scan.File).ToArray());
            StringAssert.Contains(unmatchedA.Single(u => u.Scan.File == "a5").Reason, "the evaluated set has it at SSD 1000 mm, not at SSD 950 mm");
            StringAssert.Contains(unmatchedA.Single(u => u.Scan.File == "a3").Reason, "not this curve");
            StringAssert.Contains(unmatchedA.Single(u => u.Scan.File == "a4").Reason, "no scan of this beam");
            Assert.AreEqual("b4", unmatchedB.Single().Scan.File);
        }

        /// <summary>FX26: a wedge pairs with its own angle, and along the wedge its own IN or OUT; a header that leaves out
        /// a zero pairs with one that writes it.</summary>
        [TestMethod]
        public void WedgesPairByAngleAndDirection()
        {
            static ScanRef S(string file, CurveType type, double? wedge, string? text, double? offAxis = null)
            {
                var beam = new BeamKey(Modality.Photon, 6, false, Distance.FromMillimetres(100), Distance.FromMillimetres(100),
                    Distance.FromMillimetres(1000), 0, 0, wedge);
                var headers = new Dictionary<string, string>();
                if (text is not null) headers["WEDGE"] = text;
                var points = Range(-80, 80, 1).Select(p => new ProfilePoint(Distance.FromMillimetres(p), Field(50)(p), null));
                return new(file, ".", 1, new Profile(beam, new ScanKey(type, type == CurveType.Pdd ? null : Distance.FromMillimetres(50),
                    Distance.FromMillimetres(offAxis)), points, MeasurementConditions.Empty with { RawHeaders = headers }));
            }
            var a = new[]
            {
                S("30in", CurveType.Inplane, 30, "30 in"), S("30in across", CurveType.Crossplane, 30, "30 in"),
                S("60in", CurveType.Inplane, 60, "60IN"), S("open", CurveType.Inplane, null, null),
            };
            var b = new[]
            {
                S("30IN", CurveType.Inplane, 30, "30IN"), S("30OUT", CurveType.Inplane, 30, "30OUT"), S("45IN", CurveType.Inplane, 45, "45IN"),
                S("30OUT across", CurveType.Crossplane, 30, "30OUT"), S("60OUT", CurveType.Inplane, 60, "60OUT"),
                S("open, zeros written", CurveType.Inplane, 0, null, 0),
            };
            var (pairs, unmatchedA, unmatchedB) = ScanSetBatch.Pair(a, b);
            CollectionAssert.AreEquivalent(new[] { "30in-30IN", "30in across-30OUT across", "open-open, zeros written" },
                pairs.Select(p => $"{p.A.File}-{p.B.File}").ToArray());
            StringAssert.Contains(unmatchedA.Single().Reason, "the evaluated set measured this curve only with the wedge OUT");
            StringAssert.Contains(unmatchedB.Single(u => u.Scan.File == "45IN").Reason, "with wedge");
        }
    }
}
