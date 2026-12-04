using System.Globalization;
using DSC.Library.Profiles;
using DSC.Plots;
using DSC.Shared.Graphs;
using DSC.Shared.ViewModels;
using Eto.Drawing;
using Eto.Forms;
using ScottPlot;
using Label = Eto.Forms.Label;   // ScottPlot has types of these names too
using Orientation = Eto.Forms.Orientation;
using VerticalAlignment = Eto.Forms.VerticalAlignment;

namespace DSC.EtoApp;

/// <summary>
/// The Scans vs scans tab, Eto style (crcrewso, 2026-11-30): the shared <see cref="ScanSetViewModel"/>, as the Avalonia
/// window uses, with the controls kept in step by hand on the UI thread. A box being typed in is never written to.
/// </summary>
public sealed class ScanSetPage : Panel
{
    private readonly ScanSetViewModel _vm;
    private readonly TextBox _folderA = new() { ToolTip = DSC.Shared.HelpText.ScanSetFolderA, PlaceholderText = "Folder of PTW mcc files, the reference by default" };
    private readonly TextBox _folderB = new() { ToolTip = DSC.Shared.HelpText.ScanSetFolderB, PlaceholderText = "Folder of PTW mcc files" };
    private readonly TextBox _aliasA = new() { Width = 120, ToolTip = DSC.Shared.HelpText.ScanSetAliasA };
    private readonly TextBox _aliasB = new() { Width = 120, ToolTip = DSC.Shared.HelpText.ScanSetAliasB };
    private readonly TextBox _exclude = new() { PlaceholderText = "regex, for example ^zz", ToolTip = DSC.Shared.HelpText.ScanSetExclude };
    private readonly TextBox _dosePercent = new() { ToolTip = DSC.Shared.HelpText.ScanDose, Width = 50 };
    private readonly TextBox _distanceMm = new() { Width = 50, ToolTip = DSC.Shared.HelpText.ScanDistance };
    private readonly DropDown _test = new() { ToolTip = DSC.Shared.HelpText.ScanTest };
    private readonly DropDown _reference = new() { ToolTip = DSC.Shared.HelpText.ScanSetReference };
    private readonly CheckBox _local = new() { ToolTip = DSC.Shared.HelpText.ScanLocal, Text = "Local" };
    private readonly TextBox _cutoff = new() { ToolTip = DSC.Shared.HelpText.ScanCutoff, Width = 50 };
    private readonly TextBox _passRate = new() { Width = 50, ToolTip = DSC.Shared.HelpText.PassRateSetting };
    private readonly CheckBox _depthShift = new() { Text = "Depth shift", ToolTip = DSC.Shared.HelpText.ScanSetDepthShift };
    private readonly Button _run = new() { Text = "Run" };
    private readonly Button _cancel = new() { Text = "Cancel" };
    private readonly Button _clear = new() { Text = "Clear", Enabled = false, ToolTip = DSC.Shared.HelpText.ClearScanResults };
    private readonly ProgressBar _busy = new() { Indeterminate = true, Visible = false, Width = 120 };
    private readonly CheckListButton _energy;
    private readonly CheckListButton _field;
    private readonly CheckListButton _chamber;
    private readonly DropDown _curve = new() { ToolTip = DSC.Shared.HelpText.ScanCurveFilter };
    private readonly DropDown _show = new() { ToolTip = DSC.Shared.HelpText.ScanShow };
    private readonly TextBox _find = new() { ToolTip = DSC.Shared.HelpText.ScanFind, PlaceholderText = "e.g. 10FFF 6x6", Width = 200 };
    private readonly Label _listed = new() { VerticalAlignment = VerticalAlignment.Center };
    /// <summary>The table beside or above the figure, chosen in either scans tab (crcrewso, 2026-12-03, UX17).</summary>
    private readonly DropDown _tableChoice = new() { ToolTip = DSC.Shared.HelpText.ScansLayout, Items = { "Beside", "Above" }, SelectedIndex = 0 };
    private bool _settingLayout;

    /// <summary>The user chose Beside (false) or Above (true); the window sets both tabs and saves it.</summary>
    public event Action<bool>? LayoutChosen;

