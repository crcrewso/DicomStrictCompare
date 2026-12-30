using System.Text.RegularExpressions;
using DSC.Library.Checks;
using DSC.Library.Profiles;
using DSC.Plots;
using DSC.Shared.Graphs;
using DSC.Shared.ViewModels;

namespace DSC.Shared.Tests;

/// <summary>Outdated scans flagged or left out, and the flags' colours (crcrewso, 2026-12-30).</summary>
[TestClass]
[DoNotParallelize]   // ProfileMetricChoice.Current is one setting for the whole process
public class RowFlagTests
{
    private static string Scan()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !Directory.Exists(Path.Combine(dir.FullName, "resources", "ptw scans"))) dir = dir.Parent;
        if (dir is null) Assert.Inconclusive("resources/ptw scans not found above " + AppContext.BaseDirectory);
        return File.ReadAllText(Directory.GetFiles(Path.Combine(dir!.FullName, "resources", "ptw scans"), "*.mcc").Single());
    }

    [TestMethod]
    public void OutdatedScansAreFlaggedAndNewestOnlyLeavesThemOut() => OneQueue.Run(async () =>
    {
        string scan = Scan(), root = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "dsc-flags-" + Guid.NewGuid().ToString("N"))).FullName;
        string a = Directory.CreateDirectory(Path.Combine(root, "A")).FullName, b = Directory.CreateDirectory(Path.Combine(root, "B")).FullName;
        try
        {
            File.WriteAllText(Path.Combine(a, "scan.mcc"), scan);
            File.WriteAllText(Path.Combine(b, "old.mcc"), Regex.Replace(scan, @"MEAS_DATE=\S+", "MEAS_DATE=01-May-2024"));
            File.WriteAllText(Path.Combine(b, "new.mcc"), Regex.Replace(scan, @"MEAS_DATE=\S+", "MEAS_DATE=03-May-2026"));
            var vm = new ScanSetViewModel((_, _) => Task.FromResult<string?>(root)) { FolderA = a, FolderB = b, ExportPlots = PlotSelection.None };
            await vm.RunCommand.ExecuteAsync(null);
            int all = vm.Rows.Count, half = all / 2;
            var old = vm.Rows.Where(r => r.Repeat.Length > 0).ToArray();
            Assert.AreEqual(half, old.Length, vm.Status);
            Assert.IsTrue(old.All(r => r.Repeat == "outdated evaluated" && r.ScanB.StartsWith("old.mcc", StringComparison.Ordinal) && r.Flags.Contains(RowFlag.Outdated)));
            StringAssert.StartsWith(old[0].RepeatHover, "Evaluated: measured again 2026-05-03");
            Assert.AreEqual(half, vm.FlagKey.Single(k => k.Flag == RowFlag.Outdated).Rows);
            StringAssert.Contains(vm.Status, $"{half} pair(s) with an outdated scan; ");

            vm.NewestOnly = true;
            Assert.AreEqual(half, vm.Rows.Count, vm.Status);
            Assert.IsTrue(vm.Rows.All(r => r.Repeat == "" && r.Ambiguous == ""), "the one left is no longer one of two");
            StringAssert.Contains(vm.Status, $"{half} pair(s) with an outdated scan left out, see Unpaired; ");
            Assert.AreEqual(half, vm.Unpaired.Count(u => u.Contains("left out: Evaluated outdated, measured again 2026-05-03")), vm.Unpaired[0]);
            await vm.ExportCommand.ExecuteAsync(null);
            Assert.AreEqual(half + 1, File.ReadAllLines(Directory.GetFiles(root, "*-results.csv", SearchOption.AllDirectories).Single()).Length);
            vm.Show = ScanRows.OutdatedPairs;
            Assert.AreEqual(half, vm.Rows.Count, "Show, Outdated lists what was left out");
            vm.NewestOnly = false;
            Assert.AreEqual(half, vm.Rows.Count);
            vm.Show = ScanRows.AllPairs;
            Assert.AreEqual(all, vm.Rows.Count);
        }
        finally { Directory.Delete(root, true); }
    });

    [TestMethod]
    public void EachKindOfFlaggedCheckHasItsOwnColour()
    {
        HeaderCheckResult Checks(params string[] flagged) => new(flagged.Select(c => new HeaderFinding(c, CheckLevel.Flag, c)).ToList(), null!);
        CollectionAssert.AreEqual(new[] { RowFlag.Grid, RowFlag.Beam, RowFlag.DoseType }, RowFlag.Of(Checks("dose units", "MU", "SSD", "grid")).ToArray());
        Assert.AreEqual(0, RowFlag.Of(null).Count);
        Assert.AreEqual(3, new[] { RowFlag.Grid, RowFlag.Beam, RowFlag.DoseType }.Select(f => f.Color).Distinct().Count());
        Assert.AreNotEqual(RowFlag.Header.Color, RowFlag.Outdated.Color);
    }

    [TestMethod]
    public void TheMetricsBoxNamesTheDetectorWhenAsked() => OneQueue.Run(async () =>
    {
        string root = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "dsc-flags-" + Guid.NewGuid().ToString("N"))).FullName;
        var before = ProfileMetricChoice.Current;
        try
        {
            File.WriteAllText(Path.Combine(root, "scan.mcc"), Scan());
            var vm = new ScanSetViewModel((_, _) => Task.FromResult<string?>(root)) { FolderA = root, FolderB = root };
            await vm.RunCommand.ExecuteAsync(null);
            foreach (var row in vm.Rows)
            {
                ProfileMetricChoice.Current = new ProfileMetricChoice(ProfileMetricChoice.DefaultSet, IecBanding.FullField);
                Assert.IsFalse(ProfilePlot.Summary(row.Pair.Result!).Any(l => l.StartsWith("detector", StringComparison.Ordinal)));
                ProfileMetricChoice.Current = new ProfileMetricChoice(ProfileMetricChoice.DefaultSet, IecBanding.FullField, detector: true);
                Assert.AreEqual(1, ProfilePlot.Summary(row.Pair.Result!).Count(l => l == "detector " + row.Chamber), row.Curve);
                string small = Path.Combine(root, "small.png");
                ProfilePlot.Save(row.Pair.Result!, ScanSetRows.Labels(row, "A", "B"), small, 700, 480);   // the box shrinks to fit
                Assert.IsTrue(new FileInfo(small).Length > 0);
            }
        }
        finally { ProfileMetricChoice.Current = before; Directory.Delete(root, true); }
    });

    /// <summary>"result files should come before plots in case plots fail to save, or crash mid way" (crcrewso, 2026-12-30).</summary>
    [TestMethod]
    public void TheResultsAreSavedBeforeThePlotsAndAFailedPlotCostsOnlyItself() => OneQueue.Run(async () =>
    {
        string root = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "dsc-flags-" + Guid.NewGuid().ToString("N"))).FullName;
        try
        {
            File.WriteAllText(Path.Combine(root, "scan.mcc"), Scan());
            var vm = new ScanSetViewModel((_, _) => Task.FromResult<string?>(root)) { FolderA = root, FolderB = root };
            await vm.RunCommand.ExecuteAsync(null);
            var all = vm.Rows.ToArray();
            string[] first = Array.Empty<string>();
            var result = ScanSetBatch.Run(root, root, new ScanSetOptions(vm.Options));
            // A figure format that doesn't exist fails every plot.
            string said = ScanSetRows.Export(root, "bad", all, result, root, root, "A", "B", vm.Options, PlotSelection.All, "nonesuch");
            StringAssert.Contains(said, "plot couldn't be written");
            Assert.AreEqual(all.Length + 1, File.ReadAllLines(Path.Combine(root, "bad", "bad-results.csv")).Length);

            int plots = Math.Min(30, all.Length);
            said = ScanSetRows.Export(root, "good", all, result, root, root, "A", "B", vm.Options, PlotSelection.All, "png",
                _ => first = File.ReadAllLines(Path.Combine(root, "good", "good-results.csv")));
            var last = File.ReadAllLines(Path.Combine(root, "good", "good-results.csv"));
            Assert.AreEqual(all.Length + 1, last.Length);
            Assert.IsTrue(last.Skip(1).All(l => l.Contains(".png", StringComparison.Ordinal)), said);
            if (all.Length >= 25) Assert.IsTrue(first.Length == last.Length && !first.Any(l => l.Contains(".png", StringComparison.Ordinal)), "there, unnamed, while the plots are drawn");
        }
        finally { Directory.Delete(root, true); }
    });

    /// <summary>Cancel used to do nothing while plots were being saved on the scans tabs (FX60).</summary>
    [TestMethod]
    public void CancelStopsAnExportOfPlots() => OneQueue.Run(async () =>
    {
        string root = Directory.CreateTempSubdirectory("dsc-cancel-").FullName, to = Directory.CreateTempSubdirectory("dsc-cancel-to-").FullName;
        try
        {
            File.WriteAllText(Path.Combine(root, "scan.mcc"), Scan());
            var vm = new ScanSetViewModel((_, _) => Task.FromResult<string?>(to)) { FolderA = root, FolderB = root, ExportPlots = PlotSelection.All };
            await vm.RunCommand.ExecuteAsync(null);
            Assert.IsTrue(vm.Rows.Count > 0, vm.Status);
            vm.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(vm.IsRunning) && vm.IsRunning) vm.CancelCommand.Execute(null); };
            await vm.ExportCommand.ExecuteAsync(null);
            Assert.AreEqual(ExportFolder.Cancelled, vm.Status);
            Assert.AreEqual(1, Directory.GetFiles(to, "*-results.csv", SearchOption.AllDirectories).Length);
            await vm.SaveListedPlotsCommand.ExecuteAsync(null);
            StringAssert.StartsWith(vm.Status, "Cancelled: ");
            Assert.AreEqual(0, Directory.GetFiles(to, "*.png", SearchOption.AllDirectories).Length);
            Assert.IsFalse(vm.IsRunning);
        }
        finally { Directory.Delete(root, true); Directory.Delete(to, true); }
    });

    [TestMethod]
    public void PlotsThatStopLeaveTheResultsAndSaySo()
    {
        int named = 0;
        StringAssert.Contains(PlotsLast.Run(() => throw new AggregateException(new OutOfMemoryException("full")), () => named++)!, "the results are saved, but the plots stopped: full");
        Assert.ThrowsExactly<OperationCanceledException>(() => PlotsLast.Run(() => throw new OperationCanceledException(), () => named++));
        Assert.AreEqual(2, named, "what was drawn is named either way");
        StringAssert.Contains(PlotsLast.Run(() => { }, () => throw new IOException("open in Excel"))!, "without the plots' names");
        Assert.IsNull(PlotsLast.Run(() => { }, () => { }));
    }
}
