using DSC.Shared.Graphs;
using Eto.Forms;

namespace DSC.EtoApp;

/// <summary>
/// A header click sorts a table by that column and a second click reverses it, numbers within text as numbers
/// (<see cref="ScanRows.NaturalKey"/>: crcrewso, 2026-12-02, "field size sorts as if there were leading zeros"). Eto 2.13
/// has no sort arrow, so the header text carries one, as the results table's does.
/// </summary>
internal sealed class GridSorter<T> where T : class
{
    private readonly Dictionary<GridColumn, (string Header, Func<T, string> Text)> _columns = new();
    private GridColumn? _column;
    private bool _descending;

    /// <summary>The sort changed: the page shows its rows again through <see cref="Apply"/>.</summary>
    public event Action? Changed;

    public GridSorter(GridView grid)
    {
        ArgumentNullException.ThrowIfNull(grid);
        grid.ColumnHeaderClick += (_, e) =>
        {
            if (!_columns.ContainsKey(e.Column)) return;
            _descending = e.Column == _column && !_descending;
            _column = e.Column;
            foreach (var (column, (header, _)) in _columns)
                column.HeaderText = column == _column ? header + (_descending ? " ▼" : " ▲") : header;
            Changed?.Invoke();
        };
    }

    /// <summary>A column's own header, without the sort arrow.</summary>
    public string HeaderOf(GridColumn column) => _columns.TryGetValue(column, out var c) ? c.Header : column.HeaderText ?? "";

    /// <summary>Makes a column sortable by its text.</summary>
    public GridColumn Add(GridColumn column, Func<T, string> text)
    {
        column.Sortable = true;
        _columns[column] = (column.HeaderText, text);
        return column;
    }

    /// <summary>The rows in the chosen order, or as given before any header is clicked.</summary>
    public List<T> Apply(IEnumerable<T> rows)
    {
        if (_column is null || !_columns.TryGetValue(_column, out var sort)) return rows.ToList();
        Func<T, string> key = r => ScanRows.NaturalKey(sort.Text(r));
        return (_descending ? rows.OrderByDescending(key, StringComparer.OrdinalIgnoreCase) : rows.OrderBy(key, StringComparer.OrdinalIgnoreCase)).ToList();
    }
}
