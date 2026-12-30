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
        Assert.IsTrue(rows.All(r => r.Regions == "pass"), "D54: against itself every judged region passes, and the table says so");
        CollectionAssert.Contains(ColumnLayout.ScanSetPairs.Default.ToList(), "Regions");
        CollectionAssert.Contains(ColumnLayout.ScanPairs.Default.ToList(), "Regions");

        string outDir = Path.Combine(Path.GetTempPath(), "dsc-scanset-" + Guid.NewGuid().ToString("N"));
        try
        {
            ScanSetRows.Export(outDir, "A-vs-B", rows, result, scans, scans, "A", "B", options, PlotSelection.All, "png");
            string made = Directory.GetFileSystemEntries(outDir).Single();   // UX35: a folder of its own, nothing loose
            Assert.AreEqual("A-vs-B", Path.GetFileName(made));
            var lines = File.ReadAllLines(Path.Combine(made, "A-vs-B-results.csv"));
            var images = Directory.GetFiles(Path.Combine(made, "plots"), "*.png", SearchOption.AllDirectories);
            Assert.AreEqual(rows.Count(r => r.Pair.Result is not null), images.Length);
            foreach (string image in images)
            {
                string relative = Path.GetRelativePath(made, image);
                Assert.AreEqual(rows[0].Energy, relative.Split(Path.DirectorySeparatorChar)[1], "filed by energy");
                Assert.IsTrue(lines.Any(l => l.Contains(relative)), relative);
            }
            StringAssert.EndsWith(lines[0], ",DSC version");
            // Cancelled (FX60): the results are there, and no plot is drawn after it.
            Assert.ThrowsExactly<OperationCanceledException>(() => ScanSetRows.Export(outDir, "stopped", rows, result, scans, scans, "A", "B", options,
                PlotSelection.All, "png", cancellation: new CancellationToken(true)));
            Assert.AreEqual(lines.Length, File.ReadAllLines(Path.Combine(outDir, "stopped", "stopped-results.csv")).Length);
            Assert.IsFalse(Directory.Exists(Path.Combine(outDir, "stopped", "plots")));
            // D54: the pair by region. A scan against itself differs nowhere, so whatever is judged passes.
            foreach (string column in DSC.Library.Regions.RegionColumns.Words) StringAssert.Contains(lines[0], "," + column + ",");
            Assert.IsTrue(lines.Skip(1).Any(l => l.Contains(",MPPG 5.b,pass,")), lines[1]);
            Assert.IsFalse(lines.Skip(1).Any(l => l.Contains(",MPPG 5.b,fail,")), "nothing fails against itself");
            CsvEncodingTests.AssertMarked(made, 2);
            Assert.IsTrue(lines.Skip(1).All(l => l.EndsWith("," + DSC.Library.BuildInfo.Full)), lines[1]);
        }
        finally { if (Directory.Exists(outDir)) Directory.Delete(outDir, true); }
    }

    /// <summary>crcrewso, 2026-12-29: "A and B should be replaced with reference vs evaluated".</summary>
    [TestMethod]
    public void TheSetsAreReferenceAndEvaluatedUnlessNamed()
    {
        var options = new ProfileComparisonOptions(1, 1);
        string plain = ProfilePlot.Criterion(options, ScanSetRows.Sides(ScanSetRows.DefaultAliasA, ScanSetRows.DefaultAliasB));
        Assert.IsFalse(plain.Contains("reference"), "the reference set needn't be named by its own word: " + plain);
        Assert.AreEqual(plain, ProfilePlot.Criterion(options, new ProfilePlotLabels("", "", "", "Reference", "Evaluated")), "nor on the figure");
        StringAssert.Contains(ProfilePlot.Criterion(options, ScanSetRows.Sides("Commissioning", "Annual")), ", Commissioning reference");
        var vm = new DSC.Shared.ViewModels.ScanSetViewModel((_, _) => Task.FromResult<string?>(null));
        Assert.AreEqual(("Reference", "Evaluated"), (vm.AliasA, vm.AliasB));
        Assert.AreEqual(ProfileReference.Measured, vm.Options.Reference, "the reference folder is the reference");
    }

    /// <summary>FX10 (RL21): a depth dose's row details give its scan direction even when both agree.</summary>
    [TestMethod]
    public void ADepthDosesDetailsSayHowItWasScanned()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !Directory.Exists(Path.Combine(dir.FullName, "resources", "ptw scans"))) dir = dir.Parent;
        if (dir is null) Assert.Inconclusive("resources/ptw scans not found above " + AppContext.BaseDirectory);
        string scans = Path.Combine(dir!.FullName, "resources", "ptw scans");
        var result = ScanSetBatch.Run(scans, scans, new ScanSetOptions(new ProfileComparisonOptions(1, 1)));
        var rows = ScanSetRows.Build(result, scans, scans);
        var pdd = rows.First(r => r.Pair.A.Profile.Scan.CurveType == CurveType.Pdd);
        StringAssert.Contains(ScanSetRows.Details(pdd, "A", "B"), "both scanned depth up");
        var profile = rows.First(r => r.Pair.A.Profile.Scan.CurveType != CurveType.Pdd);
        Assert.IsFalse(ScanSetRows.Details(profile, "A", "B").Contains("scanned"), "a profile has no scan direction");
    }

    /// <summary>The Chamber column and filter (crcrewso, 2026-12-03): the header's detector name, and a pair stays while both are ticked.</summary>
    [TestMethod]
    public void TheChamberIsTheHeadersDetectorAndFiltersPairs()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !Directory.Exists(Path.Combine(dir.FullName, "resources", "ptw scans"))) dir = dir.Parent;
        if (dir is null) Assert.Inconclusive("resources/ptw scans not found above " + AppContext.BaseDirectory);
        string scans = Path.Combine(dir!.FullName, "resources", "ptw scans");
        var result = ScanSetBatch.Run(scans, scans, new ScanSetOptions(new ProfileComparisonOptions(1, 1)));
        var rows = ScanSetRows.Build(result, scans, scans);
        Assert.IsTrue(rows.All(r => r.Chamber == "PTW 31010 Semiflex"), rows[0].Chamber);
        CollectionAssert.AreEqual(new[] { "PTW 31010 Semiflex" }, ScanSetRows.Chambers(rows).ToArray());
        Assert.AreEqual(rows.Count, ScanSetRows.Filter(rows, null, null, null, null, null, new HashSet<string> { "PTW 31010 Semiflex" }).Count);
        Assert.AreEqual(0, ScanSetRows.Filter(rows, null, null, null, null, null, new HashSet<string> { "PTW 60012 Diode E" }).Count);
        Assert.AreEqual(rows.Count, ScanSetRows.Filter(rows, null, null, null, null, "semiflex").Count, "Find reads the chamber too");
        CollectionAssert.AreEqual(new[] { "a chamber", "B diode", ScanRows.NoChamber },
            ScanRows.Chambers(new[] { ScanRows.NoChamber, "a chamber", "B diode", "a chamber" }).ToArray(), "unknown last");
    }
}