    /// <summary>The Pairs table's column chooser (UX18); the window loads and saves its layout.</summary>
    internal ColumnChooser Columns { get; private set; } = null!;
    private readonly GridView _grid = new() { AllowMultipleSelection = false };
    private readonly ListBox _unpaired = new() { ToolTip = DSC.Shared.HelpText.Unpaired };
    private readonly ScottPlot.Eto.EtoPlot _plot = new();
    private readonly DropDown _format = new() { ToolTip = DSC.Shared.HelpText.PlotFormat };
    private readonly Button _savePlot = new() { Text = "Save plot" };
    private readonly Button _saveListed = new() { Text = "Save plots of listed pairs" };
    private readonly Button _fixA = new() { Text = "Fix set A's scan header...", Enabled = false, ToolTip = DSC.Shared.HelpText.FixHeaderA };
    private readonly Button _fixB = new() { Text = "Fix set B's scan header...", Enabled = false, ToolTip = DSC.Shared.HelpText.FixHeaderB };
    private readonly DropDown _exportPlots = new() { ToolTip = DSC.Shared.HelpText.ExportPlots };
    private readonly Button _export = new() { ToolTip = DSC.Shared.HelpText.ExportScanSets, Text = "Export results (CSV)" };
    private readonly Label _status = new() { Wrap = WrapMode.Word };
    private readonly Label _details = new() { Wrap = WrapMode.Word, Font = SystemFonts.Default(8) };

