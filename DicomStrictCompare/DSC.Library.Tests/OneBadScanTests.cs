using System;
using System.IO;
using System.Linq;
using DSC.Library.Profiles;
using DSC.Library.Units;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace DSC.Library.Tests
{
    /// <summary>
    /// FX22 (crcrewso, 2026-12-21): "failure to load one file should also not stop the whole collection". A whole Water
    /// Tank folder stopped at the first profile whose positions repeat (one machine's diagonal 40 x 40 scans, another's
    /// processed PinPoint files): the header check threw, and the run with it.
    /// </summary>
    [TestClass]
    public class OneBadScanTests
    {
        private static Profile Scan(params double[] positions)
        {
            var beam = new BeamKey(Modality.Photon, 6, false, Distance.FromMillimetres(100), Distance.FromMillimetres(100),
                Distance.FromMillimetres(1000));
            var points = positions.Select(p => new ProfilePoint(Distance.FromMillimetres(p), Math.Abs(p) < 55 ? 1 : 0.05, null));
            return new Profile(beam, new ScanKey(CurveType.Inplane, Distance.FromMillimetres(100)), points);
        }

        [TestMethod]
        public void AScanWhosePositionsRepeatIsPassedByNotThrown()
        {
            var repeated = Scan(-80, -60, -40, -40, -20, 0, 20, 40, 60, 80);
            Assert.IsNull(ProfileLine.TryFrom(repeated, out var problem));
            StringAssert.Contains(problem, "strictly ascending");
            Assert.AreSame(ScanHeaderCheckResult.NotChecked, ScanHeaderCheck.Check(repeated));
            Assert.IsNull(ScanHeaderCheck.MirrorCheck(repeated, repeated, 30));
            Assert.AreEqual((null, null), ScanDoseMatching.InferredWedgeDirection(repeated));
        }

        [TestMethod]
        public void AnOrdinaryScanStillMakesALine()
        {
            Assert.IsNotNull(ProfileLine.TryFrom(Scan(-80, -60, -40, -20, 0, 20, 40, 60, 80), out var problem));
            Assert.IsNull(problem);
        }

        /// <summary>The committed scan file twice in one folder, one copy with a position repeated in its inplane scan (2).</summary>
        private static string FolderWithOneBadFile()
        {
            string folder = Path.Combine(Path.GetTempPath(), "dsc-fx22-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            File.Copy(TestData.PTWScan, Path.Combine(folder, "a good.mcc"));
            var lines = File.ReadAllLines(TestData.PTWScan).ToList();
            int scan2 = lines.FindIndex(l => l.Trim() == "BEGIN_SCAN  2");
            int data = lines.FindIndex(scan2, l => l.Trim() == "BEGIN_DATA");
            lines.Insert(data + 2, lines[data + 1]);   // the first point, twice
            File.WriteAllLines(Path.Combine(folder, "b repeated.mcc"), lines);
            return folder;
        }

        [TestMethod]
        public void OneBadScanDoesNotStopADosesAgainstScansRun()
        {
            if (!TestData.Found) Assert.Inconclusive("resources/ not found");
            string folder = FolderWithOneBadFile();
            try
            {
                var options = new ProfileComparisonOptions(1, 1, ProfileTest.Gamma, ProfileReference.Measured, 10, 10, false);
                var result = ProfileBatch.Run(folder, TestData.ResourcesDirectory!, new ProfileBatchOptions(options));
                Assert.AreEqual(22, result.Scans, "both files' 11 scans read");
                Assert.AreEqual(11, result.Unmatched.Count(u => u.Scan.File.EndsWith("a good.mcc", StringComparison.Ordinal)),
                    "the good file's scans all reach pairing (none pairs with the 10 MV doses)");
                Assert.AreEqual(22, result.Unmatched.Count + result.UnreadableScans.Count, "every scan accounted for, the bad one included");
            }
            finally { Directory.Delete(folder, recursive: true); }
        }

        /// <summary>FX44: an empty file and one that isn't a scan stopped the run, in an error the window didn't catch.</summary>
        [TestMethod]
        public void AFileThatIsntAScanIsListedAndTheRestRead()
        {
            string folder = FolderWithOneBadFile();
            try
            {
                File.WriteAllText(Path.Combine(folder, "c empty.mcc"), "");
                File.WriteAllText(Path.Combine(folder, "d text.mcc"), "not a scan\nnor is this\n");
                var (scans, files, unreadable) = ProfileBatch.ReadScans(folder);
                Assert.AreEqual(2, files);
                Assert.AreEqual(22, scans.Count);
                CollectionAssert.AreEquivalent(new[] { "c empty.mcc", "d text.mcc" }, unreadable.Select(u => Path.GetFileName(u.Path)).ToArray());
            }
            finally { Directory.Delete(folder, recursive: true); }
        }

        [TestMethod]
        public void OneBadScanDoesNotStopAScansAgainstScansRun()
        {
            string bad = FolderWithOneBadFile();
            string good = Path.Combine(Path.GetTempPath(), "dsc-fx22-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(good);
            File.Copy(TestData.PTWScan, Path.Combine(good, "good.mcc"));
            try
            {
                var options = new ProfileComparisonOptions(1, 1, ProfileTest.Gamma, ProfileReference.Measured, 10, 10, false);
                var result = ScanSetBatch.Run(bad, good, new ScanSetOptions(options));
                Assert.AreEqual(22, result.ScansA);
                Assert.IsTrue(result.Rows.Count > 0, "the pairs were compared");
                Assert.IsTrue(result.Rows.Any(r => r.A.File.EndsWith("b repeated.mcc", StringComparison.Ordinal) && r.A.ScanNumber == 2),
                    "the bad scan has its row, with whatever its comparison could or couldn't do");
            }
            finally
            {
                Directory.Delete(bad, recursive: true);
                Directory.Delete(good, recursive: true);
            }
        }
    }
}
