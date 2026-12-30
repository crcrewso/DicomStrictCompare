using DSC.Library.Checks;

namespace DSC.Shared;

/// <summary>
/// A kind of flag a table's row can carry, and its colour (crcrewso, 2026-12-30: "some flags should be different colors, with
/// overlapping banding for multiple flags"). A colour means the same on every tab. Red and green stay free for fail and pass,
/// and the row's own columns name each flag, so none rests on colour alone.
/// </summary>
/// <param name="Color">#AARRGGBB, pale enough for the text over it in the light and dark themes.</param>
public sealed record RowFlag(string Name, string Color, string Meaning)
{
    public static RowFlag Grid { get; } = new("Grid", "#6EFFD678", "The two dose grids' spacing is 1.5x apart or more on an axis.");
    public static RowFlag Header { get; } = new("Header", "#6EFFD678", "A scan's own curve disagrees with its file's header.");
    public static RowFlag Outdated { get; } = new("Outdated", "#5A5AA0FF", "A scan was measured again later, or is a second copy.");
    public static RowFlag Beam { get; } = new("Beam", "#5AC878FF", "A beam setting differs between the two plans: MU, energy, jaws, MLC, angles and so on.");
    public static RowFlag DoseType { get; } = new("Dose type", "#5A28C8B4", "The two doses' units, type or summation differ.");

    private static readonly HashSet<string> DoseTypeChecks = new() { "dose units", "dose type", "dose summation" };

    /// <summary>The kinds among a dose pair's flagged checks.</summary>
    public static IReadOnlyList<RowFlag> Of(HeaderCheckResult? checks) => checks is null ? Array.Empty<RowFlag>()
        : checks.FlaggedChecks.Select(c => c == "grid" ? Grid : DoseTypeChecks.Contains(c) ? DoseType : Beam).Distinct()
            .OrderBy(f => f == Grid ? 0 : f == Beam ? 1 : 2).ToArray();

    /// <summary>The key beside a table: each kind its rows carry, and on how many.</summary>
    public static IReadOnlyList<RowFlagCount> Key(IEnumerable<IReadOnlyList<RowFlag>> rows) =>
        rows.SelectMany(f => f).GroupBy(f => f).OrderBy(g => g.Key.Name, StringComparer.Ordinal).Select(g => new RowFlagCount(g.Key, g.Count())).ToArray();
}

/// <summary>One entry of a table's colour key: "Outdated 12".</summary>
public sealed record RowFlagCount(RowFlag Flag, int Rows)
{
    public string Color => Flag.Color;
    public string Text => $"{Flag.Name} {Rows}";
    public string Hover => Flag.Meaning + (Rows == 1 ? " 1 listed row." : $" {Rows} listed rows.");
}
