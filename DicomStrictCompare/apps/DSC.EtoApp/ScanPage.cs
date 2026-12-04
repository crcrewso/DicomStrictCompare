using DSC.Library.Profiles;
using DSC.Plots;
using DSC.Shared;
using DSC.Shared.Graphs;
using DSC.Shared.ViewModels;
using Eto.Drawing;
using Eto.Forms;
using Label = Eto.Forms.Label;   // ScottPlot has a Label type of its own

namespace DSC.EtoApp;

/// <summary>
/// The Doses vs scans tab, Eto style (crcrewso, 2026-11-17: separate the folders of dose versus dose from those of dose
/// versus scans): controls are fields and state lives in the panel; the shared <see cref="ScanRows"/> runs the library's
/// batch (<see cref="ProfileBatch"/>, as DSC.Profiles runs it), labels and filters its rows, and exports. The chosen row's
/// figure is drawn by <see cref="ProfilePlot"/>, the same figure saved.
/// </summary>
public sealed class ScanPage : Panel
{
    private readonly Func<string, string?, string?> _pickFolder;

    private readonly TextBox _doses = new() { PlaceholderText = "Folder of RT Dose and RT Plan files (searched with its subfolders)",
        ToolTip = DSC.Shared.HelpText.ScanDosesFolder };
    private readonly TextBox _scans = new() { ToolTip = DSC.Shared.HelpText.ScansFolder, PlaceholderText = "Folder of PTW mcc files (searched with its subfolders)" };
    private readonly TextBox _planFilter = new() { Width = 220, PlaceholderText = "regex, optional", ToolTip = DSC.Shared.HelpText.ScanPlanFilter };
    private readonly TextBox _exclude = new() { Width = 220, PlaceholderText = "regex, for example ^zz", ToolTip = DSC.Shared.HelpText.ScanExclude };

    // The criterion: 1 %/1 mm gamma, measurement as reference, by default (crcrewso, 2026-11-15: "1 % or tighter for analysis and validation").
    private readonly NumericStepper _dosePercent = new() { ToolTip = DSC.Shared.HelpText.ScanDose, Value = 1, MinValue = 0.001, DecimalPlaces = 0, MaximumDecimalPlaces = 3, Increment = 0.5, Width = 70 };
    private readonly NumericStepper _distanceMm = new() { Value = 1, MinValue = 0, DecimalPlaces = 0, MaximumDecimalPlaces = 3, Increment = 0.5, Width = 70, ToolTip = DSC.Shared.HelpText.ScanDistance };
    private readonly DropDown _test = new() { Width = 100, ToolTip = HelpText.ScanTest };
    private readonly DropDown _reference = new() { Width = 120, ToolTip = HelpText.ScanReference };
    private readonly CheckBox _local = new() { Text = "Local", ToolTip = DSC.Shared.HelpText.ScanLocal };
    private readonly NumericStepper _cutoff = new() { Value = 10, MinValue = 0, MaxValue = 100, DecimalPlaces = 0, MaximumDecimalPlaces = 2, Width = 70, ToolTip = DSC.Shared.HelpText.ScanCutoff };
    private readonly CheckBox _depthShift = new() { Text = "Depth shift", ToolTip = DSC.Shared.HelpText.ScanDepthShift };
    // A text box, not a stepper: one more GTK stepper pushed the criterion row past the window.
    private readonly TextBox _passRate = new() { Text = "95", Width = 50, ToolTip = HelpText.PassRateSetting };
    private readonly Button _run = new() { Text = "Run" };
    private readonly Button _cancel = new() { Text = "Cancel", Enabled = false };
    private readonly Button _clear = new() { Text = "Clear", Enabled = false, ToolTip = DSC.Shared.HelpText.ClearScanResults };
    private readonly ProgressBar _busy = new() { Indeterminate = true, Visible = false, Width = 120 };

