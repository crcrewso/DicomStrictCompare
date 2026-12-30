using System;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using DSC.Library;
using DSC.Library.Comparing;

namespace DSC.Library.Tests
{
    /// <summary>
    /// Known-answer tests on small synthetic dose grids. Each test checks one rule of the comparison, so a
    /// failure points at the rule that broke. Grids are 1 mm spacing unless stated.
    /// </summary>
    [TestClass]
    public class ComparisonRulesTests
    {
        readonly DoseComparer mathematics = new HandWrittenComparer();

        // Dta(useMM, threshold, tolerance, distance, relative (true = global), gamma, trim)
        static Dta Global(double tolerance, double distance = 0, double threshold = 0, bool useMM = true) =>
            new Dta(useMM, threshold, tolerance, distance, true);
        static Dta Local(double tolerance, double distance = 0, double threshold = 0, bool useMM = true) =>
            new Dta(useMM, threshold, tolerance, distance, false);

        /// <summary>A row of doses along x: dims n x 1 x 1, 1 mm spacing, starting at 0.</summary>
        static DoseMatrixOptimal Row(params double[] doses) =>
            new DoseMatrixOptimal(doses.Length, 1, 1, 0, 0, 0, 1, 1, 1, doses);

        [TestMethod]
        public void GlobalToleranceIsFractionOfReferenceMaximum()
        {
            // Reference max 100 Gy, 3% global allows 3 Gy anywhere: 12.1 vs 15.0 differs by 2.9 Gy and passes.
            var source = Row(100, 12.1);
            var target = Row(100, 15.0);
            var result = mathematics.CompareGlobal(source, target, Global(0.03));
            Assert.AreEqual(2, result.TotalCompared);
            Assert.AreEqual(0, result.TotalFailed);
        }

        [TestMethod]
        public void LocalToleranceIsFractionOfReferenceDoseAtThePoint()
        {
            // 3% local of 12.1 Gy is 0.363 Gy, so the same 2.9 Gy difference fails.
            var source = Row(100, 12.1);
            var target = Row(100, 15.0);
            var result = mathematics.CompareLocal(source, target, Local(0.03));
            Assert.AreEqual(2, result.TotalCompared);
            Assert.AreEqual(1, result.TotalFailed);
        }

        [TestMethod]
        public void ToleranceBoundaryIsInclusive()
        {
            var result = mathematics.CompareGlobal(Row(100, 50), Row(100, 53), Global(0.03));
            Assert.AreEqual(0, result.TotalFailed);
        }

        [TestMethod]
        public void ThresholdDependsOnlyOnReferenceDose()
        {
            // Threshold 10% of 100 Gy. The second point's reference (50 Gy) is above it; its target (5 Gy) is
            // below it. The point must still be evaluated, and fail, in both modes.
            var source = Row(100, 50);
            var target = Row(100, 5);
            foreach (var result in new[] {
                mathematics.CompareGlobal(source, target, Global(0.03, threshold: 0.10)),
                mathematics.CompareLocal(source, target, Local(0.03, threshold: 0.10)) })
            {
                Assert.AreEqual(2, result.TotalCompared);
                Assert.AreEqual(1, result.TotalFailed);
            }
        }

        [TestMethod]
        public void PointsBelowReferenceThresholdAreNotEvaluated()
        {
            // Second point: reference 5 Gy is below 10% of 100 Gy, even though the target is high.
            var result = mathematics.CompareGlobal(Row(100, 5), Row(100, 60), Global(0.03, threshold: 0.10));
            Assert.AreEqual(2, result.TotalCount);
            Assert.AreEqual(1, result.TotalCompared);
            Assert.AreEqual(0, result.TotalFailed);
        }

        [TestMethod]
        public void GlobalWithMmDtaCanFail()
        {
            // Regression test: global + mm DTA used to pass every point that failed the dose test.
            // Middle point: reference 50, neighbours 1 mm away are 40 and 60. Target 80 is outside [40, 60].
            var source = Row(40, 50, 60);
            var target = Row(40, 80, 60);
            var result = mathematics.CompareGlobal(source, target, Global(0.03, distance: 1));
            Assert.AreEqual(1, result.TotalFailed);
        }

        [TestMethod]
        public void DtaRescuesPointWithinNeighbourRange()
        {
            // Middle point fails 3% global (55 vs 50 is 5 Gy > 1.8 Gy), but 55 lies within [40, 60].
            var source = Row(40, 50, 60);
            var target = Row(40, 55, 60);
            Assert.AreEqual(0, mathematics.CompareGlobal(source, target, Global(0.03, distance: 1)).TotalFailed);
            Assert.AreEqual(0, mathematics.CompareLocal(source, target, Local(0.03, distance: 1)).TotalFailed);
            Assert.AreEqual(1, mathematics.CompareGlobal(source, target, Global(0.03, distance: 0)).TotalFailed);
        }

