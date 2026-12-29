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
        MetricsAboutSessionCentre = true, ProfileLegend = false, DepthOffsetChamberPhotonMm = -1.65, DepthOffsetChamberElectronMm = -1.4,
        DepthOffsetDiodePhotonMm = 0.2, DepthOffsetDiodeElectronMm = 0.3,
    };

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
        File.WriteAllText(ScanHeaderFixes.DefaultPath(_dir), "{ not json");
        light.Look(_dir);
        await light.Looking;
        Assert.AreEqual(LightState.Problem, light.Light.State);
    });
}