    public ScanSetPage(Func<string, string?, string?> pickFolder)
    {
        _vm = new ScanSetViewModel((title, start) => Task.FromResult(pickFolder(title, start)));
        _energy = new CheckListButton(_vm.EnergyFilter) { ToolTip = DSC.Shared.HelpText.ScanEnergyFilter, Enabled = false };
        _field = new CheckListButton(_vm.FieldFilter) { ToolTip = DSC.Shared.HelpText.ScanFieldFilter, Enabled = false };
        _chamber = new CheckListButton(_vm.ChamberFilter) { ToolTip = DSC.Shared.HelpText.ScanSetChamberFilter, Enabled = false };
        foreach (var t in _vm.Tests) _test.Items.Add(t.ToString());
        foreach (var r in _vm.References) _reference.Items.Add(r);
        foreach (var s in _vm.Shows) _show.Items.Add(s);
        foreach (var f in _vm.PlotFormats) _format.Items.Add(f);
        foreach (var p in _vm.PlotSelections) _exportPlots.Items.Add(p.ToString());

        // Controls to view model, on edit.
        _folderA.TextChanged += (_, _) => _vm.FolderA = _folderA.Text;
        _folderB.TextChanged += (_, _) => _vm.FolderB = _folderB.Text;
        _aliasA.TextChanged += (_, _) => _vm.AliasA = _aliasA.Text;
        _aliasB.TextChanged += (_, _) => _vm.AliasB = _aliasB.Text;
        _exclude.TextChanged += (_, _) => _vm.ExcludeFolders = _exclude.Text;
        _dosePercent.TextChanged += (_, _) => { if (Number(_dosePercent) is { } v) _vm.DosePercent = v; };
        _distanceMm.TextChanged += (_, _) => { if (Number(_distanceMm) is { } v) _vm.DistanceMm = v; };
        _cutoff.TextChanged += (_, _) => { if (Number(_cutoff) is { } v) _vm.CutoffPercent = v; };
        _passRate.TextChanged += (_, _) => { if (Number(_passRate) is { } v) _vm.PassRatePercent = v; };
        _test.SelectedIndexChanged += (_, _) => { if (_test.SelectedIndex >= 0) _vm.Test = _vm.Tests[_test.SelectedIndex]; };
        _reference.SelectedIndexChanged += (_, _) => { if (_reference.SelectedIndex >= 0) _vm.Reference = _vm.References[_reference.SelectedIndex]; };
        _local.CheckedChanged += (_, _) => _vm.Local = _local.Checked == true;
        _depthShift.CheckedChanged += (_, _) => _vm.DepthShift = _depthShift.Checked == true;
        _curve.SelectedIndexChanged += (_, _) => { if (_curve.SelectedIndex >= 0 && _curve.SelectedIndex < _vm.Curves.Count) _vm.SelectedCurve = _vm.Curves[_curve.SelectedIndex]; };
        _show.SelectedIndexChanged += (_, _) => { if (_show.SelectedIndex >= 0) _vm.Show = _vm.Shows[_show.SelectedIndex]; };
        _find.TextChanged += (_, _) => _vm.Find = _find.Text;
        // The Settings tab's profile metrics: the figure's box follows at once.
        // The page lives as long as the window, so the handler is never removed (WPF unloads a hidden tab).
        ProfileMetricChoice.Changed += () => Application.Instance.AsyncInvoke(DrawPlot);
        _tableChoice.SelectedIndexChanged += (_, _) => { if (!_settingLayout) LayoutChosen?.Invoke(_tableChoice.SelectedIndex == 1); };
        _format.SelectedIndexChanged += (_, _) => { if (_format.SelectedIndex >= 0) _vm.PlotFormat = _vm.PlotFormats[_format.SelectedIndex]; };
        _exportPlots.SelectedIndexChanged += (_, _) => { if (_exportPlots.SelectedIndex >= 0) _vm.ExportPlots = _vm.PlotSelections[_exportPlots.SelectedIndex]; };
        _grid.SelectionChanged += (_, _) => { if (!_refreshing && _grid.SelectedItem is ScanSetRow row && !ReferenceEquals(row, _vm.SelectedRow)) _vm.SelectedRow = row; };

        // Commands.
        _run.Click += (_, _) => _vm.RunCommand.Execute(null);
        _cancel.Click += (_, _) => _vm.CancelCommand.Execute(null);
        _clear.Click += (_, _) => _vm.ClearCommand.Execute(null);
        _savePlot.Click += (_, _) => _vm.SavePlotCommand.Execute(null);
        _saveListed.Click += (_, _) => _vm.SaveListedPlotsCommand.Execute(null);
        // The header-fix form, for either set's scan (crcrewso, 2026-12-01); the view model saves the answer.
        _vm.EditHeaderFix = form => Task.FromResult(new HeaderFixDialog(form).ShowModal(this));
        _fixA.Click += (_, _) => { if (_vm.FixHeaderACommand.CanExecute(null)) _vm.FixHeaderACommand.Execute(null); };
        _fixB.Click += (_, _) => { if (_vm.FixHeaderBCommand.CanExecute(null)) _vm.FixHeaderBCommand.Execute(null); };
        GridCopy.Attach(_grid, item =>
        {
            if (item is not ScanSetRow row) return Array.Empty<MenuItem>();
            var fixA = new ButtonMenuItem { Text = "Fix set A's scan header..." };
            fixA.Click += (_, _) => { if (_vm.FixHeaderACommand.CanExecute(row)) _vm.FixHeaderACommand.Execute(row); };
            var fixB = new ButtonMenuItem { Text = "Fix set B's scan header..." };
            fixB.Click += (_, _) => { if (_vm.FixHeaderBCommand.CanExecute(row)) _vm.FixHeaderBCommand.Execute(row); };
            return new MenuItem[] { new SeparatorMenuItem(), fixA, fixB };
        });
        _export.Click += (_, _) => _vm.ExportCommand.Execute(null);

        // The wheel zooms the position axis only, about the cursor, and each plot's height follows the data in view; a
        // double click shows the whole scan (crcrewso, 2026-11-30). ScottPlot's own handling is off.
        _plot.UserInputProcessor.Disable();
        _plot.MouseWheel += (_, e) =>
        {
            if (_vm.SelectedResult is not { } result) return;
            var pixel = new ScottPlot.Pixel(e.Location.X * _plot.DisplayScale, e.Location.Y * _plot.DisplayScale);
            var plot = _plot.Multiplot.GetPlotAtPixel(pixel) ?? _plot.Multiplot.GetPlot(0);
            ProfilePlot.ZoomX(_plot.Multiplot, result, plot.GetCoordinates(pixel).X, e.Delta.Height > 0 ? 0.8 : 1.25);
            _plot.Refresh();
            e.Handled = true;
        };
        _plot.MouseDoubleClick += (_, e) =>
        {
            if (_vm.SelectedResult is not { } result) return;
            ProfilePlot.ResetZoom(_plot.Multiplot, result);
            _plot.Refresh();
            e.Handled = true;
        };

        // View model to controls, now and on every change.
        _vm.PropertyChanged += (_, e) => Application.Instance.AsyncInvoke(() => Refresh(e.PropertyName));
        BuildGrid();
        Content = Layout(BrowseButton("Set A: a folder of PTW mcc scans", _vm.BrowseACommand), BrowseButton("Set B: a folder of PTW mcc scans", _vm.BrowseBCommand));
        Refresh(null);
    }