    private readonly CheckListButton _energy = new(new CheckList("energies")) { Enabled = false };
    private readonly CheckListButton _field = new(new CheckList("field sizes")) { Enabled = false };
    private readonly CheckListButton _algorithm = new(new CheckList("algorithms")) { Enabled = false, ToolTip = DSC.Shared.HelpText.ScanAlgorithmFilter };
    private readonly CheckListButton _chamber = new(new CheckList("chambers")) { Enabled = false, ToolTip = DSC.Shared.HelpText.ScanChamberFilter };
    private readonly DropDown _curve = new() { ToolTip = DSC.Shared.HelpText.ScanCurveFilter, Width = 130, Enabled = false };
    private readonly DropDown _show = new() { ToolTip = DSC.Shared.HelpText.ScanShow, Width = 130, Enabled = false };
    private readonly TextBox _find = new() { Width = 200, Enabled = false, PlaceholderText = "e.g. 10FFF 6x6", ToolTip = HelpText.ScanFind };
    private readonly Label _listed = new() { VerticalAlignment = VerticalAlignment.Center };
    /// <summary>The table beside or above the figure, chosen in either scans tab (crcrewso, 2026-12-03, UX17).</summary>
    private readonly DropDown _tableChoice = new() { ToolTip = DSC.Shared.HelpText.ScansLayout, Items = { "Beside", "Above" }, SelectedIndex = 0 };
    private bool _settingLayout;

    /// <summary>The user chose Beside (false) or Above (true); the window sets both tabs and saves it.</summary>
    public event Action<bool>? LayoutChosen;

    /// <summary>The Pairs table's column chooser (UX18); the window loads and saves its layout.</summary>
    internal ColumnChooser Columns { get; private set; } = null!;

    // Ctrl or Shift click chooses several pairs, drawn together (crcrewso, 2026-12-02).
    private readonly GridView _grid = new() { AllowMultipleSelection = true, ToolTip = DSC.Shared.HelpText.ScanChooseSeveral };
    private readonly ListBox _unpaired = new() { ToolTip = DSC.Shared.HelpText.Unpaired };
    private readonly ScottPlot.Eto.EtoPlot _plot = new();

    private readonly DropDown _format = new() { ToolTip = DSC.Shared.HelpText.PlotFormat, Width = 70 };
    private readonly Button _savePlot = new() { Text = "Save plot", Enabled = false };
    private readonly Button _saveListed = new() { Text = "Save plots of listed pairs", Enabled = false, ToolTip = DSC.Shared.HelpText.SaveListedPlots };
    private readonly DropDown _exportPlots = new() { ToolTip = DSC.Shared.HelpText.ExportPlots, Width = 100 };
    private readonly Button _fixHeader = new() { Text = "Fix scan header...", Enabled = false, ToolTip = HelpText.FixHeader };
    private readonly Button _export = new() { Text = "Export results (CSV)", Enabled = false,
        ToolTip = DSC.Shared.HelpText.ExportProfiles };

    private readonly Label _status = new() { Text = StartStatus, Wrap = WrapMode.Word };
    private readonly Label _details = new() { Wrap = WrapMode.Word, TextColor = Colors.Gray, Font = SystemFonts.Default(9) };
    private readonly Label _note = new() { Text = ScanRows.ConventionNote, Wrap = WrapMode.Word, TextColor = Colors.Gray, Font = SystemFonts.Default(9) };

    private IReadOnlyList<ScanPairRow> _all = Array.Empty<ScanPairRow>();
    private ProfileBatchResult? _result;
    private (string Doses, string Scans, string? Plan, string? Exclude, ProfileComparisonOptions Options)? _ran;
    private CancellationTokenSource? _cancelSource;
    private string? _offeredDoses;
    private string? _plotFolder;
    private bool _refilling;

