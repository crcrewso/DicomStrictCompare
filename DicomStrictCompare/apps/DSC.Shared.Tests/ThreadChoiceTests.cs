using DSC.Library.Comparing;
using DSC.Shared.ViewModels;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace DSC.Shared.Tests;

/// <summary>
/// The Threads list and the machine settings file (crcrewso, 2026-11-15): steps of 1 to 4, then 2 to 12, then 4,
/// defaulting to the recommended count; machine settings kept in their own file.
/// </summary>
[TestClass]
[DoNotParallelize]   // CpuTopology.ChosenThreads is one setting for the whole process
public class ThreadChoiceTests
{
    private string _dir = "";
    [TestInitialize] public void MakeDir() => Directory.CreateDirectory(_dir = Path.Combine(Path.GetTempPath(), "dsc-settings-" + Guid.NewGuid().ToString("N")));
    [TestCleanup] public void RemoveDir() => Directory.Delete(_dir, recursive: true);

    private static MainViewModel NewMain(string? settingsPath = null) => new((_, _) => Task.FromResult<string?>(null), settingsPath);

    [TestMethod]
    public void TheStepsAreOneToFourThenTwoToTwelveThenFour()
    {
        CollectionAssert.AreEqual(new[] { 1, 2, 3, 4, 6, 8, 10, 12, 16, 20, 24, 28, 32 }, MachineSettings.ThreadCounts(32, 16).ToArray());
        CollectionAssert.AreEqual(new[] { 1, 2, 3, 4, 6, 8, 10, 12, 16 }, MachineSettings.ThreadCounts(16, 12).ToArray());
        // An off-step recommended count and maximum are listed too.
        CollectionAssert.AreEqual(new[] { 1, 2, 3, 4, 6, 7, 8, 10, 12, 16, 18 }, MachineSettings.ThreadCounts(18, 7).ToArray());
        CollectionAssert.AreEqual(new[] { 1, 2 }, MachineSettings.ThreadCounts(2, 2).ToArray());
        // A count between steps rounds down to a listed one.
        var listed = MachineSettings.ThreadCounts(32, 16);
        Assert.AreEqual(12, MachineSettings.ListedThreads(listed, 14));
        Assert.AreEqual(32, MachineSettings.ListedThreads(listed, 1000));
        Assert.AreEqual(1, MachineSettings.ListedThreads(listed, 0));
    }

    [TestMethod]
    public void TheListDefaultsToTheRecommendedCount()
    {
        var vm = NewMain();
        CollectionAssert.AreEqual(MachineSettings.ThreadCounts(Environment.ProcessorCount, CpuTopology.PhysicalCores).ToArray(),
            vm.ThreadChoices.Select(c => c.Count).ToArray());
        Assert.AreEqual(1, vm.ThreadChoices.Count(c => c.Recommended));
        Assert.AreEqual($"{CpuTopology.PhysicalCores} (recommended)", vm.Threads.ToString());
        Assert.IsNull(vm.ComparerSettings.Threads);   // kept as "recommended", so the file follows the machine
    }

    /// <summary>Every tab, the viewer and the exports follow the setting (crcrewso, 2026-12-30), from the file as well as the list.</summary>
    [TestMethod]
    public void EverythingFollowsTheChosenThreads()
    {
        if (Environment.ProcessorCount < 3) Assert.Inconclusive("needs a choice of threads");
        try
        {
            string file = Path.Combine(_dir, "settings.json");
            var vm = NewMain(file);
            Assert.AreEqual(CpuTopology.PhysicalCores, CpuTopology.Threads);
            vm.Threads = vm.ThreadChoices.First(c => c.Count == 2 || !c.Recommended && c.Count > 1);
            int chosen = vm.Threads.Count;
            Assert.AreEqual((chosen, chosen, chosen), (CpuTopology.Threads, CpuTopology.Loop().MaxDegreeOfParallelism, DSC.Plots.PlotSaver.Threads()));
            CpuTopology.ChosenThreads = null;
            Assert.AreEqual(chosen, NewMain(file).Threads.Count);
            Assert.AreEqual(chosen, CpuTopology.Threads, "read from the settings file");
            var (now, most) = (0, 0);
            Parallel.For(0, 60, CpuTopology.Loop(), _ =>
            {
                int n = Interlocked.Increment(ref now);
                for (int m = most; n > m; m = most) Interlocked.CompareExchange(ref most, n, m);
                Thread.Sleep(2);
                Interlocked.Decrement(ref now);
            });
            Assert.IsTrue(most <= chosen, $"{most} at once, {chosen} chosen");
        }
        finally { CpuTopology.ChosenThreads = null; }
    }

