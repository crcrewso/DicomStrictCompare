using Eto.Drawing;
using Eto.Forms;

namespace DSC.EtoApp;

/// <summary>
/// Groups of controls laid left to right, wrapping onto another line when the panel is too narrow, as Avalonia's
/// WrapPanel does (UX15 S4: at the 900 px minimum the scans tabs' criterion and filter rows ran past the window). A group
/// (a caption and its box) never splits. Groups after a null one sit at the right of the last line.
/// </summary>
internal sealed class WrapRow : Panel
{
    private readonly IReadOnlyList<Control[]?> _groups;
    private readonly int _spacing;
    private int[]? _breaks;
    private bool _queued;

    public WrapRow(int spacing, params Control[]?[] groups)
    {
        (_groups, _spacing) = (groups, spacing);
        SizeChanged += (_, _) => Queue();
        LoadComplete += (_, _) => Arrange(force: true);
    }

    private void Queue()
    {
        if (_queued) return;
        _queued = true;
        Application.Instance.AsyncInvoke(() => { _queued = false; Arrange(force: false); });
    }

    private float WidthOf(Control[] group) =>
        group.Sum(c => c.GetPreferredSize(SizeF.PositiveInfinity).Width) + _spacing * (group.Length - 1);

    /// <summary>Where each line starts: index of its first group.</summary>
    private int[] Breaks(float available)
    {
        var starts = new List<int> { 0 };
        float used = 0;
        for (int i = 0; i < _groups.Count; i++)
        {
            if (_groups[i] is not { } g) continue;
            float w = WidthOf(g);
            if (used > 0 && used + _spacing + w > available) { starts.Add(i); used = 0; }
            used += (used > 0 ? _spacing : 0) + w;
        }
        return starts.ToArray();
    }

    private void Arrange(bool force)
    {
        float available = Width > 0 ? Width : float.PositiveInfinity;
        var breaks = Breaks(available);
        if (!force && _breaks is not null && breaks.SequenceEqual(_breaks)) return;
        _breaks = breaks;
        // Take every control out of the old lines before putting it in a new one: a control has one parent.
        if (Content is StackLayout old)
            foreach (var line in old.Items.Select(i => i.Control).OfType<TableLayout>())
                foreach (var row in line.Rows) foreach (var cell in row.Cells) cell.Control = null;
        Content = null;
        var lines = new StackLayout { Orientation = Orientation.Vertical, Spacing = 6, HorizontalContentAlignment = HorizontalAlignment.Stretch };
        for (int b = 0; b < breaks.Length; b++)
        {
            int end = b + 1 < breaks.Length ? breaks[b + 1] : _groups.Count;
            var cells = new List<TableCell>();
            for (int i = breaks[b]; i < end; i++)
            {
                if (_groups[i] is { } g) cells.AddRange(g.Select(c => new TableCell(c)));
                else cells.Add(new TableCell(null, true));   // the stretch
            }
            if (!_groups.Skip(breaks[b]).Take(end - breaks[b]).Any(g => g is null)) cells.Add(new TableCell(null, true));
            lines.Items.Add(new TableLayout(new TableRow(cells)) { Spacing = new Size(_spacing, 0) });
        }
        Content = lines;
    }
}
