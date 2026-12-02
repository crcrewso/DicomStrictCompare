using DSC.Library.Profiles;
using DSC.Plots;
using DSC.Shared.Graphs;

namespace DSC.Shared.Tests;

[TestClass]
public class ScanSetExportTests
{
    /// <summary>The Scans vs scans results CSV ends with the build that wrote it (release to-do PK7).</summary>
    [TestMethod]
    public void EveryRowNamesTheBuildThatWroteIt()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !Directory.Exists(Path.Combine(dir.FullName, "resources", "ptw scans"))) dir = dir.Parent;
        if (dir is null) Assert.Inconclusive("resources/ptw scans not found above " + AppContext.BaseDirectory);
        string scans = Path.Combine(dir!.FullName, "resources", "ptw scans");
        var options = new ProfileComparisonOptions(1, 1);
        var result = ScanSetBatch.Run(scans, scans, new ScanSetOptions(options));
        var rows = ScanSetRows.Build(result, scans, scans);
        Assert.IsTrue(rows.Count > 0, "the scan pairs with itself");

        string outDir = Path.Combine(Path.GetTempPath(), "dsc-scanset-" + Guid.NewGuid().ToString("N"));
        try
        {
            ScanSetRows.Export(outDir, rows, result, scans, scans, "A", "B", options, PlotSelection.None, "png");
            var lines = File.ReadAllLines(Path.Combine(outDir, "scans-results.csv"));
            StringAssert.EndsWith(lines[0], ",DSC version");
            Assert.IsTrue(lines.Skip(1).All(l => l.EndsWith("," + DSC.Library.BuildInfo.Full)), lines[1]);
        }
        finally { if (Directory.Exists(outDir)) Directory.Delete(outDir, true); }
    }
}
