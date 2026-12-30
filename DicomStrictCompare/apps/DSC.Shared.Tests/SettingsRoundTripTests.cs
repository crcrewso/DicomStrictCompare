using System.Text.Json;
using System.Text.Json.Nodes;
using DSC.Library.Comparing;
using DSC.Library.Matching;
using DSC.Library.Profiles;
using DSC.Shared.Graphs;
using DSC.Shared.ViewModels;

namespace DSC.Shared.Tests;

/// <summary>Every setting is saved, and comes back at the next launch, whatever build saved it (crcrewso, 2026-12-29).</summary>
[TestClass]
public class SettingsRoundTripTests
{
    private string _dir = "", _path = "";

    [TestInitialize]
    public void Make() => _path = Path.Combine(Directory.CreateDirectory(_dir = Path.Combine(Path.GetTempPath(), "dsc-settings-" + Guid.NewGuid().ToString("N"))).FullName, "settings.json");

    [TestCleanup]
    public void Clean()
    {
        // The metrics, offsets and legend are the process's; put them back for the other tests.
        ProfileMetricChoice.Current = ProfileMetricChoice.Default;
        ScanRows.Offsets = DepthOffsets.None;
        DSC.Plots.ProfilePlot.LegendShown = true;
        Directory.Delete(_dir, true);
    }

    private static MainViewModel Launch(string path) => new((_, _) => Task.FromResult<string?>(null), path);

    /// <summary>Every setting at a value that isn't its default.</summary>
    private static MachineSettings AllChanged() => new()
    {
        Engine = ComparerKind.OpenCl, Threads = 2, PairsAtOnce = 3, PartialTargetReads = false, Readers = 7, PairsHeld = 5, Device = "Iris",
        AlgorithmTokens = "AAA; AXB; mine", MachineNames = "TrueBeamA = TrueBeamB", EnergyNames = "15X = 16X", Theme = AppTheme.Dark, CompactView = false,
        ScansLayout = ScansLayout.Below, GpuFloat = true, ResultsColumnOrder = ColumnLayout.Results.Default.Reverse().ToArray(),
        ResultsHiddenColumns = new[] { "s" }, ScanPairsColumnOrder = ColumnLayout.ScanPairs.Default.Reverse().ToArray(), ScanPairsHiddenColumns = new[] { "Scan" },
        ScanSetPairsColumnOrder = ColumnLayout.ScanSetPairs.Default.Reverse().ToArray(), ScanSetPairsHiddenColumns = new[] { "Header" },
        ProfileMetrics = new[] { ProfileMetricChoice.Metrics[^1].Metric.ToString() }, BeamMatch = BeamMatchSettings.Parse("many; mu=2")!.Format(), IecBanding = IecBanding.HalfField,
        MetricsAboutSessionCentre = true, MetricsDetector = true, ProfileLegend = false, DepthOffsetChamberPhotonMm = -1.65, DepthOffsetChamberElectronMm = -1.4,
        DepthOffsetDiodePhotonMm = 0.2, DepthOffsetDiodeElectronMm = 0.3,
        StartWhereLeftOff = false, LastDosesVsDoses = Doses, LastDosesVsScans = DosesVsScans, LastScansVsScans = ScansVsScans, LastWindow = new(1500, 900, true),
        LastFolders = new() { ["Latest"] = "/a" },
    };

    // Every value of each tab, none of them its starting one.
    private static readonly LastDoses Doses = new()
    {
        ReferenceFolder = "/r", EvaluatedFolder = "/e", ReferenceAlias = "Old", EvaluatedAlias = "New", ReferenceAlgorithm = "AAA", EvaluatedAlgorithm = "AXB",
        Match = DoseMatchStrategy.Identifier, GlobalReferenceDose = MaximumKind.GlobalMax, ExportPlots = DSC.Plots.PlotSelection.None,
        Criteria = new LastCriterion[] { new(3, 2, 5, false, true, BeamsCompared.Photon), new(0.5, 0) },
    };
    private static readonly LastDosesVsScans DosesVsScans = new()
    {
        DosesFolder = "/d", ScansFolder = "/s", DosesAlias = "TPS", ScansAlias = "Tank", PlanFilter = "Open", Reference = ProfileReference.Calculated, ScaleBySession = true,
        ExcludeFolders = "old", NewestOnly = true, DosePercent = 2, DistanceMm = 3, Test = ProfileTest.Strict, Local = true, ThresholdPercent = 5, DepthShift = true, PassRatePercent = 90,
        PlotFormat = "svg", ExportPlots = DSC.Plots.PlotSelection.All,
    };
    private static readonly LastScansVsScans ScansVsScans = new()
    {
        ReferenceFolder = "/a", EvaluatedFolder = "/b", ReferenceAlias = "Then", EvaluatedAlias = "Now",
        ExcludeFolders = "old", NewestOnly = true, DosePercent = 2, DistanceMm = 3, Test = ProfileTest.Strict, Local = true, ThresholdPercent = 5, DepthShift = true, PassRatePercent = 90,
        PlotFormat = "svg", ExportPlots = DSC.Plots.PlotSelection.All,
    };

