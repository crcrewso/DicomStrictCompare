using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using DSC.Library;
using DSC.Library.Comparing;
using DSC.Library.Gamma;
using DSC.Library.Matching;
using DSC.Library.Results.DICOM;
using DSC.Library.Checks;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace DSC.Library.Tests
{
    /// <summary>The jaw edge check, gamma's normalization, pairs at once, and run settings in the study file (2026-11-15).</summary>
    [TestClass]
    public class RunSettingsTests
    {
        private static RTDoseWithPlan Dose(string stem) =>
            RTFolderReader.Read(TestData.ResourcesDirectory!, headersOnly: true).Doses
                .Single(d => Path.GetFileName(d.Dose.SourcePath) == $"RD.UnitTest.{stem}.dcm");

        [TestMethod]
        public void AReferenceOpenFieldsEdgesMatchItsJaws()
        {
            var d = Dose("P1Ref.X-100A-10.0-1");
            var r = JawEdgeCheck.For(DoseGridReader.Read(d.Dose.SourcePath), d.Beam);
            Assert.IsTrue(r.Checked, r.NotCheckedReason);
            Assert.IsTrue(r.Agrees, r.Summary + " " + string.Join(", ", r.Edges.Select(e => $"{e.Jaw} {e.ExpectedMm:0.0}/{e.DoseEdgeMm:0.0}")));
            Assert.AreEqual(4, r.Edges.Count);
        }

        [TestMethod]
        [DataRow("P1Ref.F-100A-10.0-1", 0.3)]
        [DataRow("P1 2 mm.F-100A-10.0-0.2", 0.3)]
        [DataRow("P1 Acuros.F-100X-10.0-1", 0.5)]
        [DataRow("P1 5 mm.F-100A-10.0-5", JawEdgeCheck.ToleranceMm)]
        public void AnFffFieldsSteepestFallsMatchItsJaws(string stem, double withinMm)
        {
            var d = Dose(stem);
            Assert.AreEqual(true, d.Beam!.IsFluenceModeFff);
            var r = JawEdgeCheck.For(DoseGridReader.Read(d.Dose.SourcePath), d.Beam);
            Assert.AreEqual("jaws and steepest falls agree", r.Summary);
            foreach (var e in r.Edges) Assert.AreEqual(e.ExpectedMm, e.DoseEdgeMm, withinMm, e.Jaw);
        }

        /// <summary>A dose peaked like a large FFF field's: half the centre's dose is well inside the jaws, the steepest fall isn't.</summary>
        [TestMethod]
        public void OnlyFffBeamsTakeTheSteepestFall()
        {
            var (fff, flat) = (Dose("P1Ref.F-100A-10.0-1"), Dose("P1Ref.X-100A-10.0-1"));
            double axis = fff.Beam!.IsocenterPosition[0];
            var peaked = Changed(DoseGridReader.Read(fff.Dose.SourcePath), (dose, x) => dose * Math.Max(0, 1 - 0.011 * Math.Abs(x - axis)));
            var steepest = JawEdgeCheck.For(peaked, fff.Beam);
            Assert.IsTrue(steepest.Agrees, steepest.Summary);
            var half = JawEdgeCheck.For(peaked, flat.Beam);
            StringAssert.Contains(half.Summary, "50% edge");
            CollectionAssert.AreEqual(new[] { "X1", "X2" }, half.Disagreeing.Select(e => e.Jaw).ToArray());
        }

        [TestMethod]
        public void AShiftedFffDoseDisagreesAndACutOneIsNotChecked()
        {
            var d = Dose("P1Ref.F-100A-10.0-1");
            var grid = DoseGridReader.Read(d.Dose.SourcePath);
            var shifted = JawEdgeCheck.For(Changed(grid, (dose, _) => dose, shiftX: 3), d.Beam);
            CollectionAssert.AreEqual(new[] { "X1", "X2" }, shifted.Disagreeing.Select(e => e.Jaw).ToArray());
            StringAssert.Contains(shifted.Summary, "steepest fall");
            // The grid ends 20 mm inside the X2 edge, so the steepest fall left there is the beam's own slope.
            double iso = d.Beam!.IsocenterPosition[0];
            Assert.AreEqual("no clear edge inside the grid", JawEdgeCheck.For(Changed(grid, (dose, _) => dose, endX: iso + 30), d.Beam).NotCheckedReason);
        }

        /// <summary>A 3 mm window on a 1 mm grid let noise move the edge; 6 mm holds (design/fff-edges.md).</summary>
        [TestMethod]
        public void NoiseDoesNotMoveAnFffEdge()
        {
            var d = Dose("P1Ref.F-100A-10.0-1");
            var random = new Random(1);
            var noisy = Changed(DoseGridReader.Read(d.Dose.SourcePath), (dose, _) => dose * (1 + 0.02 * (2 * random.NextDouble() - 1)));
            var r = JawEdgeCheck.For(noisy, d.Beam);
            Assert.IsTrue(r.Checked, r.NotCheckedReason);
            foreach (var e in r.Edges) Assert.AreEqual(e.ExpectedMm, e.DoseEdgeMm, 1.0, e.Jaw);
        }

        private static DoseMatrixOptimal Changed(DoseMatrixOptimal g, Func<double, double, double> dose, double shiftX = 0, double endX = double.MaxValue)
        {
            int nx = Enumerable.Range(0, g.DimensionX).Count(i => g.X0 + i * g.XRes <= endX);
            var values = new double[nx * g.DimensionY * g.DimensionZ];
            for (int i = 0; i < values.Length; i++)
            {
                int x = i % nx, row = i / nx;
                values[i] = dose(g.DoseValues[row * g.DimensionX + x], g.X0 + x * g.XRes);
            }
            return new DoseMatrixOptimal(nx, g.DimensionY, g.DimensionZ, g.X0 + shiftX, g.Y0, g.Z0, g.XRes, g.YRes, g.ZRes, values);
        }

        [TestMethod]
        public void ElectronsAndMissingPlansAreNotChecked()
        {
            var e = Dose("P1Ref.e-100A-10.0-1-13");
            var grid = DoseGridReader.Read(e.Dose.SourcePath);
            StringAssert.Contains(JawEdgeCheck.For(grid, e.Beam).NotCheckedReason, "electron");
            StringAssert.Contains(JawEdgeCheck.For(grid, null).NotCheckedReason, "no plan");
            Assert.AreEqual("not checked (no plan)", JawEdgeCheck.Describe(JawEdgeCheck.For(grid, null), null));
        }

        [TestMethod]
        public void GlobalGammaNormalizesToTheChosenMaximum()
        {
            var folder = RTFolderReader.Read(TestData.ResourcesDirectory!, headersOnly: true);
            var pair = DoseMatcher.Match(folder.Doses, folder.Doses, DoseMatchStrategy.Identifier).Pairs
                .Single(p => Path.GetFileName(p.Source.Dose.SourcePath) == "RD.UnitTest.P1Ref.X-100A-10.0-1.dcm");
            var batch = new BatchComparer(DoseGridReader.Read) { SkipIdenticalPairs = false };
            var options = new GammaOptions(3, 3, LowDoseThresholdPercent: 10, MaxGamma: 1.1, SkipOncePassed: true, RandomSubset: 2000, RandomSeed: 1);
            var cax = batch.CompareGamma(new[] { pair }, options, maximum: MaximumKind.CaxMax).Outcomes.Single();
            var global = batch.CompareGamma(new[] { pair }, options).Outcomes.Single();
            Assert.AreEqual(MaximumKind.CaxMax, cax.Maximum!.Used, cax.Maximum.Note);
            Assert.AreEqual(cax.Maximum.Dose, cax.Gamma!.GlobalNormalization, 1e-12);
            var grid = DoseGridReader.Read(pair.Source.Dose.SourcePath);
            Assert.AreEqual(grid.MaxPointDose.Dose, global.Gamma!.GlobalNormalization, 1e-12);
        }

        [TestMethod]
        public void GammaOutcomesKeepTheCountsNotTheValues()
        {
            // RV1: a grid of gamma per outcome, held for the session, ran 26 pairs at 1 mm to about 21 GB.
            var folder = RTFolderReader.Read(TestData.ResourcesDirectory!, headersOnly: true);
            var pair = DoseMatcher.Match(folder.Doses, folder.Doses, DoseMatchStrategy.Identifier).Pairs
                .Single(p => Path.GetFileName(p.Source.Dose.SourcePath) == "RD.UnitTest.P1Ref.X-100A-10.0-1.dcm");
            var options = new GammaOptions(3, 3, LowDoseThresholdPercent: 10, MaxGamma: 1.1, SkipOncePassed: true, RandomSubset: 2000, RandomSeed: 1);
            var lean = new BatchComparer(DoseGridReader.Read) { SkipIdenticalPairs = false }.CompareGamma(new[] { pair }, options).Outcomes.Single().Gamma!;
            var full = new BatchComparer(DoseGridReader.Read) { SkipIdenticalPairs = false, KeepGammaValues = true }.CompareGamma(new[] { pair }, options).Outcomes.Single().Gamma!;
            Assert.IsFalse(lean.HasValues);
            Assert.AreEqual(0, lean.Gamma.Length);
            Assert.IsTrue(full.HasValues);
            Assert.AreEqual(full.Shape.Aggregate(1, (a, b) => a * b), full.Gamma.Length);
            Assert.AreEqual(full.Analyzed, lean.Analyzed);
            Assert.AreEqual(full.Passed, lean.Passed);
            Assert.AreEqual(full.MaxGammaFound, lean.MaxGammaFound);
            Assert.AreEqual(full.NotReached, lean.NotReached);
            Assert.AreEqual(full.ToString(), lean.ToString());
        }

        /// <summary>Free memory, not the machine's total, sizes pairs at once and readers (2026-11-15).</summary>
        [TestMethod]
        public void FreeMemoryIsWhatIsAvailableNotTheTotal()
        {
            long free = FreeMemory.Bytes(), total = GC.GetGCMemoryInfo().TotalAvailableMemoryBytes;
            Assert.IsTrue(free > 0 && free <= total, $"free {free / 1e9:0.0} GB, total {total / 1e9:0.0} GB");
            if (!OperatingSystem.IsLinux()) return;
            long kernel = long.Parse(File.ReadLines("/proc/meminfo").First(l => l.StartsWith("MemAvailable:"))
                .Split(' ', StringSplitOptions.RemoveEmptyEntries)[1]) * 1024;
            Assert.AreEqual(Math.Min(kernel, total), free, 0.05 * total, "within 5% of the kernel's MemAvailable, read a moment apart");
        }

        [TestMethod]
        public void PairsAtOnceFollowsMemoryAndTheEngine()
        {
            var folder = RTFolderReader.Read(TestData.ResourcesDirectory!, headersOnly: true);
            var pairs = DoseMatcher.Match(folder.Doses, folder.Doses, DoseMatchStrategy.Identifier).Pairs.ToArray();
            long pairBytes = pairs.Max(p => (long)(p.Source.Dose.DeclaredVoxelCount ?? 0) + (p.Target.Dose.DeclaredVoxelCount ?? 0)) * 8;
            // Half the budget per pair: exactly 3 pairs fit in 6 pairs' worth.
            Assert.AreEqual(Math.Min(3, CpuTopology.PhysicalCores), BatchComparer.PairsAtOnce(pairs, new HandWrittenComparer(), 6 * pairBytes));
            Assert.AreEqual(1, BatchComparer.PairsAtOnce(pairs, new HandWrittenComparer(), pairBytes));      // never fewer than 1
            Assert.AreEqual(Math.Min(2, pairs.Length), BatchComparer.PairsAtOnce(pairs, new MultiThreadComparer(), 1000 * pairBytes));
            Assert.AreEqual(Math.Min(CpuTopology.PhysicalCores, pairs.Length), BatchComparer.PairsAtOnce(pairs, new SingleThreadComparer(), 1000 * pairBytes));
            // A thread budget caps the pairs, and a budget of 1 is one pair at a time for every engine.
            Assert.AreEqual(Math.Min(3, pairs.Length), BatchComparer.PairsAtOnce(pairs, new SingleThreadComparer(), 1000 * pairBytes, threads: 3));
            Assert.AreEqual(1, BatchComparer.PairsAtOnce(pairs, new MultiThreadComparer(), 1000 * pairBytes, threads: 1));
            var one = new BatchComparer(DoseGridReader.Read, new SingleThreadComparer()) { SkipIdenticalPairs = false, Threads = 1 }
                .CompareMany(pairs.Take(3), new[] { new Criterion(new Dta(true, 0.10, 0.03, 3, relative: true), true) });
            Assert.AreEqual(1, one.DegreeOfParallelism);

            // The read queue's readers and held pairs each hold a pair, so readers + held + workers must fit (RV2).
            var queue = new BatchComparer.ReadQueue(4, 2);
            Assert.AreEqual(queue, BatchComparer.QueueThatFits(pairs, queue, workers: 2, availableBytes: 40 * pairBytes));   // 20 fit
            Assert.AreEqual(new BatchComparer.ReadQueue(2, 2), BatchComparer.QueueThatFits(pairs, queue, workers: 2, availableBytes: 12 * pairBytes));   // 6 fit
            Assert.AreEqual(new BatchComparer.ReadQueue(1, 1), BatchComparer.QueueThatFits(pairs, queue, workers: 2, availableBytes: 8 * pairBytes));    // 4 fit
            Assert.IsNull(BatchComparer.QueueThatFits(pairs, queue, workers: 2, availableBytes: 6 * pairBytes));   // 3 fit: no room for a queue
            // Workers chosen from memory leave room for one reader and the held pairs.
            int fit = 6, workers = BatchComparer.PairsAtOnce(pairs, new SingleThreadComparer(), 2 * fit * pairBytes, threads: 64, queue: queue);
            Assert.AreEqual(Math.Min(fit - 3, pairs.Length), workers);
            var used = BatchComparer.QueueThatFits(pairs, queue, workers, 2 * fit * pairBytes)!;
            Assert.IsTrue(workers + used.Readers + used.PairsHeld <= fit, $"{workers} workers, {used}");
        }

        [TestMethod]
        public void GammaCountsItsWorkingMemory()
        {
            var folder = RTFolderReader.Read(TestData.ResourcesDirectory!, headersOnly: true);
            var pairs = DoseMatcher.Match(folder.Doses, folder.Doses, DoseMatchStrategy.Identifier).Pairs.ToArray();
            var largest = pairs.MaxBy(p => BatchComparer.PairBytes(p, gamma: true))!;
            long grids = BatchComparer.PairBytes(largest, gamma: false), withGamma = BatchComparer.PairBytes(largest, gamma: true);
            Assert.AreEqual(grids + (largest.Source.Dose.DeclaredVoxelCount ?? 0) * BatchComparer.GammaBytesPerVoxel, withGamma);
            Assert.AreEqual(10, BatchComparer.PairsThatFit(pairs, 20 * withGamma, gamma: true));
            Assert.IsTrue(BatchComparer.PairsThatFit(pairs, 20 * withGamma)! > 10);
        }

        [TestMethod]
        public void TheReadQueueComesFromTheRunSettings()
        {
            var run = new RunSettings(MaximumKind.CaxMax, PartialTargetReads: true, Readers: 2, PairsHeld: 4);
            Assert.AreEqual(new BatchComparer.ReadQueue(2, 4), run.Queue);
            Assert.AreEqual(new BatchComparer.ReadQueue(2, 2), (run with { PairsHeld = null }).Queue);
            Assert.IsNull(RunSettings.Default.Queue);
            Assert.AreEqual(ComparerKind.HandWritten, RunSettings.Default.ComparerOrDefault.Kind);
        }
    }
}
