using DSC.Library.Profiles;
using DSC.Plots;
using DSC.Shared.Graphs;
using DSC.Shared.ViewModels;

namespace DSC.Shared.Tests;

/// <summary>
/// Ignore on a pair's right-click menu (UX26, crcrewso 2026-12-21: "ignore should remove that comparison from the table, and
/// remove it from the output").
/// </summary>
[TestClass]
public class IgnoredPairTests
{
    private static string Resources()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !Directory.Exists(Path.Combine(dir.FullName, "resources", "ptw scans"))) dir = dir.Parent;
        if (dir is null) Assert.Inconclusive("resources/ptw scans not found above " + AppContext.BaseDirectory);
        return Path.Combine(dir!.FullName, "resources");
    }

    private static string Root() => Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "dsc-ignore-" + Guid.NewGuid().ToString("N"))).FullName;

    [TestMethod]
    public void AnIgnoredPairLeavesTheTableAndTheExportsAndComesBack() => OneQueue.Run(async () =>
    {
        string folder = Resources(), root = Root(), scans = Directory.CreateDirectory(Path.Combine(root, "scans")).FullName;
        try
        {
            // The committed 6 MV 30 x 30 scan, relabelled so it pairs with the reference doses.
            string template = Directory.GetFiles(Path.Combine(folder, "ptw scans"), "*.mcc").Single();
            File.WriteAllText(Path.Combine(scans, "10MV-10x10.mcc"), File.ReadAllText(template).Replace("ENERGY=6.00", "ENERGY=10.00")
                .Replace("FIELD_INPLANE=300.00", "FIELD_INPLANE=100.00").Replace("FIELD_CROSSPLANE=300.00", "FIELD_CROSSPLANE=100.00"));
            var vm = new ScanComparisonViewModel((_, _) => Task.FromResult<string?>(root))
            { DosesFolder = folder, ScansFolder = scans, RescoreDelay = TimeSpan.Zero, ExportPlots = PlotSelection.None };
            await vm.RunCommand.ExecuteAsync(null);
            int all = vm.Rows.Count;
            var (row, next) = (vm.Rows[2], vm.Rows[3]);
            var pair = IgnoredPair.Of(row.Pair, scans);

            await vm.ToggleIgnoredCommand.ExecuteAsync(row);

            Assert.AreEqual(all - 1, vm.Rows.Count, vm.Status);
            Assert.IsFalse(vm.Rows.Any(r => ReferenceEquals(r.Pair, row.Pair)));
            Assert.AreSame(next.Pair, vm.SelectedRow?.Pair, "the next pair is chosen");
            StringAssert.Contains(vm.Status, "1 pair(s) ignored, see Unpaired");
            Assert.IsTrue(vm.Unpaired.Any(u => u.StartsWith(row.Scan, StringComparison.Ordinal) && u.Contains(": ignored; it had ")), vm.Unpaired[0]);
            Assert.IsTrue(IgnoredPairs.Load(IgnoredPairs.DefaultPath(scans)).Contains(pair), "kept with the scans");

            await vm.ExportCommand.ExecuteAsync(null);
            string results = Directory.GetFiles(root, "*-results.csv", SearchOption.AllDirectories).Single();
            Assert.AreEqual(all, File.ReadAllLines(results).Length, "the header and every pair but the ignored one");
            StringAssert.Contains(File.ReadAllText(results.Replace("-results.csv", "-unpaired.csv")), "ignored; it had ");
            StringAssert.Contains(File.ReadAllText(results.Replace("-results.csv", "-settings.txt")), "ignored pairs: 1, listed in ");

            // A new criterion and a new run both keep it ignored.
            vm.DosePercent = 3;
            await vm.Rescoring!;
            Assert.AreEqual(all - 1, vm.Rows.Count, vm.Status);
            await vm.RunCommand.ExecuteAsync(null);
            Assert.AreEqual(all - 1, vm.Rows.Count, vm.Status);

            vm.Show = ScanRows.IgnoredOnly;
            Assert.AreEqual(1, vm.Rows.Count);
            Assert.AreEqual("1 of 1 pair listed", vm.Listed);
            await vm.ToggleIgnoredCommand.ExecuteAsync(vm.Rows[0]);
            Assert.AreEqual(0, vm.Rows.Count);
            vm.Show = ScanRows.AllPairs;
            Assert.AreEqual(all, vm.Rows.Count);
            Assert.AreEqual(0, IgnoredPairs.Load(IgnoredPairs.DefaultPath(scans)).Pairs.Count);
        }
        finally { Directory.Delete(root, true); }
    });

    /// <summary>One of two repeats of a curve ignored: the other is no longer ambiguous, and the reference's folder keeps the choice.</summary>
    [TestMethod]
    public void IgnoringOneOfTwoRepeatsLeavesTheOtherUnambiguous() => OneQueue.Run(async () =>
    {
        string scan = Directory.GetFiles(Path.Combine(Resources(), "ptw scans"), "*.mcc").Single(), root = Root();
        string a = Directory.CreateDirectory(Path.Combine(root, "A")).FullName, b = Directory.CreateDirectory(Path.Combine(root, "B")).FullName;
        try
        {
            File.Copy(scan, Path.Combine(a, "scan.mcc"));
            File.Copy(scan, Path.Combine(b, "one.mcc"));
            File.Copy(scan, Path.Combine(b, "two.mcc"));
            var vm = new ScanSetViewModel((_, _) => Task.FromResult<string?>(root)) { FolderA = a, FolderB = b, ExportPlots = PlotSelection.None };
            await vm.RunCommand.ExecuteAsync(null);
            int all = vm.Rows.Count;
            var row = vm.Rows.First(r => r.Ambiguous == "1 of 2");

            await vm.ToggleIgnoredCommand.ExecuteAsync(row);

            Assert.AreEqual(all - 1, vm.Rows.Count, vm.Status);
            Assert.AreEqual("", vm.Rows.Single(r => ReferenceEquals(r.Pair.A, row.Pair.A)).Ambiguous);
            Assert.IsTrue(File.Exists(IgnoredPairs.DefaultPath(a)));
            Assert.IsFalse(File.Exists(IgnoredPairs.DefaultPath(b)), "the evaluated folder is untouched");
            await vm.ExportCommand.ExecuteAsync(null);
            Assert.AreEqual(all, File.ReadAllLines(Directory.GetFiles(root, "*-results.csv", SearchOption.AllDirectories).Single()).Length);
            StringAssert.Contains(File.ReadAllText(Directory.GetFiles(root, "*-unpaired.csv", SearchOption.AllDirectories).Single()), "ignored; it had passed");

            vm.Show = ScanRows.IgnoredOnly;
            await vm.ToggleIgnoredCommand.ExecuteAsync(vm.Rows.Single());
            vm.Show = ScanRows.AllPairs;
            Assert.AreEqual(all, vm.Rows.Count);
            Assert.AreEqual(2, vm.Rows.Count(r => ReferenceEquals(r.Pair.A, row.Pair.A) && r.Ambiguous.EndsWith("of 2", StringComparison.Ordinal)));
        }
        finally { Directory.Delete(root, true); }
    });

    [TestMethod]
    public void AScanMeasuredAgainOrADoseCalculatedAgainIsntIgnored()
    {
        var at = new DateTime(2026, 12, 21, 9, 30, 0);
        var ignored = IgnoredPairs.Empty;
        ignored.Add(new IgnoredPair("X06/Open.mcc", 3, at, "1.2.3"));
        Assert.IsTrue(ignored.Contains(new IgnoredPair("x06/open.MCC", 3, at, "1.2.3")), "a file's name without case");
        Assert.IsFalse(ignored.Contains(new IgnoredPair("X06/Open.mcc", 3, at.AddDays(1), "1.2.3")), "measured again");
        Assert.IsFalse(ignored.Contains(new IgnoredPair("X06/Open.mcc", 3, at, "1.2.4")), "calculated again");
        Assert.IsFalse(ignored.Contains(new IgnoredPair("X06/Open.mcc", 4, at, "1.2.3")), "another scan in the file");
    }

    [TestMethod]
    public void AFileThatIsntIgnoredPairsSaysSo()
    {
        string root = Root();
        try
        {
            File.WriteAllText(IgnoredPairs.DefaultPath(root), "{ \"pairs\": [ { \"scan\": \"a.mcc\", \"scanNumber\": 1 } ] }");
            var (read, problem) = ScanRows.LoadIgnored(root);
            Assert.IsNull(read);
            StringAssert.Contains(problem, "can't be read");
        }
        finally { Directory.Delete(root, true); }
    }
}