        [TestMethod]
        public void UseMmFalseMeansDoseDifferenceOnly()
        {
            // Same doses as above, but with useMM false the distance must be ignored, so the point fails.
            var source = Row(40, 50, 60);
            var target = Row(40, 55, 60);
            var result = mathematics.CompareGlobal(source, target, Global(0.03, distance: 1, useMM: false));
            Assert.AreEqual(1, result.TotalFailed);
        }

        [TestMethod]
        public void DtaNeighboursOutsideTheGridAreIgnoredNotWrapped()
        {
            // 3 x 2 x 1 grid. The last point of row 0 (x = 2, y = 0) fails the dose test (target 90, source 30).
            // Its real neighbours are x - 1 (20) and y + 1 (25), so it should fail. Its +x neighbour is off the
            // grid; reading it by index would wrap to the first point of row 1 (95) and wrongly rescue it.
            double[] sourceDoses = { 10, 20, 30, 95, 25, 25 };
            double[] targetDoses = { 10, 20, 90, 95, 25, 25 };
            var source = new DoseMatrixOptimal(3, 2, 1, 0, 0, 0, 1, 1, 1, sourceDoses);
            var target = new DoseMatrixOptimal(3, 2, 1, 0, 0, 0, 1, 1, 1, targetDoses);
            var result = mathematics.CompareGlobal(source, target, Global(0.03, distance: 1));
            Assert.AreEqual(1, result.TotalFailed);
        }

        [TestMethod]
        public void AxialGridWithIndependentZSpacing()
        {
            // x = y = 2.5 mm, z = 3 mm. The dose rises along z only. A target shifted by one z slice (3 mm)
            // fails the dose test but passes a 3 mm DTA, which needs the z neighbour at z +- 3 mm.
            int nx = 3, ny = 3, nz = 5;
            double[] Make(Func<int, double> doseAtSlice) =>
                Enumerable.Range(0, nx * ny * nz).Select(i => doseAtSlice(i / (nx * ny))).ToArray();
            var source = new DoseMatrixOptimal(nx, ny, nz, 0, 0, 0, 2.5, 2.5, 3, Make(k => 20 + 20 * k));
            var target = new DoseMatrixOptimal(nx, ny, nz, 0, 0, 0, 2.5, 2.5, 3, Make(k => 20 + 20 * Math.Min(k + 1, nz - 1)));
            var withDta = mathematics.CompareGlobal(source, target, Global(0.03, distance: 3));
            var doseOnly = mathematics.CompareGlobal(source, target, Global(0.03, distance: 0));
            Assert.AreEqual(nx * ny * nz, withDta.TotalCount);
            // Slices 0-3 differ by 20 Gy (> 3 Gy); the top slice matches.
            Assert.AreEqual(nx * ny * 4, doseOnly.TotalFailed);
            // With DTA, slices 1-3 are rescued by the slice above. Slice 0 is rescued too: its +z neighbour (40)
            // equals the target. So nothing fails.
            Assert.AreEqual(0, withDta.TotalFailed);
        }

        static System.Collections.Generic.IEnumerable<(double, double, double)> GridPoints(DoseMatrixOptimal g)
        {
            for (int k = 0; k < g.DimensionZ; k++)
                for (int j = 0; j < g.DimensionY; j++)
                    for (int i = 0; i < g.DimensionX; i++)
                        yield return (g.X0 + i * g.XRes, g.Y0 + j * g.YRes, g.Z0 + k * g.ZRes);
        }

        [TestMethod]
        public void CompareAtEveryGridPointMatchesWholeGridComparison()
        {
            var rng = new Random(1);
            double[] a = Enumerable.Range(0, 5 * 4 * 3).Select(_ => 10 + 90 * rng.NextDouble()).ToArray();
            double[] b = a.Select(v => v * (1 + 0.05 * (rng.NextDouble() - 0.5))).ToArray();
            var source = new DoseMatrixOptimal(5, 4, 3, 0, 0, 0, 1, 1, 2, a);
            var target = new DoseMatrixOptimal(5, 4, 3, 0, 0, 0, 1, 1, 2, b);
            foreach (var dta in new[] { Global(0.02, 1, 0.2), Local(0.02, 1, 0.2), Global(0.01), Local(0.03, 2) })
            {
                var whole = dta.Global ? mathematics.CompareGlobal(source, target, dta) : mathematics.CompareLocal(source, target, dta);
                var atPoints = HandWrittenComparer.CompareAtPoints(source, target, dta, GridPoints(source));
                Assert.AreEqual(whole.TotalCount, atPoints.TotalCount, dta.ShortToString());
                Assert.AreEqual(whole.TotalCompared, atPoints.TotalCompared, dta.ShortToString());
                Assert.AreEqual(whole.TotalFailed, atPoints.TotalFailed, dta.ShortToString());
            }
        }

