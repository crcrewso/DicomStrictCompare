using System;
using System.IO;
using System.Linq;
using DSC.Library;
using DSC.Library.Comparing;
using DSC.Library.Gamma;
using DSC.Library.Matching;
using DSC.Library.Results.DICOM;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace DSC.Library.Tests
{
    /// <summary>
    /// Byte-identical pairs skip the engines (<see cref="BatchComparer.SkipIdenticalPairs"/>): every criterion passes
    /// with every voxel compared. Pairs that differ must give exactly what they gave before.
    /// </summary>
    [TestClass]
    public class IdenticalPairsTests
    {
        private static readonly Criterion[] Criteria =
        {
            new(new Dta(true, 0.10, 0.001, 0, relative: true), true),
            new(new Dta(true, 0.10, 0.03, 2, relative: false), false),
            Criterion.ForGamma(new GammaOptions(3, 2, LowDoseThresholdPercent: 10, MaxGamma: 1.1, SkipOncePassed: true, RandomSubset: 200, RandomSeed: 1)),
        };

        private static readonly string[] Files =
        {
            "RD.UnitTest.P1Ref.X-100A-10.0-1.dcm", "RD.UnitTest.P1 5 mm.X-100A-10.0-5.dcm", "RD.UnitTest.P1Ref.e-100A-10.0-1-13.dcm",
        };

        private static MatchedDosePair[] SelfPairs()
        {
            var folder = RTFolderReader.Read(TestData.ResourcesDirectory!, headersOnly: true);
            return DoseMatcher.Match(folder.Doses, folder.Doses, DoseMatchStrategy.Identifier).Pairs
                .Where(p => Files.Contains(Path.GetFileName(p.Source.Dose.SourcePath))).ToArray();
        }

        /// <summary>Pairs on one grid whose doses differ: varied MU, and AAA against Acuros.</summary>
        private static MatchedDosePair[] DifferentPairs()
        {
            var folder = RTFolderReader.Read(TestData.ResourcesDirectory!, headersOnly: true);
            var self = DoseMatcher.Match(folder.Doses, folder.Doses, DoseMatchStrategy.Identifier).Pairs;
            RTDoseWithPlan Dose(string stem) => folder.Doses.Single(d => Path.GetFileName(d.Dose.SourcePath) == $"RD.UnitTest.{stem}.dcm");
            MatchedDosePair Pair(string s, string t) => self.First() with { Source = Dose(s), Target = Dose(t) };
            return new[]
            {
                Pair("P5 Varied MU.X-095A-10.0-1", "P5 Varied MU.X-101A-10.0-1"),
                Pair("P1Ref.X-100A-10.0-1", "P1 Acuros.X-100X-10.0-1"),
            };
        }

        [TestMethod]
        public void AnIdenticalPairPassesEveryCriterionWithEveryVoxelCompared()
        {
            Assert.IsTrue(TestData.Found, "resources folder not found");
            var outcomes = new BatchComparer(DoseGridReader.Read, new MultiThreadComparer()).CompareMany(SelfPairs(), Criteria).Outcomes;
            Assert.AreEqual(SelfPairs().Length * Criteria.Length, outcomes.Count);
            foreach (var o in outcomes)
            {
                Assert.IsTrue(o.Succeeded, o.Failure);
                Assert.IsTrue(o.Identical, o.ToString());
                Assert.AreEqual(o.Comparison!.TotalCount, o.Comparison.TotalCompared, "every voxel compared");
                Assert.IsTrue(o.Comparison.TotalCount > 1000);
                Assert.AreEqual(0, o.Comparison.TotalFailed);
                Assert.AreEqual(0.0, o.PercentFailed);
                Assert.IsNull(o.Gamma, "no gamma was run");
            }
        }

        [TestMethod]
        public void PairsThatDifferGiveWhatTheyGaveBefore()
        {
            var pairs = DifferentPairs();
            var on = new BatchComparer(DoseGridReader.Read, new MultiThreadComparer()).CompareMany(pairs, Criteria).Outcomes;
            var off = new BatchComparer(DoseGridReader.Read, new MultiThreadComparer()) { SkipIdenticalPairs = false }.CompareMany(pairs, Criteria).Outcomes;
            Assert.AreEqual(off.Count, on.Count);
            for (int i = 0; i < on.Count; i++)
            {
                Assert.IsFalse(on[i].Identical, on[i].ToString());
                Assert.AreEqual(off[i].Comparison!.TotalCompared, on[i].Comparison!.TotalCompared, on[i].ToString());
                Assert.AreEqual(off[i].Comparison!.TotalFailed, on[i].Comparison!.TotalFailed, on[i].ToString());
                Assert.IsTrue(on[i].Comparison!.TotalFailed > 0, "these pairs differ");
            }
        }

        /// <summary>A card that fails partway: the processor's counts, and a reason for the caller to show (crane, 2026-12-29).</summary>
        [TestMethod]
        public void ACardThatFailsLeavesTheCountsAndSaysWhy()
        {
            var card = OpenClGamma.TryCreate(out string reason);
            if (card is null) Assert.Inconclusive(reason);
            card.Dispose();   // every use of it now throws
            var folder = RTFolderReader.Read(TestData.ResourcesDirectory!, headersOnly: true);
            RTDoseWithPlan Dose(string stem) => folder.Doses.Single(d => Path.GetFileName(d.Dose.SourcePath) == $"RD.UnitTest.{stem}.dcm");
            var pair = SelfPairs()[0] with { Source = Dose("P1 5 mm.X-100A-10.0-5"), Target = Dose("P1 5 mm.F-100A-10.0-5") };
            var gamma = new[] { Criterion.ForGamma(new GammaOptions(3, 2, LowDoseThresholdPercent: 10, MaxGamma: 1.1, SkipOncePassed: true)) };
            var without = new BatchComparer(DoseGridReader.Read, new MultiThreadComparer());
            var with = new BatchComparer(DoseGridReader.Read, new MultiThreadComparer()) { GammaCard = card };
            var (a, b) = (without.CompareMany(new[] { pair }, gamma).Outcomes.Single(), with.CompareMany(new[] { pair }, gamma).Outcomes.Single());
            Assert.IsTrue(b.Succeeded, b.Failure);
            Assert.AreEqual((a.Comparison!.TotalCompared, a.Comparison.TotalFailed), (b.Comparison!.TotalCompared, b.Comparison.TotalFailed));
            Assert.AreEqual(a.Comparer, b.Comparer);
            Assert.IsNull(without.GammaCardFailure);
            Assert.IsNotNull(with.GammaCardFailure);
        }

        [TestMethod]
        public void WithPartialTargetReadsAnIdenticalTargetIsReadWholeAndADifferentOneIsNot()
        {
            var dta = Criteria.Where(c => c.Gamma is null).ToArray();   // gamma reads the target whole anyway
            var batch = new BatchComparer(DoseGridReader.Read, new MultiThreadComparer()) { PartialTargetReads = true };
            foreach (var o in batch.CompareMany(SelfPairs(), dta).Outcomes)
            {
                Assert.IsTrue(o.Identical, o.ToString());
                Assert.AreEqual(1.0, o.TargetFractionRead!.Value, 1e-12, "read whole to compare the whole volume");
                Assert.AreEqual(o.Comparison!.TotalCount, o.Comparison.TotalCompared);
            }
            var pairs = DifferentPairs();
            var on = batch.CompareMany(pairs, dta).Outcomes;
            var off = new BatchComparer(DoseGridReader.Read, new MultiThreadComparer()) { PartialTargetReads = true, SkipIdenticalPairs = false }
                .CompareMany(pairs, dta).Outcomes;
            for (int i = 0; i < on.Count; i++)
            {
                Assert.IsFalse(on[i].Identical);
                Assert.AreEqual(off[i].TargetFractionRead, on[i].TargetFractionRead, "a target that differs keeps its partial read");
                Assert.AreEqual(off[i].Comparison!.TotalCompared, on[i].Comparison!.TotalCompared);
                Assert.AreEqual(off[i].Comparison!.TotalFailed, on[i].Comparison!.TotalFailed);
            }
        }

        [TestMethod]
        public void OneBitOrOneMillimetreIsNotIdentical()
        {
            var values = Enumerable.Range(0, 4 * 3 * 2).Select(i => i * 0.5).ToArray();
            var a = new DoseMatrixOptimal(4, 3, 2, 0, 0, 0, 1, 1, 1, values);
            Assert.IsTrue(BatchComparer.AreIdentical(a, new DoseMatrixOptimal(4, 3, 2, 0, 0, 0, 1, 1, 1, values)));

            var bit = (double[])values.Clone();
            bit[17] = BitConverter.Int64BitsToDouble(BitConverter.DoubleToInt64Bits(bit[17]) ^ 1);
            Assert.IsFalse(BatchComparer.AreIdentical(a, new DoseMatrixOptimal(4, 3, 2, 0, 0, 0, 1, 1, 1, bit)), "last bit of one voxel");
            Assert.IsFalse(BatchComparer.AreIdentical(a, new DoseMatrixOptimal(4, 3, 2, 1, 0, 0, 1, 1, 1, values)), "origin moved 1 mm");
            Assert.IsFalse(BatchComparer.AreIdentical(a, new DoseMatrixOptimal(2, 3, 4, 0, 0, 0, 1, 1, 1, values)), "same voxels, other shape");
        }

        [TestMethod]
        public void ReadRowsMatchSkipsUnreadRowsButNeedsOneRead()
        {
            var values = Enumerable.Range(0, 4 * 3 * 2).Select(i => i * 0.5).ToArray();
            var a = new DoseMatrixOptimal(4, 3, 2, 0, 0, 0, 1, 1, 1, values);
            var partly = (double[])values.Clone();
            for (int i = 0; i < 4 * 3; i++) partly[i] = DoseGridReader.PartialDoseGrid.Unread;   // plane 0 unread
            Assert.IsTrue(BatchComparer.ReadRowsMatch(a, new DoseMatrixOptimal(4, 3, 2, 0, 0, 0, 1, 1, 1, partly)));
            partly[20] += 1;
            Assert.IsFalse(BatchComparer.ReadRowsMatch(a, new DoseMatrixOptimal(4, 3, 2, 0, 0, 0, 1, 1, 1, partly)));
            var none = Enumerable.Repeat(DoseGridReader.PartialDoseGrid.Unread, values.Length).ToArray();
            Assert.IsFalse(BatchComparer.ReadRowsMatch(a, new DoseMatrixOptimal(4, 3, 2, 0, 0, 0, 1, 1, 1, none)));
        }
    }
}