    private static MainViewModel Start(string path, params string[] args)
    {
        var vm = Launch(path);
        vm.Apply(LaunchOptions.Parse(args));
        return vm;
    }

    private MachineSettings Kept => MachineSettings.Load(_path, out _);

    [TestMethod]
    public void AStartIsWhereTheLastOneWasLeft()
    {
        foreach (var section in new object[] { Doses, DosesVsScans, ScansVsScans })
            foreach (var p in section.GetType().GetProperties()) Assert.IsNotNull(p.GetValue(section), $"{p.Name}: a new value needs one here");
        (new MachineSettings { LastDosesVsDoses = Doses, LastDosesVsScans = DosesVsScans, LastScansVsScans = ScansVsScans, LastWindow = new(1500, 900, true) }).Save(_path);
        string before = File.ReadAllText(_path);
        var vm = Start(_path);
        Assert.AreEqual(("/r", "/d", "/b", 2), (vm.ReferenceFolder, vm.Scans.DosesFolder, vm.ScanSets.FolderB, vm.Criteria.Count));
        Assert.AreEqual(new LastWindow(1500, 900, true), vm.Window);
        vm.Readers = 6;   // a save writes each tab as it stands: nothing may have been lost on the way in
        Assert.AreEqual(before.Replace("\"Readers\": 4", "\"Readers\": 6"), File.ReadAllText(_path));

        vm.Criteria.RemoveAt(0);
        vm.Scans.PlanFilter = "";
        vm.Window = new(1000, 700);
        vm.Remember();   // as the window closes
        vm = Start(_path);
        Assert.AreEqual((1, "", "old", new LastWindow(1000, 700)), (vm.Criteria.Count, vm.Scans.PlanFilter, vm.Scans.ExcludeFolders, vm.Window));
    }

    [TestMethod]
    public void AnUnchangedTabKeepsNothingAndTheTickForgets()
    {
        var vm = Start(_path);
        vm.Remember();
        Assert.IsFalse(File.Exists(_path), "nothing to keep, nothing written");
        vm.ReferenceFolder = "/r";
        vm.Remember();
        Assert.AreEqual(("/r", null, "/r"), (Kept.LastDosesVsDoses!.ReferenceFolder, Kept.LastDosesVsDoses.Criteria, Kept.LastDosesVsScans!.DosesFolder));
        vm.StartWhereLeftOff = false;
        Assert.IsFalse(File.ReadAllText(_path).Contains("/r", StringComparison.Ordinal), "forgotten at once");
        vm.Remember();
        Assert.AreEqual("", Start(_path).ReferenceFolder);
    }

    [TestMethod]
    public void AScriptStartsAfreshAndLeavesWhatIsKeptAlone()
    {
        (new MachineSettings { LastDosesVsDoses = Doses, LastDosesVsScans = DosesVsScans, LastWindow = new(1500, 900) }).Save(_path);
        var vm = Start(_path, "--reference", "/script");
        Assert.AreEqual(("/script", "", 1.0, new LastWindow()), (vm.ReferenceFolder, vm.EvaluatedFolder, vm.Scans.DosePercent, vm.Window));
        CollectionAssert.AreEqual(DtaSpec.Defaults.ToArray(), vm.Criteria.Select(c => c.ToSpec()).ToArray());
        vm.Remember();
        vm.Readers = 6;
        Assert.AreEqual(("/r", "/d", 6, 1500.0), (Kept.LastDosesVsDoses!.ReferenceFolder, Kept.LastDosesVsScans!.DosesFolder, Kept.Readers, Kept.LastWindow!.Width));
    }