    private static Button BrowseButton(string tip, System.Windows.Input.ICommand command)
    {
        var b = new Button { Text = "Browse", ToolTip = tip };
        b.Click += (_, _) => command.Execute(null);
        return b;
    }

    private Control Layout(Button browseA, Button browseB)
    {
        var layout = new DynamicLayout { DefaultSpacing = new Size(8, 6), Padding = new Padding(6, 12, 6, 12) };
        layout.BeginVertical();
        void FolderRow(string caption, TextBox folder, Button? browse, string nameCaption, Control? name)
        {
            layout.BeginHorizontal();
            layout.Add(Caption(caption, 80));
            layout.Add(folder, xscale: true);
            if (browse is not null) layout.Add(browse);
            layout.Add(Caption(nameCaption));
            layout.Add(name);
            layout.EndHorizontal();
        }
        FolderRow("Set A", _folderA, browseA, "Name", _aliasA);
        FolderRow("Set B", _folderB, browseB, "Name", _aliasB);
        FolderRow("Skip folders", _exclude, null, "", null);
        layout.EndVertical();
        layout.BeginVertical();
        layout.AddRow(new Label { Text = "Criterion", Font = SystemFonts.Bold(), VerticalAlignment = VerticalAlignment.Center },
            Caption("Dose %"), _dosePercent, Caption("Distance mm"), _distanceMm, Caption("Test"), _test, Caption("Reference set"), _reference,
            _local, Caption("Cutoff %"), _cutoff, Caption("Pass rate %"), _passRate, _depthShift, _run, _cancel, _clear, _busy, null);
        layout.EndVertical();
        layout.BeginVertical();
        layout.AddRow(Caption("Energy"), _energy, Caption("Field"), _field, Caption("Chamber"), _chamber, Caption("Curve"), _curve, Caption("Show"), _show, Caption("Find"), _find, _listed, null, Caption("Table"), _tableChoice, Columns.Button);
        layout.EndVertical();

        var tables = new TabControl();
        tables.Pages.Add(new TabPage(_grid) { Text = "Pairs" });
        tables.Pages.Add(new TabPage(_unpaired) { Text = "Unpaired" });
        layout.BeginVertical(yscale: true);
        layout.Add(_split = new Splitter { Orientation = Orientation.Horizontal, Position = 560, Panel1 = tables, Panel2 = _plot }, xscale: true, yscale: true);
        layout.EndVertical();
        layout.BeginVertical();
        layout.AddRow(Caption("Format"), _format, _savePlot, _fixA, _fixB, _saveListed, Caption("Plots in the export"), _exportPlots, _export, null);
        layout.EndVertical();
        layout.BeginVertical();
        layout.Add(_status);
        layout.Add(_details);
        layout.Add(new Label { Text = _vm.ConventionNote, Wrap = WrapMode.Word, Font = SystemFonts.Default(8) });
        layout.EndVertical();
        return layout;
    }

    private GridSorter<ScanSetRow>? _sorter;

    /// <summary>The listed rows in the table's sort order, the chosen row still chosen.</summary>
    private void ShowRows()
    {
        var chosen = _vm.SelectedRow;
        var rows = _sorter?.Apply(_vm.Rows) ?? _vm.Rows.ToList();
        _grid.DataStore = rows;
        if (chosen is not null && rows.IndexOf(chosen) is >= 0 and var i) _grid.SelectRow(i);
    }

