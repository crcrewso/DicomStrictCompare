using Avalonia.Controls;
using DSC.Shared;
using DSC.Shared.ViewModels;

namespace DSC.AvaloniaApp.Views;

/// <summary>
/// A results table's <i>Columns…</i> button and header drag: which columns show and in what order, kept in two of the
/// window's settings (crcrewso, 2026-12-02 and 2026-12-03).
/// </summary>
internal sealed class ColumnChooser
{
    private readonly DataGrid _grid;
    private readonly Button _button;
    private readonly ColumnLayout _layout;
    private readonly string _orderName, _hiddenName;
    private readonly Func<MainViewModel, string[]?> _order, _hidden;
    private readonly Action<MainViewModel, string[]?> _setOrder, _setHidden;
    private readonly Func<MainViewModel?> _vm;
    private bool _applying;

    public ColumnChooser(DataGrid grid, Button button, ColumnLayout layout, Func<MainViewModel?> vm,
        string orderName, Func<MainViewModel, string[]?> order, Action<MainViewModel, string[]?> setOrder,
        string hiddenName, Func<MainViewModel, string[]?> hidden, Action<MainViewModel, string[]?> setHidden)
    {
        (_grid, _button, _layout, _vm) = (grid, button, layout, vm);
        (_orderName, _order, _setOrder, _hiddenName, _hidden, _setHidden) = (orderName, order, setOrder, hiddenName, hidden, setHidden);
        grid.CanUserReorderColumns = true;
        grid.ColumnReordered += (_, _) =>
        {
            if (_vm() is { } m && !_applying) _setOrder(m, _layout.OrderToSave(_grid.Columns.OrderBy(c => c.DisplayIndex).Select(HeaderOf)));
        };
        button.Click += (_, _) => ShowMenu();
    }

    public static string HeaderOf(DataGridColumn column) => column.Header is TextBlock { Text: { } t } ? t : column.Header?.ToString() ?? "";

    /// <summary>Whether a changed view-model property is one of this table's two.</summary>
    public bool Follows(string? property) => property == _orderName || property == _hiddenName;

    /// <summary>The saved order and hidden columns onto the grid; also after Reset all settings.</summary>
    public void Apply()
    {
        if (_vm() is not { } vm) return;
        _applying = true;
        try
        {
            var byHeader = _grid.Columns.ToDictionary(HeaderOf);
            int index = 0;
            foreach (string name in _layout.Order(_order(vm)))
                if (byHeader.TryGetValue(name, out var column)) column.DisplayIndex = index++;
            foreach (var column in _grid.Columns) column.IsVisible = _layout.Shown(HeaderOf(column), _hidden(vm));
        }
        finally { _applying = false; }
    }

    /// <summary>A tick per column, in the order shown, and the defaults back.</summary>
    private void ShowMenu()
    {
        if (_vm() is not { } vm) return;
        var menu = new MenuFlyout();
        foreach (var column in _grid.Columns.OrderBy(c => c.DisplayIndex))
        {
            string name = HeaderOf(column);
            bool always = name == _layout.AlwaysShown;
            var item = new MenuItem
            {
                Header = always ? name + " (always shown)" : name, ToggleType = MenuItemToggleType.CheckBox, IsChecked = column.IsVisible,
                IsEnabled = !always, StaysOpenOnClick = true,
            };
            item.Click += (_, _) => _setHidden(vm, _layout.Toggle(_hidden(vm), name, item.IsChecked));
            menu.Items.Add(item);
        }
        menu.Items.Add(new Separator());
        var reset = new MenuItem { Header = "Default columns" };
        reset.Click += (_, _) => { _setOrder(vm, null); _setHidden(vm, null); };
        menu.Items.Add(reset);
        menu.ShowAt(_button);
    }
}
