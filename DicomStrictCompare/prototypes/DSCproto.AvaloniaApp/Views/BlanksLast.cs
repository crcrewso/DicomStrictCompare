using System.Collections;
using System.ComponentModel;
using Avalonia.Controls;

namespace DSCproto.AvaloniaApp.Views;

/// <summary>
/// Sorting with blank cells last both ways, as the Eto table does (crcrewso, 2026-11-30: "Always last"). The grid
/// sorts descending by reversing a column's comparer, so the comparer has to know the direction: the grid's Sorting
/// event picks it here and the column is sorted that way.
/// </summary>
internal static class BlanksLast
{
    public static void Attach(DataGrid grid)
    {
        foreach (var column in grid.Columns)
            if (SortPath(column) is { } path) column.CustomSortComparer = new RowComparer(path);
        DataGridColumn? sorted = null;
        var direction = ListSortDirection.Ascending;
        bool ours = false;   // the next Sorting is the one Sort() below posts, so it goes ahead
        grid.Sorting += (_, e) =>
        {
            if (ours) { ours = false; return; }
            if (e.Column.CustomSortComparer is not RowComparer comparer) return;
            e.Handled = true;
            direction = e.Column == sorted && direction == ListSortDirection.Ascending
                ? ListSortDirection.Descending : ListSortDirection.Ascending;
            sorted = e.Column;
            comparer.Descending = direction == ListSortDirection.Descending;
            ours = true;
            e.Column.Sort(direction);
        };
    }

    /// <summary>The column's sort member, else its binding's path ("Criterion.Label").</summary>
    private static string? SortPath(DataGridColumn column)
    {
        if (!string.IsNullOrEmpty(column.SortMemberPath)) return column.SortMemberPath;
        if (column is not DataGridBoundColumn { Binding: { } binding }) return null;
        string? path = binding.GetType().GetProperty("Path")?.GetValue(binding)?.ToString();
        return string.IsNullOrWhiteSpace(path) || path == "." ? null : path;
    }

    private sealed class RowComparer(string path) : IComparer
    {
        private readonly string[] _parts = path.Split('.');

        public bool Descending { get; set; }

        public int Compare(object? x, object? y)
        {
            object? a = Key(x), b = Key(y);
            if (a is null && b is null) return 0;
            // A descending sort reverses this, so a blank is the largest ascending and the smallest descending.
            if (a is null) return Descending ? -1 : 1;
            if (b is null) return Descending ? 1 : -1;
            return a is string s && b is string t ? string.Compare(s, t, StringComparison.CurrentCulture) : Comparer.Default.Compare(a, b);
        }

        private object? Key(object? row)
        {
            object? value = row;
            foreach (var part in _parts) value = value?.GetType().GetProperty(part)?.GetValue(value);
            return value is string { Length: 0 } ? null : value;
        }
    }
}
