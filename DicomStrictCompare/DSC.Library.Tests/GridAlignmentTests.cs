using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using DSC.Library;
using DSC.Library.Checks;
using DSC.Library.Comparing;
using DSC.Library.Gamma;
using DSC.Library.Matching;
using DSC.Library.Results.DICOM;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace DSC.Library.Tests
{
    /// <summary>FX48: grids less than 0.1% of a voxel apart are compared as if they were aligned, and no others are moved.</summary>
    [TestClass]
    public class GridAlignmentTests
    {
        private const int N = 12;

        private static DoseMatrixOptimal Grid(double spacing, double x0 = 0, double y0 = 0, double z0 = 0, double scale = 1, int n = N) =>
            new(n, n, n, x0, y0, z0, spacing, spacing, spacing, Enumerable.Range(0, n * n * n)
                .Select(i => (50 + 2.0 * (i % n) + 3 * (i / n % n) + 4 * (i / (n * n))) * (i % 5 == 0 ? scale : 1)).ToArray());

        [TestMethod]
        [DataRow(1.0, 1.0)]
        [DataRow(2.5, 2.5)]
        [DataRow(1.0, 3.0)]     // the evaluated coarser, then finer
        [DataRow(3.0, 1.0)]
        [DataRow(2.0, 3.0)]     // neither spacing a whole number of the other
        public void OnlyAShiftUnderATenthOfAPercentIsIgnored(double reference, double evaluated)
        {
            double fine = Math.Min(reference, evaluated);
            var r = Grid(reference, -10, -20, -30);
            foreach (int voxels in new[] { 0, 1, -4 })
                foreach (double sign in new[] { 1.0, -1.0 })
                {
                    double at = -20 + voxels * fine;
                    var under = GridAlignment.Align(r, Grid(evaluated, -10, at + sign * 0.00099 * fine, -30));
                    Assert.AreEqual(at, under.Y0, 1e-12, $"{voxels} voxels along, just under the limit");
                    var over = Grid(evaluated, -10, at + sign * 0.00101 * fine, -30);
                    Assert.AreSame(over, GridAlignment.Align(r, over), $"{voxels} voxels along, just over the limit");
                }
            var same = Grid(evaluated, -10, -20, -30);
            Assert.AreSame(same, GridAlignment.Align(r, same), "aligned already");
        }

        [TestMethod]
        public void ASpacingIsJudgedAtTheFarEdge()
        {
            // 11 steps: the last voxel is off by 11 times the difference in spacing.
            DoseMatrixOptimal With(double spacing) => new(N, 1, 1, 0, 0, 0, spacing, 2, 2, new double[N]);
            var r = With(2);
            Assert.AreEqual(2, GridAlignment.Align(r, With(2 + 0.0019 / 11)).XRes);
            var over = With(2 + 0.0021 / 11);
            Assert.AreSame(over, GridAlignment.Align(r, over));
            Assert.AreEqual(6, GridAlignment.Align(r, With(6 - 0.0019 / 11)).XRes, 1e-12);
        }

        [TestMethod]
        public void TheDosesAreSharedAndTheMaximumMovesWithThem()
        {
            var e = Grid(2, 1e-7, 1e-7, 1e-7);
            var moved = GridAlignment.Align(Grid(2), e);
            Assert.AreSame(e.DoseValues, moved.DoseValues);
            Assert.AreEqual(22, moved.MaxPointDose.X);
            Assert.AreEqual(e.MaxPointDose.Dose, moved.MaxPointDose.Dose);
        }

        /// <summary>A run gives such a pair the aligned pair's counts, strict and gamma, on every engine; an identical one is found so.</summary>
        [TestMethod]
        public void ARunComparesThemAsAligned()
        {
            Assert.IsTrue(TestData.Found, "resources folder not found");
            var doses = RTFolderReader.Read(TestData.ResourcesDirectory!, headersOnly: true).Doses
                .Where(d => Path.GetFileName(d.Dose.SourcePath).Contains(".X-")).Take(2).ToArray();
            var pair = DoseMatcher.Match(doses, doses, DoseMatchStrategy.Identifier).Pairs.First(p => p.Source == doses[0]) with { Target = doses[1] };
            var criteria = new[]
            {
                new Criterion(new Dta(true, 0.10, 0.001, 0, relative: true), true),
                new Criterion(new Dta(true, 0.10, 0.02, 2, relative: true), true),
                Criterion.ForGamma(new GammaOptions(1, 1, LowDoseThresholdPercent: 10, MaxGamma: 1.1)),
            };
            foreach (var engine in DoseComparerEquivalenceTests.Comparers().Prepend(new HandWrittenComparer()))
            {
                IReadOnlyList<ComparisonOutcome> Run(double by, double scale) =>
                    new BatchComparer(path => path == doses[0].Dose.SourcePath ? Grid(2.5) : Grid(2.5, by, -by, by, scale), engine)
                        .CompareMany(new[] { pair }, criteria, 1).Outcomes;
                string Counts(IReadOnlyList<ComparisonOutcome> run) =>
                    string.Join(", ", run.Select(o => $"{o.Failure}{o.Comparison?.TotalCount}/{o.Comparison?.TotalCompared}/{o.Comparison?.TotalFailed}"));
                string aligned = Counts(Run(0, 1.1));
                foreach (double by in new[] { 1e-7, -1e-7, 0.0024, -0.0024 }) Assert.AreEqual(aligned, Counts(Run(by, 1.1)), $"{engine.Description}, {by} mm");
                Assert.AreNotEqual(aligned, Counts(Run(0.5, 1.1)), "a real shift is compared as one");
                Assert.IsTrue(Run(0.0024, 1).All(o => o.Identical));
                Assert.IsFalse(Run(0.0026, 1).Any(o => o.Identical));
                Assert.IsTrue(Run(0.0026, 1).All(o => o.Succeeded));
            }
        }

        /// <summary>A target read only where it's needed is placed before its rows are chosen, so nothing unread is used.</summary>
        [TestMethod]
        public void APartlyReadDoseIsAlignedToo()
        {
            Assert.IsTrue(TestData.Found, "resources folder not found");
            string File(string stem) => TestData.DoseFiles.Single(f => Path.GetFileName(f) == $"RD.UnitTest.{stem}.dcm");
            var source = DoseGridReader.Read(File("P1Ref.X-100A-10.0-1"));
            string other = File("P1 2 mm.X-100A-10.0-0.2");
            var engine = new MultiThreadComparer();
            ComparisonRun[] runs = { new(new Dta(true, 0.10, 0.02, 2, relative: true), true, source.MaxPointDose.Dose), new(new Dta(true, 0.5, 0.001, 0, relative: true), true, source.MaxPointDose.Dose) };
            foreach (double by in new[] { 1e-7, -1e-7, 0.0009, -0.0009 })
            {
                var moved = source.At(source.X0 + by, source.Y0 + by, source.Z0 + by, source.XRes, source.YRes, source.ZRes);
                var want = engine.CompareAll(moved, GridAlignment.Align(moved, DoseGridReader.Read(other)), runs);
                using var partial = BatchComparer.OpenTarget(other, moved, runs, null);
                Assert.IsTrue(partial.FractionRead < 1);
                var got = engine.CompareAll(moved, partial.Grid, runs);
                for (int n = 0; n < runs.Length; n++)
                {
                    Assert.AreEqual(want[n].TotalCompared, got[n].TotalCompared, $"{by} mm, criterion {n}");
                    Assert.AreEqual(want[n].TotalFailed, got[n].TotalFailed, $"{by} mm, criterion {n}");
                }
            }
        }

        [TestMethod]
        public void TheHeaderCheckIgnoresWhatTheComparisonDoes()
        {
            static GridGeometry G(double spacing, double x0) => new(new double?[] { spacing, spacing, spacing }, new[] { x0, 0, 0 }, new[] { 50, 50, 50 }, new double[] { 1, 0, 0, 0, 1, 0 });
            Assert.AreEqual(GridMismatchLevel.None, GridMismatch.Of(G(2.5, 0), G(2.5, 0.0024)).Level);
            Assert.AreEqual(GridMismatchLevel.Misaligned, GridMismatch.Of(G(2.5, 0), G(2.5, 0.0026)).Level);
        }
    }
}