    private void BuildGrid()
    {
        _sorter = new GridSorter<ScanSetRow>(_grid);
        Columns = new ColumnChooser(_grid, DSC.Shared.ColumnLayout.ScanSetPairs, _sorter.HeaderOf, DSC.Shared.HelpText.ScanColumns);
        _sorter.Changed += ShowRows;
        GridColumn Col(string header, Func<ScanSetRow, string> get, int width, string? tip = null) => _sorter.Add(new GridColumn
        {
            HeaderText = header, HeaderToolTip = tip, Width = width,
            DataCell = new TextBoxCell { Binding = Binding.Delegate(get) },
        }, get);
        _grid.Columns.Add(Col("Row", r => r.Row.ToString(CultureInfo.InvariantCulture), 50, DSC.Shared.HelpText.ScanRow));
        _grid.Columns.Add(Col("Energy", r => r.Energy, 80, DSC.Shared.HelpText.ScanEnergy));
        _grid.Columns.Add(Col("Field", r => r.Field, 120, DSC.Shared.HelpText.ScanField));
        _grid.Columns.Add(Col("Curve", r => r.Curve, 80, DSC.Shared.HelpText.ScanCurve));
        _grid.Columns.Add(Col("Depth mm", r => r.Depth, 70, DSC.Shared.HelpText.ScanDepth));
        _grid.Columns.Add(Col("Scanned", r => r.Scanned, 90, DSC.Shared.HelpText.ScanScanned));
        _grid.Columns.Add(Col("Chamber", r => r.Chamber, 150, DSC.Shared.HelpText.ScanSetChamber));
        _grid.Columns.Add(Col("Pass %", r => r.PassRate, 60, DSC.Shared.HelpText.PassRate));
        _grid.Columns.Add(Col("Points", r => r.Points, 80, DSC.Shared.HelpText.ScanPoints));
        _grid.Columns.Add(Col("Max γ", r => r.MaxGamma, 60, DSC.Shared.HelpText.ScanMaxGamma));
        _grid.Columns.Add(Col("Constancy %", r => r.Constancy, 90, DSC.Shared.HelpText.ScanConstancy));
        _grid.Columns.Add(Col("Outcome", r => r.OutcomeText, 160, DSC.Shared.HelpText.ScanOutcome));
        _grid.Columns.Add(Col("Ambiguous", r => r.Ambiguous, 80, DSC.Shared.HelpText.ScanSetAmbiguous));
        _grid.Columns.Add(Col("Header", r => r.HeaderFlag, 90, DSC.Shared.HelpText.ScanHeader));
        _grid.Columns.Add(Col("Scan A", r => r.ScanA, 260, DSC.Shared.HelpText.ScanA));
        _grid.Columns.Add(Col("Scan B", r => r.ScanB, 260, DSC.Shared.HelpText.ScanB));
    }

    private bool _refreshing;

