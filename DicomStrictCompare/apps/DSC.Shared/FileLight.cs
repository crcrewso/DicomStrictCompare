using CommunityToolkit.Mvvm.ComponentModel;
using DSC.Library.Profiles;
using DSC.Shared.Graphs;

namespace DSC.Shared;

/// <summary>A file's state, as its light shows it: not looked for, not there, in use, in use with something to look at, or unusable.</summary>
public enum LightState { Off, None, Loaded, Check, Problem }

/// <summary>
/// A file the window reads by itself, as a light and its name (crcrewso, 2026-12-29: "a status light and file name for
/// loaded json and settings files should exist somewhere"). The words say what the colour does.
/// </summary>
public sealed record FileLight(LightState State, string Text, string Hover)
{
    public static FileLight Off { get; } = new(LightState.Off, "", "");
    public bool Shown => State != LightState.Off;
    public string Colour => State switch
    {
        LightState.Loaded => "#2E9E5B",
        LightState.Check => "#E09A10",
        LightState.Problem => "#D64545",
        _ => "#8A8A8A",
    };

    /// <summary>The machine settings file's light.</summary>
    public static FileLight Settings(string path, LightState state, string said) =>
        new(state, $"{Path.GetFileName(path)}: {said}", path);
}

/// <summary>
/// The light for a scans folder's header fixes: looked for as soon as the folder is chosen, so a missing file shows before a
/// run, and counted after one.
/// </summary>
public sealed partial class HeaderFixesLight : ObservableObject
{
    private int _asked;

    [ObservableProperty] private FileLight _light = FileLight.Off;

    /// <summary>The last look at a folder, for a test to wait for.</summary>
    public Task Looking { get; private set; } = Task.CompletedTask;

    /// <summary>Looks in a folder, a moment after the last keystroke and off the window's thread: it may be on a slow share.</summary>
    public void Look(string folder)
    {
        int mine = ++_asked;
        Looking = LookAsync(folder.Trim(), mine);
    }

    private async Task LookAsync(string folder, int mine)
    {
        await Task.Delay(300);
        if (mine != _asked) return;
        var found = await Task.Run(() => Directory.Exists(folder) ? Of(folder) : FileLight.Off);
        if (mine == _asked) Light = found;
    }

    /// <summary>After a run: how many scans the fixes changed, and any that named none.</summary>
    public void Ran(string folder, int fixedScans, int unused)
    {
        _asked++;   // a look still under way is older than this
        Light = Of(folder, (fixedScans, unused));
    }

    internal static FileLight Of(string folder, (int Fixed, int Unused)? ran = null)
    {
        string path = ScanHeaderFixes.DefaultPath(folder), name = ScanHeaderFixes.DefaultFileName;
        var (fixes, problem) = ScanRows.LoadFixes(folder);
        if (fixes is null) return new FileLight(LightState.Problem, $"{name}: can't be read", problem!);
        if (!File.Exists(path))
            return new FileLight(LightState.None, $"{name}: none", $"No header fixes in {folder}, so every scan is read as its header says. Its sub-folders' files aren't used.");
        if (fixes.Fixes.Count == 0)
            return new FileLight(LightState.None, $"{name}: no fixes in it", path + Environment.NewLine + "Every scan is read as its header says.");
        string text = $"{name}: {fixes.Fixes.Count} fix{(fixes.Fixes.Count == 1 ? "" : "es")}";
        if (ran is not { } r) return new FileLight(LightState.Loaded, text, path);
        return r.Unused > 0
            ? new FileLight(LightState.Check, $"{text}, {r.Fixed} scan(s) fixed, {r.Unused} not used", path + Environment.NewLine + "Unpaired says why each wasn't used.")
            : new FileLight(LightState.Loaded, $"{text}, {r.Fixed} scan(s) fixed", path);
    }
}