    [TestMethod]
    public void TwoWindowsAndALaterBuildKeepTheirPartsOfATab()
    {
        Start(_path).Readers = 6;
        var (a, b) = (Start(_path), Start(_path));
        a.ReferenceFolder = "/r";
        a.Remember();
        b.Scans.DosePercent = 3;
        b.Remember();
        Assert.AreEqual(("/r", 3.0), (Kept.LastDosesVsDoses!.ReferenceFolder, Kept.LastDosesVsScans!.DosePercent));
        var file = JsonNode.Parse(File.ReadAllText(_path))!.AsObject();
        file["LastDosesVsScans"]!["Test"] = "Chi";
        file["LastDosesVsScans"]!["New"] = 1;
        File.WriteAllText(_path, file.ToJsonString());
        var vm = Start(_path);
        Assert.AreEqual((3.0, ProfileTest.Gamma), (vm.Scans.DosePercent, vm.Scans.Test), "only the unknown test is its default");
        StringAssert.Contains(vm.SettingsLight.Hover, "LastDosesVsScans.Test \"Chi\"");
        vm.Scans.DosePercent = 2;
        vm.Remember();
        var section = JsonNode.Parse(File.ReadAllText(_path))!["LastDosesVsScans"]!;
        Assert.AreEqual(("Chi", 1, 2.0), ((string?)section["Test"], (int)section["New"]!, (double)section["DosePercent"]!));
    }

    [TestMethod]
    public void AResetPutsTheCriteriaBackAndLeavesTheFolders()
    {
        (new MachineSettings { LastDosesVsDoses = Doses, LastDosesVsScans = DosesVsScans, LastScansVsScans = ScansVsScans }).Save(_path);
        var vm = Start(_path);
        vm.ResetSettingsCommand.Execute(null);
        CollectionAssert.AreEqual(DtaSpec.Defaults.ToArray(), vm.Criteria.Select(c => c.ToSpec()).ToArray());
        Assert.AreEqual(("/r", "/d", "/s", "/a"), (vm.ReferenceFolder, vm.Scans.DosesFolder, vm.Scans.ScansFolder, vm.ScanSets.FolderA));
        Assert.AreEqual(("", "", 1.0, "Reference"), (vm.Scans.PlanFilter, vm.ScanSets.ExcludeFolders, vm.ScanSets.DosePercent, vm.ReferenceAlias));
    }

    private static Dictionary<string, string> Values(string path) =>
        JsonNode.Parse(File.ReadAllText(path))!.AsObject().ToDictionary(p => p.Key, p => p.Value?.ToJsonString() ?? "null");

    [TestMethod]
    public void EverySettingComesBackAndChangingOneLeavesTheRest()
    {
        AllChanged().Save(_path);
        var before = Values(_path);
        new MachineSettings().Save(Path.Combine(_dir, "defaults.json"));
        var defaults = Values(Path.Combine(_dir, "defaults.json"));
        CollectionAssert.AreEqual(new[] { "Version" }, before.Where(p => defaults[p.Key] == p.Value).Select(p => p.Key).ToArray(),
            "a new setting needs a changed value in AllChanged");

        var vm = Launch(_path);
        CollectionAssert.AreEquivalent(before.ToArray(), Values(_path).ToArray(), "opening the window writes nothing different");
        vm.Readers = 6;
        before["Readers"] = "6";
        foreach (string last in before.Keys.Where(k => k.StartsWith("Last", StringComparison.Ordinal)).ToArray()) before[last] = "null";   // the tick is off: nothing is kept
        string lost = string.Join(", ", Values(_path).Where(p => before[p.Key] != p.Value).Select(p => $"{p.Key} {before[p.Key]} -> {p.Value}"));
        Assert.AreEqual("", lost);
        Assert.AreEqual("", string.Join(", ", before.Keys.Except(Values(_path).Keys)));
    }

    [TestMethod]
    public void ANewerBuildsSettingsSurviveThisOne()
    {
        AllChanged().Save(_path);
        var file = JsonNode.Parse(File.ReadAllText(_path))!.AsObject();
        file["FromALaterBuild"] = new JsonObject { ["a"] = 1 };
        file["ScansLayout"] = "Diagonal";   // a choice this build doesn't have
        File.WriteAllText(_path, file.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));

