using DSC.Library.Profiles;
using DSC.Shared.Graphs;
using DSC.Shared.ViewModels;

namespace DSC.Shared.Tests;

/// <summary>FX13 (RL23 at c38ad22): Remove fix removes what the form is for, the scan's own fix or the file's.</summary>
[TestClass]
public class HeaderFixRemoveTests
{
    [TestMethod]
    public void RemoveTakesOnlyTheScansOwnFixOrOnlyTheFiles()
    {
        string dir = Path.Combine(Path.GetTempPath(), "dsc-remove-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            string path = ScanHeaderFixes.DefaultPath(dir);
            var fixes = new ScanHeaderFixes();
            fixes.Set(new ScanHeaderFix("scan.mcc", null, Energy: 10, FieldInplaneMm: 100, FieldCrossplaneMm: 100));
            fixes.Set(new ScanHeaderFix("scan.mcc", 2, MirrorInplane: true));
            fixes.Save(path);
            HeaderFixViewModel Form(bool wholeFile) => new()
            {
                File = "scan.mcc", ScanNumber = 2, ScansInFile = 11, FileSays = "", CheckSays = "", HasFix = true, FixesPath = path,
                WholeFile = wholeFile,
            };

            var (said, changed) = ScanRows.Answer(fixes, Form(false), HeaderFixOutcome.Remove);
            Assert.IsTrue(changed);
            Assert.AreEqual("Header fix removed for scan.mcc scan 2.", said);
            var left = ScanHeaderFixes.Load(path);
            Assert.AreEqual(10, left.For("scan.mcc", 2)!.Energy, "the file's fix stays");
            Assert.IsNull(left.Fixes.SingleOrDefault(f => f.Scan == 2));
            var profile = new Profile(new BeamKey(Modality.Photon, 6, false, null, null, null), new ScanKey(CurveType.Pdd, null),
                new[] { new ProfilePoint(DSC.Library.Units.Distance.FromMillimetres(0), 1, null) });
            var touched = ScanRows.FixedScans(dir, Form(false), HeaderFixOutcome.Remove);
            Assert.IsTrue(touched(new ScanRef(Path.Combine(dir, "scan.mcc"), "", 2, profile)));
            Assert.IsFalse(touched(new ScanRef(Path.Combine(dir, "scan.mcc"), "", 3, profile)), "only the scan is recalculated");

            (said, changed) = ScanRows.Answer(fixes, Form(false), HeaderFixOutcome.Remove);
            Assert.IsFalse(changed);
            StringAssert.Contains(said, "had no fix of its own; its file's stays");

            (said, changed) = ScanRows.Answer(fixes, Form(true), HeaderFixOutcome.Remove);
            Assert.IsTrue(changed);
            Assert.AreEqual("Header fix removed for every scan in scan.mcc.", said);
            Assert.AreEqual(0, ScanHeaderFixes.Load(path).Fixes.Count);
        }
        finally { Directory.Delete(dir, true); }
    }
}
