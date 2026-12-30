using DSC.Shared.ViewModels;

namespace DSC.Shared.Tests;

/// <summary>Each Browse and Save dialog opens where it was last used, else where any was (crcrewso, 2026-12-30).</summary>
[TestClass]
public class LastFoldersTests
{
    private string _root = "";
    private string Folder(string name) => Directory.CreateDirectory(Path.Combine(_root, name)).FullName;

    [TestInitialize]
    public void MakeFolder() => _root = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "dsc-last-" + Guid.NewGuid().ToString("N"))).FullName;
    [TestCleanup]
    public void RemoveFolder() => Directory.Delete(_root, true);

    [TestMethod]
    public void AChooserOpensAtItsOwnLastPlaceThenTheLatestOfAll() => OneQueue.Run(async () =>
    {
        string? opened = null, answer = null;
        Task<string?> Pick(string title, string? start) { opened = start; return Task.FromResult(answer); }
        string settings = Path.Combine(_root, "settings.json"), doses = Folder("doses/E15V15"), scans = Folder("scans/TrueBeamA"), results = Folder("results");
        var vm = new MainViewModel(Pick, settings);
        vm.Apply(LaunchOptions.Parse(Array.Empty<string>()));

        answer = doses;
        await vm.BrowseSourceCommand.ExecuteAsync(null);
        answer = null;
        await vm.ScanSets.BrowseACommand.ExecuteAsync(null);
        Assert.AreEqual(Path.GetDirectoryName(doses), opened, "never used: where the latest dialog of any tab was");
        answer = scans;
        await vm.ScanSets.BrowseACommand.ExecuteAsync(null);
        vm.ReferenceFolder = "";
        answer = null;
        await vm.BrowseSourceCommand.ExecuteAsync(null);
        Assert.AreEqual(Path.GetDirectoryName(doses), opened, "its own last place, though its box is empty and another was used since");
        vm.ReferenceFolder = Path.Combine(results, "typed");
        await vm.BrowseSourceCommand.ExecuteAsync(null);
        Assert.AreEqual(results, opened, "beside what the box holds");

        vm.Folders.Used("DosesVsDoses.Export", results);
        vm.Remember();
        vm = new MainViewModel(Pick, settings);
        vm.Apply(LaunchOptions.Parse(Array.Empty<string>()));
        Assert.AreEqual(results, await vm.Folders.StartAsync("DosesVsDoses.Export"), "kept for the next start");
        Assert.AreEqual(results, await vm.Folders.StartAsync("ScansVsScans.Plot"));
        Assert.AreEqual(Path.GetDirectoryName(scans), await vm.Folders.StartAsync("ScansVsScans.Reference"));
        Directory.Delete(results, true);
        Assert.IsNull(await vm.Folders.StartAsync("DosesVsDoses.Export"), "gone, and it was the latest too");
        vm.StartWhereLeftOff = false;
        Assert.IsFalse(File.ReadAllText(settings).Contains(_root, StringComparison.Ordinal), "forgotten with the rest");
    });
}
