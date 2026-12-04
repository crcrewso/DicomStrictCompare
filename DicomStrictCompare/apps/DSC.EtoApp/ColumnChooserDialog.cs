using DSC.Shared;
using Eto.Drawing;
using Eto.Forms;

namespace DSC.EtoApp;

/// <summary>
/// The Columns… pop-up in Eto's idiom (UX21, crcrewso 2026-12-04), as the Avalonia window's: a tick per column in display
/// order, dragged by its ≡ or moved with ↑ and ↓, applied at once. The rows are fixed slots showing whichever column is
/// at that place, so the handle that took the mouse keeps it while the list reorders.
/// </summary>
internal sealed class ColumnChooserDialog : Dialog
{
    private const int RowHeight = 30;
    private readonly ColumnChooserList _list;
    private readonly List<(Panel Row, CheckBox Box)> _slots = new();
    private readonly StackLayout _rows = new() { Spacing = 0, HorizontalContentAlignment = HorizontalAlignment.Stretch };
    private string? _dragging;
    private bool _showing;

    public ColumnChooserDialog(ColumnChooserList list, string title)
    {
        _list = list;
        Title = title;
        Resizable = true;
        MinimumSize = new Size(320, 200);
        Width = 420;

        for (int i = 0; i < list.Order.Count; i++)
        {
            int slot = i;
            var handle = new Label
            {
                Text = "≡", Width = 24, TextAlignment = TextAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
                Cursor = Cursors.SizeBottom, ToolTip = "Drag to move this column",
            };
            var box = new CheckBox();
            box.CheckedChanged += (_, _) => { if (!_showing) _list.SetShown(_list.Order[slot], box.Checked == true); };
            var up = new Button { Text = "↑", Width = 30, ToolTip = "Move up" };
            up.Click += (_, _) => { _list.Move(_list.Order[slot], slot - 1); Show(); };
            var down = new Button { Text = "↓", Width = 30, ToolTip = "Move down" };
            down.Click += (_, _) => { _list.Move(_list.Order[slot], slot + 1); Show(); };
            handle.MouseDown += (_, e) =>
            {
                _dragging = _list.Order[slot];
                handle.CaptureMouse();
                Show();
                e.Handled = true;
            };
            handle.MouseMove += (_, e) =>
            {
                if (_dragging is null) return;
                // From the handle's own coordinates to the list's: each slot is one row high.
                float y = _rows.PointFromScreen(handle.PointToScreen(e.Location)).Y;
                if (_list.Move(_dragging, (int)Math.Floor(y / RowHeight))) Show();
            };
            handle.MouseUp += (_, _) => { _dragging = null; handle.ReleaseMouseCapture(); Show(); };
            var row = new Panel
            {
                Height = RowHeight,
                Content = new TableLayout(new TableRow(handle, new TableCell(box, true), up, down)) { Spacing = new Size(4, 0) },
            };
            _slots.Add((row, box));
            _rows.Items.Add(row);
        }

        var reset = new Button { Text = "Default columns" };
        reset.Click += (_, _) => { _list.Reset(); Show(); };
        var close = new Button { Text = "Close" };
        close.Click += (_, _) => Close();
        DefaultButton = close;
        AbortButton = close;
        Content = new DynamicLayout(
            new Label { Text = HelpText.ColumnChooserIntro, Wrap = WrapMode.Word, TextColor = Colors.Gray },
            new Scrollable { Content = _rows, Height = Math.Min(600, RowHeight * list.Order.Count + 8), Border = BorderType.None },
            new TableLayout(new TableRow(reset, null, close)))
        { Padding = new Padding(10), DefaultSpacing = new Size(6, 8) };
        Show();
    }

    /// <summary>Each slot shows the column now at its place; the one being dragged is highlighted.</summary>
    private void Show()
    {
        _showing = true;
        try
        {
            for (int i = 0; i < _slots.Count; i++)
            {
                string column = _list.Order[i];
                var (row, box) = _slots[i];
                box.Text = _list.Label(column);
                box.Checked = _list.Shown(column);
                box.Enabled = !_list.IsAlwaysShown(column);
                row.BackgroundColor = column == _dragging ? Color.FromArgb(0x80, 0x80, 0xC0, 0x40) : Colors.Transparent;
            }
        }
        finally { _showing = false; }
    }
}
