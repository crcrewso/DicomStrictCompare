using DSC.Library;
using DSC.Library.Profiles;
using DSC.Shared.Graphs;

namespace DSC.Shared.Tests;

/// <summary>
/// A scan fixed to a diagonal leaves the pairs: the status says where it went (crcrewso, 2026-12-02: "fixing a scan to
/// diagonal removes the curve from the list").
/// </summary>
[TestClass]
public class UnpairedAfterFixTests
{
    [TestMethod]
    public void AScanFixedToADiagonalIsSaidToBeUnderUnpaired()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !Directory.Exists(Path.Combine(dir.FullName, "resources", "ptw scans"))) dir = dir.Parent;
        if (dir is null) Assert.Inconclusive("resources/ptw scans not found");
        string resources = Path.Combine(dir!.FullName, "resources"), scans = Path.Combine(resources, "ptw scans");
        string file = Directory.EnumerateFiles(scans, "*.mcc").First();
        var fixes = new ScanHeaderFixes();
        fixes.Set(new ScanHeaderFix(ScanHeaderFixes.KeyOf(scans, file), 2, Curve: CurveType.PositiveDiagonal));
        bool Affected(ScanRef s) => s.ScanNumber == 2;
        var result = ProfileBatch.Run(scans, resources, new ProfileBatchOptions(new ProfileComparisonOptions(1, 1), HeaderFixes: fixes, OnlyScans: Affected));

        string note = ScanRows.UnpairedAfterFix(result, Affected);
        Assert.AreEqual(" 1 scan is now under Unpaired: diagonal scans aren't compared with doses yet.", note);
        Assert.AreEqual("", ScanRows.UnpairedAfterFix(result, s => false));
    }
}