    public ScanPage(Func<string, string?, string?> pickFolder)
    {
        _pickFolder = pickFolder;
        _test.DataStore = ScanRows.Tests.Cast<object>().ToArray();
        _test.SelectedIndex = 0;
        _reference.DataStore = ScanRows.References.Cast<object>().ToArray();
        _reference.SelectedIndex = 0;
        _format.DataStore = ScanRows.PlotFormats;
        _format.SelectedIndex = 0;
        _exportPlots.DataStore = ScanRows.PlotSelections.Cast<object>().ToArray();
        _exportPlots.SelectedIndex = 0;
        _show.DataStore = ScanRows.Shows;
        _show.SelectedIndex = 0;
        BuildGrid();

        var browseDoses = new Button { Text = "Browse" };
        browseDoses.Click += (_, _) => Browse(_doses, "Doses: a folder of RT Dose and RT Plan files", _scans);
        var browseScans = new Button { Text = "Browse" };
        browseScans.Click += (_, _) => Browse(_scans, "Scans: a folder of PTW mcc files", _doses);
        _run.Click += async (_, _) => await RunAsync();
        _cancel.Click += (_, _) => _cancelSource?.Cancel();
        _clear.Click += (_, _) => ClearResults();
        foreach (var d in new[] { _curve, _show }) d.SelectedIndexChanged += (_, _) => Refilter();
        _energy.List.Changed += (_, _) => { RefillFields(); Refilter(); };
        _algorithm.List.Changed += (_, _) => Refilter();
        _chamber.List.Changed += (_, _) => Refilter();
        _field.List.Changed += (_, _) => Refilter();
        _find.TextChanged += (_, _) => Refilter();
        // The Settings tab's profile metrics: the figure's box follows at once.
        // The page lives as long as the window, so the handler is never removed (WPF unloads a hidden tab).
        ProfileMetricChoice.Changed += () => Application.Instance.AsyncInvoke(ShowSelected);
        _tableChoice.SelectedIndexChanged += (_, _) => { if (!_settingLayout) LayoutChosen?.Invoke(_tableChoice.SelectedIndex == 1); };
        _grid.SelectionChanged += (_, _) => ShowSelected();
        _savePlot.Click += (_, _) => SavePlot();
        _fixHeader.Click += (_, _) => { if (_grid.SelectedItem is ScanPairRow row) FixHeader(row); };
        _saveListed.Click += async (_, _) => await SaveListedAsync();
        _export.Click += async (_, _) => await ExportAsync();
        _dosePercent.ValueChanged += (_, _) => NoteCriterionChanged();
        _distanceMm.ValueChanged += (_, _) => NoteCriterionChanged();
        _test.SelectedIndexChanged += (_, _) => NoteCriterionChanged();
        _reference.SelectedIndexChanged += (_, _) => NoteCriterionChanged();
        _local.CheckedChanged += (_, _) => NoteCriterionChanged();
        _cutoff.ValueChanged += (_, _) => NoteCriterionChanged();
        _depthShift.CheckedChanged += (_, _) => NoteCriterionChanged();
        _passRate.TextChanged += (_, _) => NoteCriterionChanged();

        // One vertical section per part with its own columns: a DynamicLayout shares column widths within a section.
        var layout = new DynamicLayout { DefaultSpacing = new Size(8, 6), Padding = new Padding(6, 12, 6, 12) };
        layout.BeginVertical();
        void FolderRow(string caption, TextBox folder, Button browse, string patternCaption, TextBox pattern)
        {
            layout.BeginHorizontal();
            layout.Add(Caption(caption, 60));
            layout.Add(folder, xscale: true);
            layout.Add(browse);
            layout.Add(Caption(patternCaption, 120));
            layout.Add(pattern);
            layout.EndHorizontal();
        }
        FolderRow("Doses", _doses, browseDoses, "Plan label filter", _planFilter);
        FolderRow("Scans", _scans, browseScans, "Skip scan folders", _exclude);
        layout.EndVertical();
        layout.BeginVertical();
        layout.AddRow(new Label { Text = "Criterion", Font = SystemFonts.Bold(), VerticalAlignment = VerticalAlignment.Center },
            Caption("Dose %"), _dosePercent, Caption("Distance mm"), _distanceMm, Caption("Test"), _test, Caption("Reference"), _reference,
            _local, Caption("Cutoff %"), _cutoff, Caption("Pass rate %"), _passRate, _depthShift, _run, _cancel, _clear, _busy, null);
        layout.EndVertical();
        layout.BeginVertical();
        layout.AddRow(Caption("Energy"), _energy, Caption("Field"), _field, Caption("Algorithm"), _algorithm, Caption("Chamber"), _chamber, Caption("Curve"), _curve, Caption("Show"), _show, Caption("Find"), _find, _listed, null, Caption("Table"), _tableChoice, Columns.Button);
        layout.EndVertical();

        var tables = new TabControl();
        tables.Pages.Add(new TabPage(_grid) { Text = "Pairs" });
        tables.Pages.Add(new TabPage(_unpaired) { Text = "Unpaired" });
        var splitter = _split = new Splitter
        {
            Orientation = Orientation.Horizontal,
            Position = 560,
            Panel1 = tables,
            Panel2 = _plot,
        };
        layout.BeginVertical(yscale: true);
        layout.Add(splitter, xscale: true, yscale: true);
        layout.EndVertical();

        layout.BeginVertical();
        layout.AddRow(Caption("Format"), _format, _savePlot, _fixHeader, _saveListed, Caption("Plots in the export"), _exportPlots, _export, null);
        layout.EndVertical();
        layout.BeginVertical();
        layout.Add(_status);
        layout.Add(_details);
        layout.Add(_note);
        layout.EndVertical();
        Content = layout;

        DrawSelected(null, null);
    }