        var vm = Launch(_path);
        Assert.AreEqual((7, AppTheme.Dark, ScansLayout.Left), (vm.Readers, vm.Theme, vm.ScansLayout), "one unknown value costs only itself");
        vm.Readers = 6;
        Assert.AreEqual("{\"a\":1}", Values(_path)["FromALaterBuild"], "kept for the build that knows it");
        Assert.AreEqual("\"Diagonal\"", Values(_path)["ScansLayout"], "not chosen here, so not written over");
        vm.ScansLayout = ScansLayout.Right;
        Assert.AreEqual("\"Right\"", Values(_path)["ScansLayout"], "chosen here");
    }

    [TestMethod]
    public void TwoWindowsKeepEachOthersChanges()
    {
        var a = Launch(_path);
        var b = Launch(_path);
        b.Theme = AppTheme.Dark;
        a.Readers = 7;
        var next = Launch(_path);
        Assert.AreEqual((AppTheme.Dark, 7), (next.Theme, next.Readers));
        a.ResetSettingsCommand.Execute(null);
        Assert.AreEqual(MachineSettings.Defaults, MachineSettings.Load(_path, out _), "a reset resets everything");
    }

    [TestMethod]
    public void ACommandLinesOptionsArentSaved()
    {
        var vm = Launch(_path);
        vm.Readers = 7;
        vm.Apply(LaunchOptions.Parse(new[] { "--gpu-float", "--beam-match", "many; mu=2" }));
        Assert.IsTrue(vm.GpuFloat && vm.BeamMatch.StartsWith("many", StringComparison.Ordinal), "used in this window");
        vm.Readers = 6;
        var next = Launch(_path);
        Assert.AreEqual((false, 6), (next.GpuFloat, next.Readers));
        Assert.AreEqual(BeamMatchSettings.Default.Format(), next.BeamMatch);
    }

    [TestMethod]
    public void TheLightSaysWhatBecameOfTheFile()
    {
        Assert.AreEqual((LightState.None, "settings.json: not made yet, defaults in use"), (Launch(_path).SettingsLight.State, Launch(_path).SettingsLight.Text));
        var vm = Launch(_path);
        vm.Readers = 6;
        Assert.AreEqual(LightState.Loaded, vm.SettingsLight.State);
        StringAssert.StartsWith(vm.SettingsLight.Text, "settings.json: saved ");
        Assert.AreEqual("settings.json: loaded", Launch(_path).SettingsLight.Text);
        Assert.AreEqual(_path, Launch(_path).SettingsLight.Hover);
        File.WriteAllText(_path, "{ \"Readers\": 6, \"Theme\": \"Sepia\" }");
        Assert.AreEqual(LightState.Check, Launch(_path).SettingsLight.State);
        StringAssert.Contains(Launch(_path).SettingsLight.Hover, "Theme \"Sepia\"");

        File.WriteAllText(_path, "{ not json");
        vm = Launch(_path);
        Assert.AreEqual(LightState.Problem, vm.SettingsLight.State);
        vm.Readers = 5;
        Assert.AreEqual("{ not json", File.ReadAllText(_path + ".unreadable"), "kept, not lost, when the settings are next saved");
        Assert.AreEqual(5, Launch(_path).Readers);
        CollectionAssert.AreEquivalent(new[] { "settings.json", "settings.json.unreadable" }, Directory.GetFiles(_dir).Select(Path.GetFileName).ToArray());
    }

    [TestMethod]
    public void AScansFoldersFixesFileShowsBeforeARunAndIsCountedAfterIt() => OneQueue.Run(async () =>
    {
        var light = new HeaderFixesLight();
        light.Look(Path.Combine(_dir, "nowhere"));
        await light.Looking;
        Assert.IsFalse(light.Light.Shown);
        light.Look(_dir);
        await light.Looking;
        Assert.AreEqual((LightState.None, "dsc-header-fixes.json: none"), (light.Light.State, light.Light.Text));
        var fixes = new ScanHeaderFixes();
        fixes.Set(new ScanHeaderFix("a.mcc", 1, Energy: 6));
        fixes.Save(ScanHeaderFixes.DefaultPath(_dir));
        light.Look("x");
        light.Look(_dir);   // only the last folder typed is looked in
        await light.Looking;
        Assert.AreEqual((LightState.Loaded, "dsc-header-fixes.json: 1 fix"), (light.Light.State, light.Light.Text));
        light.Ran(_dir, 1, 0);
        Assert.AreEqual((LightState.Loaded, "dsc-header-fixes.json: 1 fix, 1 scan(s) fixed"), (light.Light.State, light.Light.Text));
        light.Ran(_dir, 0, 1);
        Assert.AreEqual(LightState.Check, light.Light.State);
        new ScanHeaderFixes().Save(ScanHeaderFixes.DefaultPath(_dir));   // its only fix removed (UX53)
        light.Look(_dir);
        await light.Looking;
        Assert.AreEqual((LightState.None, "dsc-header-fixes.json: no fixes in it"), (light.Light.State, light.Light.Text));
        File.WriteAllText(ScanHeaderFixes.DefaultPath(_dir), "{ not json");
        light.Look(_dir);
        await light.Looking;
        Assert.AreEqual(LightState.Problem, light.Light.State);
    });
}
