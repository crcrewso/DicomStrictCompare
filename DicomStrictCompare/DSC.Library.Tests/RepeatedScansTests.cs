using System;
using System.IO;
using System.Linq;
using DSC.Library.Profiles;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace DSC.Library.Tests
{
    /// <summary>Scans measured again (crcrewso, 2026-12-30), and merged files that use one scan number for several scans.</summary>
    [TestClass]
    public class RepeatedScansTests
    {
        private static string Template()
        {
            var dir = new DirectoryInfo(AppContext.BaseDirectory);
            while (dir is not null && !Directory.Exists(Path.Combine(dir.FullName, "resources", "ptw scans"))) dir = dir.Parent;
            if (dir is null) Assert.Inconclusive("resources/ptw scans not found above " + AppContext.BaseDirectory);
            return File.ReadAllText(Directory.GetFiles(Path.Combine(dir!.FullName, "resources", "ptw scans"), "*.mcc").Single());
        }

        private static string Root() => Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "dsc-repeats-" + Guid.NewGuid().ToString("N"))).FullName;

        /// <summary>The template with every scan's measurement date set, and its scans numbered from <paramref name="number"/> alone when given.</summary>
        private static string Dated(string text, string date) =>
            System.Text.RegularExpressions.Regex.Replace(text, @"MEAS_DATE=\S+", "MEAS_DATE=" + date);

        [TestMethod]
        public void TheNewestIsKeptWhateverTheFilesAreCalled()
        {
            string root = Root(), scan = Template();
            try
            {
                File.WriteAllText(Path.Combine(root, "a newest.mcc"), Dated(scan, "03-May-2026"));
                File.WriteAllText(Path.Combine(root, "b oldest.mcc"), Dated(scan, "01-May-2024"));
                File.WriteAllText(Path.Combine(root, "c middle.mcc"), Dated(scan, "02-May-2025"));
                var scans = ProfileBatch.ReadScans(root).Scans;
                var found = RepeatedScans.Find(scans);
                Assert.IsTrue(scans.Where(s => s.File.Contains("newest")).All(s => !found.ContainsKey(RepeatedScans.KeyOf(s))));
                foreach (var old in scans.Where(s => !s.File.Contains("newest")))
                {
                    var repeat = found[RepeatedScans.KeyOf(old)];
                    Assert.IsFalse(repeat.IsCopy);
                    StringAssert.Contains(repeat.Newer.File, "a newest.mcc");
                    Assert.AreEqual(old.Number, repeat.Newer.Number);
                    StringAssert.StartsWith(repeat.Say(old, root), "measured again 2026-05-03");
                }
            }
            finally { Directory.Delete(root, true); }
        }

        [TestMethod]
        public void ACopyIsOneAndAnotherDetectorLinacOrVersionIsnt()
        {
            string root = Root(), scan = Template();
            try
            {
                File.WriteAllText(Path.Combine(root, "a.mcc"), scan);
                File.WriteAllText(Path.Combine(root, "b copy.mcc"), scan);
                var both = RepeatedScans.Find(ProfileBatch.ReadScans(root).Scans);
                Assert.IsTrue(both.Count > 0 && both.All(r => r.Value.IsCopy && r.Key.File.EndsWith("b copy.mcc") && r.Value.Newer.File.EndsWith("a.mcc")));

                string Changed(string header) => System.Text.RegularExpressions.Regex.Replace(Dated(scan, "03-May-2030"), header + "=[^\r\n]*", header + "=other");
                foreach (string header in new[] { "LINAC", "DETECTOR_SN" })
                {
                    StringAssert.Contains(scan, header + "=");
                    File.WriteAllText(Path.Combine(root, "b copy.mcc"), Changed(header));
                    Assert.AreEqual(0, RepeatedScans.Find(ProfileBatch.ReadScans(root).Scans).Count, header);
                }
            }
            finally { Directory.Delete(root, true); }
        }

        /// <summary>A newest scan someone took out of the rows doesn't take its older repeat with it.</summary>
        [TestMethod]
        public void NewestOnlyKeepsAnOlderScanWhoseNewestHasNoPairLeft()
        {
            string root = Root(), scan = Template();
            string a = Directory.CreateDirectory(Path.Combine(root, "A")).FullName, b = Directory.CreateDirectory(Path.Combine(root, "B")).FullName;
            try
            {
                File.WriteAllText(Path.Combine(a, "new.mcc"), Dated(scan, "03-May-2026"));
                File.WriteAllText(Path.Combine(a, "old.mcc"), Dated(scan, "01-May-2024"));
                File.WriteAllText(Path.Combine(b, "scan.mcc"), scan);
                var result = ScanSetBatch.Run(a, b, new ScanSetOptions(new ProfileComparisonOptions(1, 1)));
                var newest = RepeatedScans.NewestOnly(result);
                Assert.AreEqual(result.Rows.Count, 2 * newest.Rows.Count);
                Assert.AreEqual(newest.Rows.Count, newest.Outdated.Count);
                Assert.IsTrue(newest.Rows.All(r => r.A.File.EndsWith("new.mcc")));

                var without = result with { Rows = result.Rows.Where(r => r.A.File.EndsWith("old.mcc")).ToArray() };
                Assert.AreEqual(without.Rows.Count, RepeatedScans.NewestOnly(without).Rows.Count);
            }
            finally { Directory.Delete(root, true); }
        }

        [TestMethod]
        public void ARepeatedScanNumberGetsLetters()
        {
            CollectionAssert.AreEqual(new[] { "a", "", "b", "c" }, ProfileBatch.Suffixes(new[] { 1, 2, 1, 1 }));
            var many = ProfileBatch.Suffixes(Enumerable.Repeat(1, 53).ToArray());
            CollectionAssert.AreEqual(new[] { "z", "aa", "ba" }, new[] { many[25], many[26], many[52] });
        }

        /// <summary>A fix saved as "scan 1" before the letters used to change every scan 1 of a merged file.</summary>
        [TestMethod]
        public void AFixNamesOneScanOfAMergedFile()
        {
            string root = Root();
            try
            {
                string merged = System.Text.RegularExpressions.Regex.Replace(Template(), @"(BEGIN_SCAN|END_SCAN)(\s+)2\b", "${1}${2}1");
                File.WriteAllText(Path.Combine(root, "merged.mcc"), merged);
                var old = ScanHeaderFixes.Empty;
                old.Set(new ScanHeaderFix("merged.mcc", 1, Energy: 9));
                var scans = ProfileBatch.ReadScans(root, fixes: old).Scans;
                CollectionAssert.AreEqual(new[] { "1a", "1b", "3" }, scans.Take(3).Select(s => s.Number).ToArray());
                Assert.IsTrue(scans.All(s => s.HeaderFix is null), "the old fix names no one scan, so it changes none");
                StringAssert.Contains(old.Unused(root, scans).Single().Reason, "2 scans of that number, now 1a to 1b");

                old.Set(new ScanHeaderFix("merged.mcc", 1, Energy: 9, Suffix: "b"));
                string path = ScanHeaderFixes.DefaultPath(root);
                old.Save(path);
                var fixes = ScanHeaderFixes.Load(path);
                Assert.AreEqual("1b", fixes.Fixes.Single().Number, "the new fix takes the old one's place");
                scans = ProfileBatch.ReadScans(root, fixes: fixes).Scans;
                Assert.AreEqual("1b", scans.Single(s => s.HeaderFix is not null).Number);
                Assert.AreEqual(0, fixes.Unused(root, scans).Count);
            }
            finally { Directory.Delete(root, true); }
        }
    }
}