    private static Label Caption(string text, int? width = null)
    {
        var label = new Label { Text = text, VerticalAlignment = VerticalAlignment.Center };
        if (width is { } w) label.Width = w;
        return label;
    }

    private void Browse(TextBox target, string title, TextBox other)
    {
        var picked = _pickFolder(title, MainViewModel.ParentOf(target.Text) ?? MainViewModel.ParentOf(other.Text));
        if (picked is not null) target.Text = picked;
    }

    private void BuildGrid()
    {
        _sorter = new GridSorter<ScanPairRow>(_grid);
        Columns = new ColumnChooser(_grid, DSC.Shared.ColumnLayout.ScanPairs, _sorter.HeaderOf, DSC.Shared.HelpText.ScanColumns);
        _sorter.Changed += Refilter;
        GridColumn Col(string header, Func<ScanPairRow, string> get, int width, string? tip = null) => _sorter.Add(new GridColumn
        {
            HeaderText = header, HeaderToolTip = tip, Width = width,
            DataCell = new TextBoxCell { Binding = Binding.Delegate(get) },
        }, get);
        GridCopy.Attach(_grid, item =>
        {
            if (item is not ScanPairRow row) return Array.Empty<MenuItem>();
            var fix = new ButtonMenuItem { Text = "Fix this scan's header..." };
            fix.Click += (_, _) => FixHeader(row);
            return new MenuItem[] { new SeparatorMenuItem(), fix };
        });
        _grid.Columns.Add(Col("Row", r => r.Row.ToString(System.Globalization.CultureInfo.InvariantCulture), 50, DSC.Shared.HelpText.ScanRow));
        _grid.Columns.Add(Col("Scan", r => r.Scan, 260, DSC.Shared.HelpText.ScanName));
        _grid.Columns.Add(Col("Curve", r => r.Curve, 80, DSC.Shared.HelpText.ScanCurve));
        _grid.Columns.Add(Col("Depth mm", r => r.Depth, 70, DSC.Shared.HelpText.ScanDepth));
        _grid.Columns.Add(Col("Scanned", r => r.Scanned, 90, DSC.Shared.HelpText.ScanScanned));
        _grid.Columns.Add(Col("Chamber", r => r.Chamber, 150, DSC.Shared.HelpText.ScanChamber));
        _grid.Columns.Add(Col("Energy", r => r.Energy, 70, DSC.Shared.HelpText.ScanEnergy));
        _grid.Columns.Add(Col("Field", r => r.Field, 140, DSC.Shared.HelpText.ScanField));
        _grid.Columns.Add(Col("Dose", r => r.DoseFile, 200, DSC.Shared.HelpText.ScanDoseFile));
        _grid.Columns.Add(Col("Pass %", r => r.PassRate, 60, HelpText.PassRate));
        _grid.Columns.Add(Col("Points", r => r.Points, 80, HelpText.ScanPoints));
        _grid.Columns.Add(Col("Max γ", r => r.MaxGamma, 60, HelpText.ScanMaxGamma));
        _grid.Columns.Add(Col("Outcome", r => r.OutcomeText, 160, HelpText.ScanOutcome));
        _grid.Columns.Add(Col("Header", r => r.HeaderFlag, 70, HelpText.ScanHeader));
    }

    /// <summary>
    /// The dose-versus-dose source folder, offered as this tab's doses folder: taken while the doses box is empty or still
    /// holds the last folder offered, so typing or browsing one here keeps it.
    /// </summary>
    public void OfferDosesFolder(string? sourceFolder)
    {
        if (_doses.Text.Length > 0 && !string.Equals(_doses.Text, _offeredDoses, StringComparison.Ordinal)) return;
        _offeredDoses = sourceFolder ?? "";
        _doses.Text = _offeredDoses;
    }

    /// <summary>The command line's choices: <c>--doses</c>, <c>--scans</c> and <c>--exclude</c>; with both folders, the tab runs.</summary>
    public async Task ApplyAsync(LaunchOptions options)
    {
        if (options.DosesFolder is { } doses) _doses.Text = doses;
        if (options.ScanFolder is { } scans) _scans.Text = scans;
        if (options.ExcludeFolders is { } exclude) _exclude.Text = exclude;
        if (options.ScanFolder is not null && Directory.Exists(_doses.Text)) await RunAsync();
    }

