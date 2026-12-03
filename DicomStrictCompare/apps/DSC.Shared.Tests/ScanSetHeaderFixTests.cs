using DSC.Library.Profiles;
using DSC.Shared.ViewModels;

namespace DSC.Shared.Tests;

[TestClass]
public class ScanSetHeaderFixTests
{
    /// <summary>
    /// Scans vs scans fixes either set's scan, saved in that set's own folder (crcrewso, 2026-12-01: "the profile v
    /// profile comparison should also have header fix tooling"); the next run reads it.
    /// </summary>
    [TestMethod]
    public async Task AFixToSetAsScanIsSavedInSetAsFolderAndTheNextRunUsesIt()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !Directory.Exists(Path.Combine(dir.FullName, "resources", "ptw scans"))) dir = dir.Parent;
        if (dir is null) Assert.Inconclusive("resources/ptw scans not found above " + AppContext.BaseDirectory);
        string scan = Directory.GetFiles(Path.Combine(dir!.FullName, "resources", "ptw scans"), "*.mcc").Single();
        string root = Path.Combine(Path.GetTempPath(), "dsc-scanset-fix-" + Guid.NewGuid().ToString("N"));
        string a = Path.Combine(root, "A"), b = Path.Combine(root, "B");
        Directory.CreateDirectory(a);
        Directory.CreateDirectory(b);
        File.Copy(scan, Path.Combine(a, "scan.mcc"));
        File.Copy(scan, Path.Combine(b, "scan.mcc"));
        try
        {
            var vm = new ScanSetViewModel((_, _) => Task.FromResult<string?>(null)) { FolderA = a, FolderB = b };
            await vm.RunCommand.ExecuteAsync(null);
            int before = vm.Rows.Count;
            var profile = vm.Rows.First(r => r.Pair.A.Profile.Scan.CurveType is CurveType.Crossplane or CurveType.Inplane);

            HeaderFixViewModel? shown = null;
            vm.EditHeaderFix = form =>
            {
                shown = form;
                form.WholeFile = false;
                form.Curve = "Diagonal";
                return Task.FromResult(HeaderFixOutcome.Save);
            };
            Assert.IsTrue(vm.FixHeaderACommand.CanExecute(profile));
            await vm.FixHeaderACommand.ExecuteAsync(profile);
            Assert.AreEqual("scan.mcc", shown!.File);
            Assert.IsTrue(shown.CanSetCurve);
            var saved = ScanHeaderFixes.Load(ScanHeaderFixes.DefaultPath(a)).For("scan.mcc", profile.Pair.A.ScanNumber);
            var diagonal = profile.Pair.A.Profile.Scan.CurveType == CurveType.Inplane ? CurveType.NegativeDiagonal : CurveType.PositiveDiagonal;
            Assert.AreEqual(diagonal, saved!.Curve, "saved in set A's folder, the diagonal its label names");
            Assert.IsFalse(File.Exists(ScanHeaderFixes.DefaultPath(b)), "set B's folder is untouched");

            await vm.RunCommand.ExecuteAsync(null);
            Assert.IsTrue(vm.Rows.Count < before, $"the diagonal scan no longer pairs with B's {profile.Pair.A.Profile.Scan.CurveType}: {vm.Rows.Count} of {before}");
        }
        finally { Directory.Delete(root, true); }
    }
}