        [TestMethod]
        public void CompareAtPointsUsesOnlyTheGivenPoints()
        {
            // Only the middle point differs. Comparing at the two outer points finds no failure; at the middle, one.
            var source = Row(40, 50, 60);
            var target = Row(40, 80, 60);
            var outer = HandWrittenComparer.CompareAtPoints(source, target, Global(0.03), new[] { (0.0, 0.0, 0.0), (2.0, 0.0, 0.0) });
            var middle = HandWrittenComparer.CompareAtPoints(source, target, Global(0.03), new[] { (1.0, 0.0, 0.0) });
            Assert.AreEqual(0, outer.TotalFailed);
            Assert.AreEqual(1, middle.TotalFailed);
        }

        [TestMethod]
        public void CompareAtPointsCountsButSkipsPointsOutsideTheGrids()
        {
            var grid = Row(40, 50, 60);
            var result = HandWrittenComparer.CompareAtPoints(grid, grid, Global(0.03), new[] { (1.0, 0.0, 0.0), (5.0, 0.0, 0.0) });
            Assert.AreEqual(2, result.TotalCount);
            Assert.AreEqual(1, result.TotalCompared);
        }

        /// <summary>
        /// The scans tabs' strict rule is its own code, along a line. On the same curves it must give the hand-written
        /// comparison's verdict at every point, so it traces back to it too.
        /// </summary>
        [TestMethod]
        public void TheScansStrictRuleGivesTheHandWrittenVerdictAtEveryPoint()
        {
            var random = new Random(20261229);
            int passed = 0, failed = 0, skipped = 0;
            for (int n = 0; n < 300; n++)
            {
                double[] r = Enumerable.Range(0, 40).Select(i => 100 / (1 + Math.Exp((i - 20) / 3.0)) + 4 * random.NextDouble()).ToArray();
                double[] e = r.Select(v => v * (1 + 0.1 * (random.NextDouble() - 0.5)) + 2 * random.NextDouble()).ToArray();
                double percent = 0.5 + 3 * random.NextDouble(), distance = n % 4 == 0 ? 0 : 0.5 * (n % 7), threshold = 10 * (n % 3);
                bool local = n % 2 == 1;
                var options = new Profiles.ProfileComparisonOptions(percent, distance, Profiles.ProfileTest.Strict, Local: local);
                var (values, analyzed, _) = Profiles.ProfileComparison.Strict(
                    Enumerable.Range(0, r.Length).Select(i => (double)i).ToArray(), r, x => At(e, x), x => At(r, x), options, threshold);

                var (source, target) = (Row(r), Row(e));
                var dta = local ? Local(percent / 100, distance, threshold / 100) : Global(percent / 100, distance, threshold / 100);
                Assert.AreEqual(local ? mathematics.CompareLocal(source, target, dta).TotalCompared : mathematics.CompareGlobal(source, target, dta).TotalCompared, analyzed);
                for (int i = 0; i < r.Length; i++)
                {
                    var one = HandWrittenComparer.CompareAtPoints(source, target, dta, new[] { ((double)i, 0.0, 0.0) });
                    double expected = one.TotalCompared == 0 ? double.NaN : one.TotalFailed;
                    Assert.AreEqual(expected, values[i], $"case {n}, point {i}: {options}");
                    if (double.IsNaN(expected)) skipped++; else if (expected == 0) passed++; else failed++;
                }
            }
            Assert.IsTrue(passed > 1000 && failed > 1000 && skipped > 1000, $"{passed} passed, {failed} failed, {skipped} below the threshold");

            static double? At(double[] curve, double x)
            {
                if (x < 0 || x > curve.Length - 1) return null;
                int i = Math.Min((int)x, curve.Length - 2);
                return curve[i] + (x - i) * (curve[i + 1] - curve[i]);
            }
        }

        [TestMethod]
        public void SelfComparisonCountsEveryPointAndFailsNone()
        {
            var grid = new DoseMatrixOptimal(4, 3, 2, -1.5, 2, 7, 0.5, 0.5, 2, Enumerable.Range(1, 24).Select(v => (double)v).ToArray());
            var result = mathematics.CompareGlobal(grid, grid, Global(0.0, distance: 1));
            Assert.AreEqual(24, result.TotalCount);
            Assert.AreEqual(24, result.TotalCompared);
            Assert.AreEqual(0, result.TotalFailed);
        }
    }
}
