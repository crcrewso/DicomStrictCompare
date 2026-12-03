using DSC.Library;
using DSC.Library.Profiles;
using DSC.Shared.Graphs;

namespace DSC.Shared.Tests;

/// <summary>
/// A fixed scan that no longer pairs is said to be under Unpaired (crcrewso, 2026-12-02: "fixing a scan to diagonal
/// removes the curve from the list"). Diagonals pair since MP6, so an energy with no dose stands in.
/// </summary>
[TestClass]
public class UnpairedAfterFixTests
{
    [TestMethod]
    public void AFixedScanThatPairsWithNothingIsSaidToBeUnderUnpaired()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !Directory.Exists(Path.Combine(dir.FullName, "resources", "ptw scans"))) dir = dir.Parent;
        if (dir is null) Assert.Inconclusive("resources/ptw scans not found");
        string resources = Path.Combine(dir!.FullName, "resources"), scans = Path.Combine(resources, "ptw scans");
        string file = Directory.EnumerateFiles(scans, "*.mcc").First();
        var fixes = new ScanHeaderFixes();
        fixes.Set(new ScanHeaderFix(ScanHeaderFixes.KeyOf(scans, file), 2, Energy: 99));
        bool Affected(ScanRef s) => s.ScanNumber == 2;
        var result = ProfileBatch.Run(scans, resources, new ProfileBatchOptions(new ProfileComparisonOptions(1, 1), HeaderFixes: fixes, OnlyScans: Affected));

        string note = ScanRows.UnpairedAfterFix(result, Affected);
        StringAssert.StartsWith(note, " 1 scan is now under Unpaired: ");
        Assert.AreEqual("", ScanRows.UnpairedAfterFix(result, s => false));
    }
}
