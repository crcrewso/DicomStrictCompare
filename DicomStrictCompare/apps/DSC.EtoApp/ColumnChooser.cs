using DSC.Shared;
using Eto.Forms;

namespace DSC.EtoApp;

/// <summary>
/// A results table's <i>Columns…</i> pop-up and header drag: which columns show and in what order, kept with the settings
/// (crcrewso, 2026-12-02 and 2026-12-03). The window saves on <see cref="Changed"/>.
/// </summary>
internal sealed class ColumnChooser
{
    private readonly GridView _grid;
    private readonly ColumnLayout _layout;
    private readonly Func<GridColumn, string> _name;
    private bool _applying, _loaded;

    public ColumnChooser(GridView grid, ColumnLayout layout, Func<GridColumn, string> name, string tip)
    {
        (_grid, _layout, _name) = (grid, layout, name);
        Button = new Button { Text = "Columns…", ToolTip = tip };
        Button.Click += (_, _) => ShowMenu();
        grid.AllowColumnReordering = true;
        grid.ColumnOrderChanged += (_, _) =>
        {
            if (_applying) return;
            Order = _layout.OrderToSave(_grid.Columns.OrderBy(c => c.DisplayIndex).Select(_name));
            Changed?.Invoke();
        };
        // GTK moves a column only once the grid has set its columns up; until then the layout waits.
        grid.Shown += (_, _) => Ready();
    }

    public Button Button { get; }
    public string[]? Order { get; private set; }
    public string[]? Hidden { get; private set; }

    /// <summary>The user moved, hid or showed a column.</summary>
    public event Action? Changed;

    /// <summary>A saved layout, from the settings file or Reset all settings.</summary>
    public void Load(string[]? order, string[]? hidden)
    {
        (Order, Hidden) = (order, hidden);
        Apply();
    }

    /// <summary>The grid can move columns now (the window or the grid is shown).</summary>
    public void Ready()
    {
        _loaded = true;
        Apply();
    }

    private void Apply()
    {
        if (!_loaded) return;
        _applying = true;
        try
        {
            // Each column in turn, in the saved order, goes to the end. Only rightward moves: Eto's GTK DisplayIndex puts a
            // column after the one at that index, one place off going left and never first, and removing a column fails.
            var byName = _grid.Columns.ToDictionary(_name);
            int last = _grid.Columns.Count - 1;
            foreach (string name in _layout.Order(Order))
                if (byName.TryGetValue(name, out var column)) column.DisplayIndex = last;
            foreach (var column in _grid.Columns) column.Visible = _layout.Shown(_name(column), Hidden);
        }
        finally { _applying = false; }
    }

    /// <summary>The Columns… pop-up (UX21): ticks and a draggable order, applied as they change.</summary>
    private void ShowMenu()
    {
        var list = new ColumnChooserList(_layout, _grid.Columns.OrderBy(c => c.DisplayIndex).Select(_name).ToList(), Hidden);
        list.Changed += () =>
        {
            (Order, Hidden) = (list.OrderToSave, list.HiddenToSave);
            Apply();
            Changed?.Invoke();
        };
        new ColumnChooserDialog(list, "Columns").ShowModal(Button);
    }
}