    private ProfileComparisonOptions Options => ScanRows.Options(
        (double)_dosePercent.Value, (double)_distanceMm.Value,
        _test.SelectedValue is ProfileTest t ? t : ProfileTest.Gamma,
        _reference.SelectedValue is ProfileReference r ? r : ProfileReference.Measured,
        _local.Checked == true, (double)_cutoff.Value, _depthShift.Checked == true,
        double.TryParse(_passRate.Text, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double passRate) ? passRate : double.NaN);

    private async Task RunAsync()
    {
        var options = Options;
        string doses = _doses.Text.Trim(), scans = _scans.Text.Trim();
        string? plan = ScanRows.NullIfBlank(_planFilter.Text), exclude = ScanRows.NullIfBlank(_exclude.Text);
        if (ScanRows.Refusal(doses, scans, plan, exclude, options) is { } refusal) { _status.Text = refusal; return; }
        var (fixes, fixesProblem) = ScanRows.LoadFixes(scans);
        if (fixes is null) { _status.Text = fixesProblem!; return; }

        SetBusy(true);
        _cancelSource = new CancellationTokenSource();
        var token = _cancelSource.Token;
        _status.Text = $"Reading the scans under {scans}";
        try
        {
            void Say(string m) => Application.Instance.AsyncInvoke(() => _status.Text = m);
            var result = await Task.Run(() =>
            {
                var r = ProfileBatch.Run(scans, doses, new ProfileBatchOptions(options, plan, exclude, HeaderFixes: fixes), Say, token);
                ScanRows.ReleaseGrids();
                return r;
            }, token);
            ShowResult(result, (doses, scans, plan, exclude, options));
        }
        catch (OperationCanceledException)
        {
            _status.Text = "Cancelled; the rows shown are from the run before.";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or InvalidOperationException)
        {
            _status.Text = $"Failed: {ex.GetType().Name}: {ex.Message}";
        }
        finally
        {
            SetBusy(false);
            _cancelSource.Dispose();
            _cancelSource = null;
        }
    }

    /// <summary>The header-fix form for a row's scan; the answer is saved in the scans folder's fixes file.</summary>
    private void FixHeader(ScanPairRow row)
    {
        if (_ran is not { } ran || _result is null || _cancelSource is not null) return;
        var (fixes, problem) = ScanRows.LoadFixes(ran.Scans);
        if (fixes is null) { _status.Text = problem!; return; }
        var form = HeaderFixViewModel.For(row, ran.Scans, fixes, ScanRows.ScansInFile(_result, row.Pair.Scan.File));
        var outcome = new HeaderFixDialog(form).ShowModal(this);
        var (said, changed) = ScanRows.Answer(fixes, form, outcome);
        if (said is not null) _status.Text = said;
        if (changed) _ = RecalculateAsync(ScanRows.FixedScans(ran.Scans, form, outcome), said!);
    }

    /// <summary>The fix takes effect at once: the scans it touched are recalculated with the run's inputs and merged (MP3).</summary>
    private async Task RecalculateAsync(Func<ScanRef, bool> affected, string said)
    {
        if (_ran is not { } ran || _result is not { } whole) return;
        SetBusy(true);
        try
        {
            var merged = await Task.Run(() => ScanRows.Recalculate(whole, ran.Doses, ran.Scans, ran.Plan, ran.Exclude, ran.Options, affected));
            ShowResult(merged, ran);
            // Stay on the scan just fixed.
            if (_grid.DataStore is IList<ScanPairRow> shown && shown.ToList().FindIndex(r => affected(r.Pair.Scan)) is var at and >= 0)
            {
                // With several rows allowed, SelectRow adds to what the new list kept selected (row 1): RL28.
                _grid.UnselectAll();
                _grid.SelectRow(at);
                ShowSelected();
            }
            _status.Text = $"{said} Recalculated: {_all.Count(r => affected(r.Pair.Scan))} pair(s).{ScanRows.UnpairedAfterFix(merged, affected)} "
                + _status.Text;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or InvalidOperationException)
        {
            _status.Text = $"{said} It couldn't be recalculated ({ex.Message}); run again to apply it.";
        }
        finally { SetBusy(false); }
    }

