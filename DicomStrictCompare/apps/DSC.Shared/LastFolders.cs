using DSC.Shared.ViewModels;

namespace DSC.Shared;

/// <summary>
/// Where each Browse and Save dialog was last used, kept with the settings (crcrewso, 2026-12-30: "each browse or file
/// chooser should first check for the previous value of that chooser, then fall back to the most recent overall").
/// </summary>
public sealed class LastFolders
{
    /// <summary>The entry for the dialog used last, whichever it was.</summary>
    public const string Latest = "Latest";

    private readonly Dictionary<string, string> _places = new();

    /// <summary>
    /// Where <paramref name="chooser"/> opens: beside what its box holds, else where it was last used, else where any dialog
    /// was last used, else beside one of the <paramref name="others"/>. A folder that has gone is passed over.
    /// </summary>
    public Task<string?> StartAsync(string chooser, string? box = null, params string?[] others) =>
        FolderLook.FirstAsync(FolderLook.BrowseWait, new Func<string?>[] { () => MainViewModel.ParentOf(box), () => There(chooser), () => There(Latest) }
            .Concat(others.Select(o => (Func<string?>)(() => MainViewModel.ParentOf(o)))).ToArray());

    private string? There(string chooser) => _places.TryGetValue(chooser, out string? place) && Directory.Exists(place) ? place : null;

    /// <summary>A folder to read: its dialog opens next beside it, where the others are.</summary>
    public async Task<string?> PickAsync(Func<string, string?, Task<string?>> pick, string title, string chooser, string? box, params string?[] others)
    {
        string? picked = await pick(title, await StartAsync(chooser, box, others));
        if (picked is not null) Used(chooser, Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(picked)) ?? picked);
        return picked;
    }

    /// <summary>A folder to save in: its dialog opens next in it.</summary>
    public async Task<string?> PickToSaveAsync(Func<string, string?, Task<string?>> pick, string title, string chooser, params string?[] others)
    {
        string? picked = await pick(title, await StartAsync(chooser, null, others));
        if (picked is not null) Used(chooser, picked);
        return picked;
    }

    public void Used(string chooser, string place) => _places[chooser] = _places[Latest] = place;

    /// <summary>What the settings keep: null when no dialog has been used.</summary>
    public SortedDictionary<string, string>? Kept
    {
        get => _places.Count == 0 ? null : new(_places, StringComparer.Ordinal);
        set
        {
            _places.Clear();
            foreach (var (chooser, place) in value ?? new()) if (!string.IsNullOrWhiteSpace(place)) _places[chooser] = place;
        }
    }
}