    /// <summary>A <see cref="Parallel"/> loop given no limit takes every logical processor, whatever is chosen: none may be.</summary>
    [TestMethod]
    public void NoLoopRunsWithoutALimit()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "DicomStrictCompare.slnx"))) dir = dir.Parent;
        if (dir is null) Assert.Inconclusive("the source isn't here");
        var loops = new[] { "DSC.Library", "DSC.Plots", "apps" }.SelectMany(d => Directory.GetFiles(Path.Combine(dir!.FullName, d), "*.cs", SearchOption.AllDirectories))
            .Where(f => !f.Contains(".Tests") && !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}"))
            .SelectMany(f => File.ReadLines(f).Select((line, i) => (Where: $"{Path.GetFileName(f)}:{i + 1}", Line: line)))
            .Where(l => System.Text.RegularExpressions.Regex.IsMatch(l.Line, @"\bParallel\.(For|ForEach|ForAsync|ForEachAsync|Invoke)\(|\.AsParallel\(")).ToArray();
        Assert.IsTrue(loops.Length > 5, "the loops are found");
        string[] limits = { "Loop(", "MaxDegreeOfParallelism", " parallel,", " options," };
        CollectionAssert.AreEqual(Array.Empty<string>(), loops.Where(l => !limits.Any(l.Line.Contains)).Select(l => l.Where).ToArray());
    }

    [TestMethod]
    public void TheAgreedReadingDefaults()
    {
        Assert.IsTrue(MachineSettings.Defaults.PartialTargetReads);
        Assert.AreEqual(4, MachineSettings.Defaults.Readers);
        var run = NewMain().RunSettings;
        Assert.IsTrue(run.PartialTargetReads);
        Assert.AreEqual(4, run.Queue!.Readers);
    }

    [TestMethod]
    public void TheWindowStartsAtTheAgreedCriteriaAndCaxMax()
    {
        // crcrewso, 2026-11-18: 0.1%/0 mm, 3%/2 mm local, 3%/2 mm global gamma, CAX normalization. Since 2026-12-24 the
        // first is for photon beams only and the second for electron beams only.
        CollectionAssert.AreEqual(new[]
        {
            new DtaSpec(0.1, 0, 10, Global: true, AppliesTo: BeamsCompared.Photon),
            new DtaSpec(3, 2, 10, Global: false, AppliesTo: BeamsCompared.Electron),
            new DtaSpec(3, 2, 10, Global: true, Gamma: true),
        }, DtaSpec.Defaults.ToArray());
        var vm = NewMain(Path.Combine(_dir, "settings.json"));
        Assert.AreEqual(MaximumKind.CaxMax, vm.Maximum);
        CollectionAssert.AreEqual(DtaSpec.Defaults.ToArray(), vm.Criteria.Select(c => c.ToSpec()).ToArray());
    }

    [TestMethod]
    public void TheViewerOpensFromTheCommandLineAndNotWithoutARun()
    {
        var options = LaunchOptions.Parse(new[] { "--viewer", "/a/RD.1.dcm", "/b/RD.2.dcm" });
        Assert.AreEqual("/a/RD.1.dcm", options.ViewerReference);
        Assert.AreEqual("/b/RD.2.dcm", options.ViewerEvaluated);
        Assert.IsFalse(options.GpuFloat);
        Assert.IsTrue(LaunchOptions.Parse(new[] { "--gpu-float" }).GpuFloat);
        var vm = NewMain(Path.Combine(_dir, "settings.json"));
        var row = new ResultRow("k", "RD.1.dcm", "RD.2.dcm", DtaSpec.Defaults[0], 0, 0, 0, null, null, null, 0, null);
        Assert.IsFalse(vm.ViewDifference(row), "no session yet, so no pair to open");
        Assert.IsNull(vm.Viewer.Url);
    }

    [TestMethod]
    public void SettingsAreKeptInTheirFileButMaxIsNot()
    {
        string path = Path.Combine(_dir, "settings.json");
        var vm = NewMain(path);
        Assert.IsFalse(File.Exists(path), "nothing is written until a setting changes");
        vm.Threads = vm.ThreadChoices[0];
        vm.Engine = ComparerKind.MultiThread;
        vm.Readers = 2;
        Assert.IsTrue(File.Exists(path));

        var again = NewMain(path);
        Assert.AreEqual(1, again.Threads.Count);
        Assert.AreEqual(ComparerKind.MultiThread, again.Engine);
        Assert.AreEqual(2, again.Readers);

        // Max belongs to the comparison, not to this machine's file. GPU float, on the Settings tab, is kept with the
        // rest of it (crcrewso, 2026-11-30: settings restore "might be missing the float v double").
        again.Maximum = MaximumKind.GlobalMax;
        again.GpuFloat = true;
        again.Readers = 3;
        var third = NewMain(path);
        Assert.AreEqual(MaximumKind.CaxMax, third.Maximum);
        Assert.IsTrue(third.GpuFloat);
        Assert.AreEqual(3, third.Readers);
    }

    [TestMethod]
    public void TheThemeIsKeptAndResetPutsEverySettingBack()
    {
        string path = Path.Combine(_dir, "settings.json");
        var vm = NewMain(path);
        Assert.AreEqual(AppTheme.System, vm.Theme);
        vm.Theme = AppTheme.Light;
        vm.Readers = 6;
        vm.GpuFloat = true;
        var again = NewMain(path);
        Assert.AreEqual(AppTheme.Light, again.Theme);
        Assert.AreEqual(6, again.Readers);
        Assert.IsTrue(again.GpuFloat);

        // Reset: the Settings tab's defaults, GPU float included, saved at once (crcrewso, 2026-11-30).
        vm.ResetSettingsCommand.Execute(null);
        Assert.AreEqual((AppTheme.System, MachineSettings.Defaults.Readers, false), (vm.Theme, vm.Readers, vm.GpuFloat));
        Assert.AreEqual(MachineSettings.Defaults, MachineSettings.Load(path, out _));
    }

    [TestMethod]
    public void TheCompactViewIsOnByDefaultKeptAndReset()
    {
        // crcrewso, 2026-12-24: a switch on the Settings tab, on by default, for a settings file from before it too.
        string path = Path.Combine(_dir, "settings.json");
        File.WriteAllText(path, "{ \"Version\": 1, \"Theme\": \"Dark\" }");
        var vm = NewMain(path);
        Assert.IsTrue(vm.CompactView);
        vm.CompactView = false;
        Assert.IsFalse(NewMain(path).CompactView, "turned off, it stays off");
        vm.ResetSettingsCommand.Execute(null);
        Assert.IsTrue(vm.CompactView);
        Assert.IsTrue(NewMain(path).CompactView);
    }

    [TestMethod]
    public void AWindowTooSmallForTheStandardViewShowsTheCompactOneUntilItGrows()
    {
        string path = Path.Combine(_dir, "settings.json");
        var vm = NewMain(path);
        vm.CompactView = false;
        vm.FitTo(MainViewModel.StandardWidth, MainViewModel.StandardHeight);
        Assert.IsFalse(vm.ShowsCompact || vm.CompactForSize);
        var changed = new List<string?>();
        vm.PropertyChanged += (_, e) => changed.Add(e.PropertyName);
        foreach (var (w, h) in new[] { (MainViewModel.StandardWidth - 1, 1000), (1900, MainViewModel.StandardHeight - 1) })
        {
            vm.FitTo(w, h);
            Assert.IsTrue(vm.ShowsCompact && vm.CompactForSize, $"{w} x {h}");
        }
        CollectionAssert.Contains(changed, nameof(MainViewModel.ShowsCompact));
        Assert.IsFalse(vm.CompactView || NewMain(path).CompactView, "the choice itself is kept");
        vm.FitTo(1280, 820);
        Assert.IsFalse(vm.ShowsCompact);
        vm.CompactView = true;
        vm.FitTo(900, 600);
        Assert.IsTrue(vm.ShowsCompact && !vm.CompactForSize, "chosen, so there is nothing to explain");
        string size = $"{MainViewModel.StandardWidth} × {MainViewModel.StandardHeight}";
        StringAssert.Contains(HelpText.CompactView, size);
        StringAssert.Contains(HelpText.CompactForSize, size);
    }

    [TestMethod]
    public void AFileNamingTheRemovedIlgpuEngineLoadsWithOpenClAndSaysSo()
    {
        // 2.0 dropped ILGPU (crcrewso, 2026-12-01); the rest of the file must survive it.
        string path = Path.Combine(_dir, "settings.json");
        File.WriteAllText(path, "{ \"Version\": 1, \"Engine\": \"Ilgpu\", \"Readers\": 6, \"Theme\": \"Dark\" }");
        var s = MachineSettings.Load(path, out var problem);
        Assert.AreEqual((ComparerKind.OpenCl, 6, AppTheme.Dark), (s.Engine, s.Readers, s.Theme));
        StringAssert.Contains(problem, "ILGPU");
        var vm = NewMain(path);
        Assert.AreEqual(ComparerKind.OpenCl, vm.Engine);
        StringAssert.Contains(vm.Status, "ILGPU", "the window says so");
    }

    [TestMethod]
    public void AnUnreadableFileGivesTheDefaultsAndSaysSo()
    {
        string path = Path.Combine(_dir, "settings.json");
        File.WriteAllText(path, "{ not json");
        var s = MachineSettings.Load(path, out var problem);
        Assert.AreEqual(MachineSettings.Defaults, s);
        StringAssert.Contains(problem, "using the defaults");
        Assert.AreEqual(MachineSettings.Defaults, MachineSettings.Load(Path.Combine(_dir, "missing.json"), out var none));
        Assert.IsNull(none);
    }
}
