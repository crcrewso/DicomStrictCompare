using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using DSC.Shared;

namespace DSC.AvaloniaApp.Views;

/// <summary>
/// The Columns… pop-up (UX21, crcrewso 2026-12-04): a tick per column, in display order, dragged by its ≡ to move it,
/// or moved with ↑ and ↓. Changes apply at once. The rows are fixed slots that show whichever column is at that place,
/// so a drag keeps its pointer while the list reorders under it.
/// </summary>
internal sealed class ColumnChooserWindow : Window
{
    private const double RowHeight = 30;
    private readonly ColumnChooserList _list;
    private readonly List<(Border Row, CheckBox Box)> _slots = new();
    private readonly StackPanel _rows = new();
    private string? _dragging;
    private bool _showing;

    public ColumnChooserWindow(ColumnChooserList list, string title)
    {
        _list = list;
        Title = title;
        Width = 340;
        SizeToContent = SizeToContent.Height;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        for (int i = 0; i < list.Order.Count; i++)
        {
            int slot = i;
            var handle = new TextBlock
            {
                Text = "≡", FontSize = 18, Width = 24, VerticalAlignment = VerticalAlignment.Center, TextAlignment = TextAlignment.Center,
                Cursor = new Cursor(StandardCursorType.SizeNorthSouth), Background = Brushes.Transparent,
                [ToolTip.TipProperty] = "Drag to move this column",
            };
            var box = new CheckBox { VerticalAlignment = VerticalAlignment.Center };
            box.IsCheckedChanged += (_, _) => { if (!_showing) _list.SetShown(_list.Order[slot], box.IsChecked == true); };
            var up = new Button { Content = "↑", Padding = new Thickness(6, 0), [ToolTip.TipProperty] = "Move up" };
            up.Click += (_, _) => { _list.Move(_list.Order[slot], slot - 1); Show(); };
            var down = new Button { Content = "↓", Padding = new Thickness(6, 0), [ToolTip.TipProperty] = "Move down" };
            down.Click += (_, _) => { _list.Move(_list.Order[slot], slot + 1); Show(); };
            var line = new DockPanel { LastChildFill = true };
            DockPanel.SetDock(handle, Dock.Left);
            var arrows = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 2 };
            arrows.Children.Add(up);
            arrows.Children.Add(down);
            DockPanel.SetDock(arrows, Dock.Right);
            line.Children.Add(handle);
            line.Children.Add(arrows);
            line.Children.Add(box);
            var row = new Border { Height = RowHeight, Child = line, CornerRadius = new CornerRadius(3) };
            handle.PointerPressed += (_, e) =>
            {
                _dragging = _list.Order[slot];
                e.Pointer.Capture(handle);
                Show();
                e.Handled = true;
            };
            handle.PointerMoved += (_, e) =>
            {
                if (_dragging is null) return;
                int to = (int)Math.Floor(e.GetPosition(_rows).Y / RowHeight);
                if (_list.Move(_dragging, to)) Show();
            };
            handle.PointerReleased += (_, e) => { _dragging = null; e.Pointer.Capture(null); Show(); };
            handle.PointerCaptureLost += (_, _) => { _dragging = null; Show(); };
            _slots.Add((row, box));
            _rows.Children.Add(row);
        }

        var reset = new Button { Content = "Default columns" };
        reset.Click += (_, _) => { _list.Reset(); Show(); };
        var close = new Button { Content = "Close", IsDefault = true, IsCancel = true, MinWidth = 80 };
        close.Click += (_, _) => Close();
        var buttons = new DockPanel { LastChildFill = false };
        DockPanel.SetDock(reset, Dock.Left);
        DockPanel.SetDock(close, Dock.Right);
        buttons.Children.Add(reset);
        buttons.Children.Add(close);

        var body = new StackPanel { Margin = new Thickness(12), Spacing = 10 };
        body.Children.Add(new TextBlock { Text = HelpText.ColumnChooserIntro, TextWrapping = TextWrapping.Wrap, Opacity = 0.8 });
        body.Children.Add(new ScrollViewer { Content = _rows, MaxHeight = 600 });
        body.Children.Add(buttons);
        Content = body;
        Show();
    }

    /// <summary>Each slot shows the column now at its place; the one being dragged is highlighted.</summary>
    private new void Show()
    {
        _showing = true;
        try
        {
            for (int i = 0; i < _slots.Count; i++)
            {
                string column = _list.Order[i];
                var (row, box) = _slots[i];
                box.Content = _list.Label(column);
                box.IsChecked = _list.Shown(column);
                box.IsEnabled = !_list.IsAlwaysShown(column);
                row.Background = column == _dragging ? new SolidColorBrush(Color.FromArgb(0x40, 0x80, 0x80, 0xC0)) : Brushes.Transparent;
            }
        }
        finally { _showing = false; }
    }
}