    private void SetBusy(bool busy)
    {
        _fixHeader.Enabled = !busy && _result is not null;
        _run.Enabled = !busy;
        _cancel.Enabled = busy;
        _busy.Visible = busy;
        _saveListed.Enabled = _export.Enabled = _clear.Enabled = !busy && _result is not null;
    }

    private const string StartStatus = "Choose a folder of doses (RT Dose and RT Plan) and a folder of PTW mcc scans, then run.";

    /// <summary>Clear: the results go, the folders and criterion stay (crcrewso, 2026-12-01), as the view model's ClearCommand.</summary>
    private void ClearResults()
    {
        _result = null;
        _ran = null;
        _all = Array.Empty<ScanPairRow>();
        _unpaired.Items.Clear();
        _refilling = true;
        _energy.List.SetChoices(Array.Empty<string>());
        _algorithm.List.SetChoices(Array.Empty<string>());
        _chamber.List.SetChoices(Array.Empty<string>());
        Refill(_curve, new[] { ScanRows.AnyCurve });
        _refilling = false;
        RefillFields();
        _energy.Enabled = _field.Enabled = _algorithm.Enabled = _chamber.Enabled = _curve.Enabled = _show.Enabled = _find.Enabled = false;
        Refilter();
        SetBusy(false);
        _status.Text = StartStatus;
    }

    private void ShowResult(ProfileBatchResult result, (string, string, string?, string?, ProfileComparisonOptions) ran)
    {
        _result = result;
        _ran = ran;
        _all = ScanRows.Build(result, ran.Item2);
        _unpaired.Items.Clear();
        foreach (var line in ScanRows.Unpaired(result, ran.Item2)) _unpaired.Items.Add(line);

        _refilling = true;
        _energy.List.SetChoices(ScanRows.Energies(_all).Skip(1));
        _algorithm.List.SetChoices(ScanRows.Algorithms(_all));
        _chamber.List.SetChoices(ScanRows.Chambers(_all));
        Refill(_curve, ScanRows.Curves(_all));
        _refilling = false;
        RefillFields();
        _energy.Enabled = _field.Enabled = _algorithm.Enabled = _chamber.Enabled = _curve.Enabled = _show.Enabled = _find.Enabled = true;
        Refilter();
        _status.Text = ScanRows.Summary(result, _all, ran.Item5);
    }

    /// <summary>The field sizes measured at the ticked energies only, as the Avalonia window offers them.</summary>
    private void RefillFields()
    {
        var energies = _energy.List.Checked;
        _field.List.SetChoices(ScanRows.Fields(energies is null ? _all : _all.Where(r => energies.Contains(r.Energy))).Skip(1));
    }

    private static void Refill(DropDown list, IReadOnlyList<string> items)
    {
        string? previous = list.SelectedValue as string;
        list.DataStore = items;
        int i = previous is null ? -1 : items.ToList().IndexOf(previous);
        list.SelectedIndex = Math.Max(0, i);
    }

    private GridSorter<ScanPairRow>? _sorter;

    private void Refilter()
    {
        if (_refilling) return;
        var keep = ScanRows.Filter(_all, _energy.List.Checked, _field.List.Checked, _curve.SelectedValue as string, _show.SelectedValue as string, _find.Text,
            _algorithm.List.Checked, _chamber.List.Checked);
        var previous = _grid.SelectedItem as ScanPairRow;
        keep = _sorter!.Apply(keep);
        _grid.DataStore = keep;
        _listed.Text = _all.Count == 0 ? "" : $"{keep.Count} of {_all.Count} pair(s) listed";
        int index = keep.ToList().FindIndex(r => ReferenceEquals(r, previous));
        _grid.UnselectAll();
        if (keep.Count > 0) _grid.SelectRow(Math.Max(0, index));
        ShowSelected();
    }

    /// <summary>The chosen rows with a comparison, in row order.</summary>
    /// <summary>Every chosen row, compared or not, in row order.</summary>
    private ScanPairRow[] ChosenRows() => _grid.SelectedItems.OfType<ScanPairRow>().OrderBy(r => r.Row).ToArray();

    /// <summary>The chosen rows with a comparison, in row order.</summary>
    private ScanPairRow[] Chosen() => ChosenRows().Where(r => r.Pair.Result is not null).ToArray();

