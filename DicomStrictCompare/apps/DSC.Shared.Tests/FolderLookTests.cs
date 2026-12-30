using System.Diagnostics;
using DSC.Shared.ViewModels;

namespace DSC.Shared.Tests;

/// <summary>
/// FX47: Run froze the window for 16 s when a network folder had gone. The folders are looked for off the window's
/// thread, so Run gives the thread back at once, says what it's doing, and can be cancelled.
/// </summary>
[TestClass]
public class FolderLookTests
{
    private static Task<string?> NoPicker(string title, string? start) => Task.FromResult<string?>(null);
    private static readonly string Gone = Path.Combine(Path.GetTempPath(), "dsc-gone-" + Guid.NewGuid().ToString("N"));

    [TestMethod]
    public void EveryRunLooksForItsFoldersWithoutHoldingTheWindow() => OneQueue.Run(async () =>
    {
        var vm = new MainViewModel(NoPicker) { ReferenceFolder = Gone, EvaluatedFolder = Gone };
        (vm.Scans.DosesFolder, vm.Scans.ScansFolder) = (Gone, Gone);
        (vm.ScanSets.FolderA, vm.ScanSets.FolderB) = (Gone, Gone);
        var tabs = new (CommunityToolkit.Mvvm.Input.IAsyncRelayCommand Run, System.ComponentModel.INotifyPropertyChanged Tab, Func<(bool, string)> Now, string Then)[]
        {
            (vm.RunCommand, vm, () => (vm.IsRunning, vm.Status), "Both folders must exist."),
            (vm.MatchCommand, vm, () => (vm.IsRunning, vm.Status), "Both folders must exist."),
            (vm.Scans.RunCommand, vm.Scans, () => (vm.Scans.IsRunning, vm.Scans.Status), "Choose a doses folder of RT Dose and RT Plan files."),
            (vm.ScanSets.RunCommand, vm.ScanSets, () => (vm.ScanSets.IsRunning, vm.ScanSets.Status), "Choose the reference: a folder of PTW mcc scans."),
        };
        foreach (var (run, tab, now, then) in tabs)
        {
            var seen = new List<(bool, string)>();
            tab.PropertyChanged += (_, _) => seen.Add(now());
            await run.ExecuteAsync(null);
            CollectionAssert.Contains(seen, (true, FolderLook.Said), "busy, and saying so, while it looks");
            Assert.AreEqual((false, then), now());
        }
    });

    [TestMethod]
    public void TheLookIsntOnTheWindowsThread() => OneQueue.Run(async () =>
    {
        int window = Environment.CurrentManagedThreadId;
        using var asked = new ManualResetEventSlim();
        // The look waits for this thread, so it would never end if this thread were the one looking.
        var looking = FolderLook.Async(() => (asked.Wait(TimeSpan.FromSeconds(20)), Environment.CurrentManagedThreadId), _ => { });
        asked.Set();
        var (done, (answered, thread)) = await looking;
        Assert.IsTrue(done && answered);
        Assert.AreNotEqual(window, thread);
    });

    [TestMethod]
    public void CancelStopsTheWait() => OneQueue.Run(async () =>
    {
        using var never = new ManualResetEventSlim();
        CancellationTokenSource? cancel = null;
        var looking = FolderLook.Async(() => { never.Wait(TimeSpan.FromSeconds(20)); return true; }, c => cancel = c);
        Assert.IsNotNull(cancel);
        var timer = Stopwatch.StartNew();
        cancel.Cancel();
        Assert.IsFalse((await looking).Done);
        Assert.IsNull(cancel, "no longer busy");
        Assert.IsTrue(timer.Elapsed < TimeSpan.FromSeconds(10), $"{timer.Elapsed}");
        never.Set();
    });

    [TestMethod]
    public void BrowseOpensNearTheFirstFolderThatIsThereAndDoesntWaitForOneThatIsnt() => OneQueue.Run(async () =>
    {
        string here = Path.GetFullPath(Path.GetTempPath()).TrimEnd(Path.DirectorySeparatorChar);
        var folders = new LastFolders();
        Assert.AreEqual(here, await folders.StartAsync("A", Path.Combine(Gone, "doses"), Path.Combine(here, "scans")));
        Assert.IsNull(await folders.StartAsync("A", null, "", Path.Combine(Gone, "doses")));

        using var never = new ManualResetEventSlim();
        Assert.AreEqual("next", await FolderLook.FirstAsync(TimeSpan.FromMilliseconds(500), () => { never.Wait(TimeSpan.FromSeconds(20)); return "late"; }, () => null, () => "next"));
        never.Set();
    });

    /// <summary>FX46: crane's screen, 3050 × 1988 px less the taskbar, and a window that opened 228 px in and ran 250 px past it.</summary>
    [TestMethod]
    [DataRow(228, 3050, 0, 3050, 0, 3050)]      // as wide as the screen: to its edge
    [DataRow(228, 3072, 0, 3050, 0, 3050)]      // its frame makes it wider: cut
    [DataRow(228, 1920, 0, 3050, 228, 1920)]    // fits where it is: left alone
    [DataRow(1500, 1920, 0, 3050, 1130, 1920)]  // fits, but not there: moved, not cut
    [DataRow(-40, 1920, 0, 3050, 0, 1920)]
    [DataRow(3100, 1200, 3050, 1920, 3100, 1200)]   // a second screen, to the right
    [DataRow(-1900, 2000, -1920, 1920, -1920, 1920)] // and one to the left
    public void AWindowEndsUpWhollyOnItsScreen(int at, int length, int screenAt, int screenLength, int wantAt, int wantLength) =>
        Assert.AreEqual((wantAt, wantLength), LastWindow.Inside(at, length, screenAt, screenLength));
}
