using System;
using System.IO;
using System.Linq;
using DSC.Library.Profiles;
using DSC.Library.Results.DICOM;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace DSC.Library.Tests
{
    /// <summary>
    /// MP1: a scan pairs with the finest-grid matching dose of each algorithm (crcrewso, 2026-12-01). The reference folder
    /// holds the same 10 MV open field calculated on 1, 2 and 5 mm grids, and once with Acuros.
    /// </summary>
    [TestClass]
    public class FinestDoseTests
    {
        [TestMethod]
        public void TheFinestGridOfEachAlgorithmIsChosenAndTheRestPassedOver()
        {
            if (!TestData.Found) Assert.Inconclusive("resources/ not found");
            var doses = RTFolderReader.Read(TestData.ResourcesDirectory!, headersOnly: true).Doses
                .Where(d => d.Beam is not null && Path.GetFileName(d.Dose.SourcePath).Contains(".X-100"))
                .Where(d => d.Plan!.RTPlanLabel is "P1Ref" or "P1 2 mm" or "P1 5 mm" or "P1 Acuros")
                .ToArray();
            Assert.AreEqual(4, doses.Length, string.Join(", ", doses.Select(d => Path.GetFileName(d.Dose.SourcePath))));
            var candidates = doses.Select(d => new ScanDoseCandidate(d, ScanDoseMatching.FromPlan(d.Beam!).Setup!, Array.Empty<string>())).ToArray();

            var (chosen, passed) = ScanDoseMatching.ChooseFinest(candidates, d => d.Plan!.RTPlanLabel!.Contains("Acuros") ? "AXB" : "AAA");

            CollectionAssert.AreEquivalent(new[] { "P1Ref", "P1 Acuros" }, chosen.Select(c => c.Dose.Plan!.RTPlanLabel).ToArray(),
                "AAA's finest (1 mm) and the one AXB dose");
            CollectionAssert.AreEquivalent(new[] { "P1 2 mm", "P1 5 mm" }, passed.Select(p => p.Dose.Dose.Plan!.RTPlanLabel).ToArray());
            Assert.IsTrue(passed.All(p => p.Reason.Contains("coarser than")), passed[0].Reason);
        }

        /// <summary>MP3: a header fix recalculates only its scans, and Merge puts them back into the whole run.</summary>
        [TestMethod]
        public void APartialRunMergesIntoTheWholeOne()
        {
            if (!TestData.Found) Assert.Inconclusive("resources/ not found");
            string scans = Path.Combine(TestData.ResourcesDirectory!, "ptw scans");
            var options = new ProfileComparisonOptions(1, 1, ProfileTest.Gamma, ProfileReference.Measured, 10, 10, false);
            var whole = ProfileBatch.Run(scans, TestData.ResourcesDirectory!, new ProfileBatchOptions(options));
            Assert.AreEqual(11, whole.Unmatched.Count, "the 6 MV scans pair with none of the 10 MV doses");

            Func<ScanRef, bool> scanTwo = s => s.ScanNumber == 2;
            var part = ProfileBatch.Run(scans, TestData.ResourcesDirectory!, new ProfileBatchOptions(options, OnlyScans: scanTwo));
            Assert.AreEqual(1, part.Unmatched.Count, "only scan 2 was run");

            var merged = ProfileBatch.Merge(whole, part, scanTwo);
            Assert.AreEqual(11, merged.Unmatched.Count);
            Assert.AreEqual(1, merged.Unmatched.Count(u => u.Scan.ScanNumber == 2));
            Assert.IsTrue(merged.Unmatched.Any(u => ReferenceEquals(u, part.Unmatched[0])), "scan 2's entry comes from the partial run");
            Assert.AreEqual(whole.Scans, merged.Scans);
        }

        [TestMethod]
        public void OneAlgorithmGivesOneDose()
        {
            if (!TestData.Found) Assert.Inconclusive("resources/ not found");
            var doses = RTFolderReader.Read(TestData.ResourcesDirectory!, headersOnly: true).Doses
                .Where(d => d.Beam is not null && Path.GetFileName(d.Dose.SourcePath).Contains(".X-100")).ToArray();
            var candidates = doses.Select(d => new ScanDoseCandidate(d, ScanDoseMatching.FromPlan(d.Beam!).Setup!, Array.Empty<string>())).ToArray();
            var (chosen, passed) = ScanDoseMatching.ChooseFinest(candidates, _ => null);
            Assert.AreEqual(1, chosen.Count);
            Assert.AreEqual(candidates.Length - 1, passed.Count);
        }
    }
}