    private void ShowSelected()
    {
        var row = _grid.SelectedItem as ScanPairRow;
        var all = ChosenRows();
        var chosen = Chosen();
        if (all.Length > 1 && chosen.Length > 0 && _ran is { } many)
        {
            _details.Text = ScanRows.Chosen(all) + ScanRows.Details(row ?? all[^1]);
            _savePlot.Enabled = true;
            ProfilePlot.FillMany(_plot.Multiplot, chosen.Select(r => (r.Pair.Result!, ScanRows.Labels(r, many.Scans))).ToArray(), _tableAbove);
            _plot.Refresh();
            return;
        }
        var result = row?.Pair.Result;
        var labels = row is not null && result is not null && _ran is { } ran ? ScanRows.Labels(row, ran.Scans) : null;
        _details.Text = row is null ? "" : ScanRows.Details(row);
        _savePlot.Enabled = result is not null;
        DrawSelected(result, labels);
    }

    private void DrawSelected(ProfileComparisonResult? result, ProfilePlotLabels? labels)
    {
        if (result is not null && labels is not null) ProfilePlot.Fill(_plot.Multiplot, result, labels, _tableAbove);
        else ProfilePlot.Empty(_plot.Multiplot, _result is null ? "Run, then choose a pair" : "No comparison for this row", _tableAbove);
        _plot.Refresh();
    }

    private Splitter? _split;
    private bool _tableAbove;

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
        ShowSelected();
    }

    private void NoteCriterionChanged()
    {
        if (_ran is { } ran && _run.Enabled && Options != ran.Options)
            _status.Text = $"The rows are at {ProfilePlot.Criterion(ran.Options)}; run again to compare at {ProfilePlot.Criterion(Options)}.";
    }

    private string Format => _format.SelectedValue as string ?? "png";

    private void SavePlot()
    {
        var rows = Chosen();
        if (rows.Length == 0 && _grid.SelectedItem is ScanPairRow one && one.Pair.Result is not null) rows = new[] { one };
        if (rows.Length == 0 || _ran is not { } ran) return;
        var folder = _pickFolder("Folder for the plot", _plotFolder ?? MainViewModel.ParentOf(_scans.Text));
        if (folder is null) return;
        _plotFolder = folder;
        string path = Path.Combine(folder, ScanRows.PlotFileName(rows, Format));
        try
        {
            ProfilePlot.SaveMany(rows.Select(r => (r.Pair.Result!, ScanRows.Labels(r, ran.Scans))).ToArray(), path);
            _status.Text = $"Saved {path}";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            _status.Text = $"The plot couldn't be saved: {ex.Message}";
        }
    }

    private async Task SaveListedAsync()
    {
        var rows = (_grid.DataStore ?? Array.Empty<object>()).OfType<ScanPairRow>().ToArray();
        if (rows.Length == 0 || _ran is not { } ran) return;
        var folder = _pickFolder("Folder for the plots", _plotFolder ?? MainViewModel.ParentOf(_scans.Text));
        if (folder is null) return;
        _plotFolder = folder;
        var jobs = rows.Select(r => (r.Row, r.Pair)).ToArray();
        string format = Format;
        SetBusy(true);
        try
        {
            void Say(string m) => Application.Instance.AsyncInvoke(() => _status.Text = m);
            var written = await Task.Run(() => ProfilePlotExport.WriteInto(folder, ran.Scans, jobs, format, say: Say));
            int skipped = jobs.Length - written.Count;
            _status.Text = $"Saved {written.Count} plot(s) into {folder}" + (skipped > 0 ? $"; {skipped} listed row(s) have no comparison to draw" : "");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            _status.Text = $"The plots couldn't be saved: {ex.Message}";
        }
        finally
        {
            SetBusy(false);
        }
    }

    private async Task ExportAsync()
    {
        if (_result is not { } result || _ran is not { } ran) return;
        var folder = _pickFolder("Folder for the results", _plotFolder ?? MainViewModel.ParentOf(_scans.Text));
        if (folder is null) return;
        _plotFolder = folder;
        var plots = _exportPlots.SelectedValue is PlotSelection p ? p : PlotSelection.Failing;
        string format = Format;
        SetBusy(true);
        try
        {
            void Say(string m) => Application.Instance.AsyncInvoke(() => _status.Text = m);
            _status.Text = await Task.Run(() => ScanRows.Export(folder, ran.Scans, ran.Doses, ran.Options, ran.Plan, ran.Exclude, result, plots, format, Say));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            _status.Text = $"The results couldn't be written: {ex.Message}";
        }
        finally
        {
            SetBusy(false);
        }
    }
}