    /// <summary>Puts the view model's state in the controls: everything when <paramref name="name"/> is null, else what it touches.</summary>
    private void Refresh(string? name)
    {
        _refreshing = true;
        try
        {
            bool all = name is null;
            if (all)
            {
                Set(_folderA, _vm.FolderA); Set(_folderB, _vm.FolderB); Set(_aliasA, _vm.AliasA); Set(_aliasB, _vm.AliasB);
                Set(_exclude, _vm.ExcludeFolders); Set(_find, _vm.Find);
                Set(_dosePercent, Say(_vm.DosePercent)); Set(_distanceMm, Say(_vm.DistanceMm)); Set(_cutoff, Say(_vm.CutoffPercent)); Set(_passRate, Say(_vm.PassRatePercent));
                _test.SelectedIndex = IndexOf(_vm.Tests, _vm.Test);
                _reference.SelectedIndex = IndexOf(_vm.References, _vm.Reference);
                _local.Checked = _vm.Local;
                _depthShift.Checked = _vm.DepthShift;
                _show.SelectedIndex = IndexOf(_vm.Shows, _vm.Show);
                _format.SelectedIndex = IndexOf(_vm.PlotFormats, _vm.PlotFormat);
                _exportPlots.SelectedIndex = IndexOf(_vm.PlotSelections, _vm.ExportPlots);
            }
            if (all || name is nameof(ScanSetViewModel.FolderA)) Set(_folderA, _vm.FolderA);
            if (all || name is nameof(ScanSetViewModel.FolderB)) Set(_folderB, _vm.FolderB);
            if (all || name is nameof(ScanSetViewModel.Status)) _status.Text = _vm.Status;
            if (all || name is nameof(ScanSetViewModel.Details)) _details.Text = _vm.Details;
            if (all || name is nameof(ScanSetViewModel.IsRunning) or nameof(ScanSetViewModel.HasResult))
            {
                _busy.Visible = _vm.IsRunning;
                _run.Enabled = !_vm.IsRunning;
                _cancel.Enabled = _vm.IsRunning;
                _clear.Enabled = _vm.HasResult && !_vm.IsRunning;
                bool use = _vm.HasResult && !_vm.IsRunning;
                _export.Enabled = _saveListed.Enabled = _fixA.Enabled = _fixB.Enabled = use;
                _energy.Enabled = _field.Enabled = _chamber.Enabled = _curve.Enabled = _show.Enabled = _find.Enabled = _vm.HasResult;
            }
            if (all || name is nameof(ScanSetViewModel.CanSavePlot)) _savePlot.Enabled = _vm.CanSavePlot;
            // Listed changes last in a refilter, so the rows, curves and unpaired lists are copied over then.
            if (all || name is nameof(ScanSetViewModel.Listed) or nameof(ScanSetViewModel.HasResult))
            {
                _listed.Text = _vm.Listed;
                ShowRows();
                _unpaired.Items.Clear();
                foreach (var line in _vm.Unpaired) _unpaired.Items.Add(line);
                _curve.Items.Clear();
                foreach (var c in _vm.Curves) _curve.Items.Add(c);
                _curve.SelectedIndex = _vm.SelectedCurve is { } sc ? _vm.Curves.IndexOf(sc) : -1;
            }
            if (all || name is nameof(ScanSetViewModel.SelectedRow) or nameof(ScanSetViewModel.Listed))
                if (_vm.SelectedRow is { } row && !ReferenceEquals(_grid.SelectedItem, row)
                    && (_grid.DataStore as IList<ScanSetRow>)?.IndexOf(row) is >= 0 and var i) _grid.SelectRow(i);
            if (all || name is nameof(ScanSetViewModel.SelectedResult) or nameof(ScanSetViewModel.HasResult))
            {
                DrawPlot();
            }
        }
        finally { _refreshing = false; }

        // Never into a box being typed in: it moves the caret (GTK).
        static void Set(TextBox box, string text) { if (!box.HasFocus && box.Text != text) box.Text = text; }
    }

    private static int IndexOf<T>(IReadOnlyList<T> list, T value)
    {
        for (int i = 0; i < list.Count; i++) if (EqualityComparer<T>.Default.Equals(list[i], value)) return i;
        return -1;
    }

    private static double? Number(TextBox box) =>
        double.TryParse(box.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out double v) ? v : null;

    private static string Say(double v) => v.ToString("R", CultureInfo.InvariantCulture);

    private static Label Caption(string text, int? width = null)
    {
        var label = new Label { Text = text, VerticalAlignment = VerticalAlignment.Center };
        if (width is { } w) label.Width = w;
        return label;
    }

    private Splitter? _split;
    private bool _tableAbove;

    private void DrawPlot()
    {
        if (_vm.SelectedResult is { } result && _vm.SelectedLabels is { } labels) ProfilePlot.Fill(_plot.Multiplot, result, labels, _tableAbove);
        else ProfilePlot.Empty(_plot.Multiplot, _vm.HasResult ? "No comparison for this row" : "Run, then choose a pair", _tableAbove);
        _plot.Refresh();
    }

    /// <summary>The table beside the figure, or above it with the curves and points side by side (UX6).</summary>
    public void SetLayout(bool tableAbove)
    {
        _settingLayout = true;
        _tableChoice.SelectedIndex = tableAbove ? 1 : 0;
        _settingLayout = false;
        _tableAbove = tableAbove;
        if (_split is { } split)
        {
            split.Orientation = tableAbove ? Orientation.Vertical : Orientation.Horizontal;
            split.Position = tableAbove ? 320 : 560;
        }
        DrawPlot();
    }
}
