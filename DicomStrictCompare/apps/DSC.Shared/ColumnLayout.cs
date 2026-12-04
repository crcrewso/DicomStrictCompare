namespace DSC.Shared;

/// <summary>
/// A results table's columns: their default order, and the order and hidden set a user saved (crcrewso, 2026-12-02: "a
/// column chooser for the results list ... user reorderable"; 2026-12-03: "all results tables should have choosers"). Both
/// windows use the same header names.
/// </summary>
public sealed class ColumnLayout
{
    /// <summary>Doses vs doses Results.</summary>
    public static ColumnLayout Results { get; } = new("Key", new[]
    {
        "Key", "Criterion", "Ambiguous", "Norm. dose", "Edge check", "Checks", "Evaluated", "Failed", "Pass %", "Max γ",
        "Ref. MU", "Eval. MU", "s", "Failure",
    });

    /// <summary>Doses vs scans Pairs.</summary>
    public static ColumnLayout ScanPairs { get; } = new("Row", new[]
    {
        // As Scans vs scans: the beam and the result first, the file names last (UX15 C5).
        "Row", "Energy", "Field", "Curve", "Depth mm", "Scanned", "Detector", "Pass %", "Points", "Max γ", "Outcome", "Header", "Scan", "Dose",
    });

    /// <summary>Scans vs scans Pairs.</summary>
    public static ColumnLayout ScanSetPairs { get; } = new("Row", new[]
    {
        "Row", "Energy", "Field", "Curve", "Depth mm", "Scanned", "Detector", "Pass %", "Points", "Max γ", "Constancy %", "Outcome",
        "Ambiguous", "Header", "Scan A", "Scan B",
    });

    public ColumnLayout(string alwaysShown, IReadOnlyList<string> defaults)
    {
        AlwaysShown = alwaysShown;
        Default = defaults;
    }

    public IReadOnlyList<string> Default { get; }

    /// <summary>Never hidden: without it a row can't be told from another.</summary>
    public string AlwaysShown { get; }

    /// <summary>
    /// Every column in display order: the saved order (names it doesn't know dropped), then any it doesn't name, in their
    /// default order, so a column added later still shows.
    /// </summary>
    public IReadOnlyList<string> Order(IReadOnlyList<string>? saved)
    {
        var order = (saved ?? Array.Empty<string>()).Where(Default.Contains).Distinct().ToList();
        order.AddRange(Default.Where(c => !order.Contains(c)));
        return order;
    }

    public bool Shown(string column, IReadOnlyCollection<string>? hidden) =>
        column == AlwaysShown || hidden is null || !hidden.Contains(column);

    /// <summary>The order to save: null when it's the default, so a later default reaches users who never moved a column.</summary>
    public string[]? OrderToSave(IEnumerable<string> displayed)
    {
        var order = Order(displayed.ToList());
        return order.SequenceEqual(Default) ? null : order.ToArray();
    }

    /// <summary>The hidden set to save: null when none are hidden.</summary>
    public string[]? HiddenToSave(IEnumerable<string> hidden)
    {
        var set = hidden.Where(c => c != AlwaysShown && Default.Contains(c)).Distinct().OrderBy(c => Default.ToList().IndexOf(c)).ToArray();
        return set.Length == 0 ? null : set;
    }

    /// <summary>The hidden set after ticking or unticking one column in the chooser.</summary>
    public string[]? Toggle(IReadOnlyCollection<string>? hidden, string column, bool shown)
    {
        var set = (hidden ?? Array.Empty<string>()).Where(c => c != column).ToList();
        if (!shown) set.Add(column);
        return HiddenToSave(set);
    }
}
