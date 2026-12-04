using DSC.Library.Profiles;
using DSC.Plots;
using DSC.Shared;
using DSC.Shared.Graphs;
using DSC.Shared.ViewModels;
using Eto.Drawing;
using Eto.Forms;
using ScottPlot;   // the multiplot extensions the zoom uses (UX15 P5)
using Colors = Eto.Drawing.Colors;
using Label = Eto.Forms.Label;   // ScottPlot has types of these names too
using Orientation = Eto.Forms.Orientation;
using VerticalAlignment = Eto.Forms.VerticalAlignment;
using HorizontalAlignment = Eto.Forms.HorizontalAlignment;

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

    // The criterion: 1%/1 mm gamma, measurement as reference, by default (crcrewso, 2026-11-15: "1% or tighter for analysis and validation").
    // Text boxes, as Scans vs scans has them (UX15 C13): GTK steppers pushed the criterion row past the window.
    private readonly TextBox _dosePercent = new() { Text = "1", Width = 50, ToolTip = DSC.Shared.HelpText.ScanDose };
    private readonly TextBox _distanceMm = new() { Text = "1", Width = 50, ToolTip = DSC.Shared.HelpText.ScanDistance };
    private readonly DropDown _test = new() { Width = 100, ToolTip = HelpText.ScanTest };
    private readonly DropDown _reference = new() { Width = 120, ToolTip = HelpText.ScanReference };
    private readonly ScopeDropDown _local = new(DSC.Shared.HelpText.ScanLocal, global: true);
    private readonly TextBox _cutoff = new() { Text = "10", Width = 50, ToolTip = DSC.Shared.HelpText.ScanCutoff };
    private readonly CheckBox _depthShift = new() { Text = "Depth shift", ToolTip = DSC.Shared.HelpText.ScanDepthShift };
    private readonly CheckBox _sessionScale = new() { Text = "Scale by session PDD", ToolTip = DSC.Shared.HelpText.ScanSessionScale };
    private readonly TextBox _passRate = new() { Text = "95", Width = 50, ToolTip = HelpText.PassRateSetting };
    private readonly Button _run = new() { Text = "Run" };
    private readonly Button _cancel = new() { Text = "Cancel", Enabled = false };
    private readonly Button _clear = new() { Text = "Clear", Enabled = false, ToolTip = DSC.Shared.HelpText.ClearScanResults };
    private readonly ProgressBar _busy = new() { Indeterminate = true, Visible = false, Width = 120 };

    private readonly CheckListButton _energy = new(new CheckList("energies")) { Enabled = false, ToolTip = DSC.Shared.HelpText.ScanEnergyFilter };
    private readonly CheckListButton _field = new(new CheckList("field sizes")) { Enabled = false, ToolTip = DSC.Shared.HelpText.ScanFieldFilter };
    private readonly CheckListButton _algorithm = new(new CheckList("algorithms")) { Enabled = false, ToolTip = DSC.Shared.HelpText.ScanAlgorithmFilter };
    private readonly CheckListButton _chamber = new(new CheckList("detectors")) { Enabled = false, ToolTip = DSC.Shared.HelpText.ScanChamberFilter };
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
    private readonly ScottPlot.Eto.EtoPlot _plot = new PlatformEtoPlot();

    private readonly DropDown _format = new() { ToolTip = DSC.Shared.HelpText.PlotFormat, Width = 70 };
    private readonly Button _savePlot = new() { Text = "Save plot", Enabled = false };
    private readonly Button _saveListed = new() { Text = "Save plots of listed pairs", Enabled = false, ToolTip = DSC.Shared.HelpText.SaveListedPlots };
    private readonly DropDown _exportPlots = new() { ToolTip = DSC.Shared.HelpText.ExportPlots, Width = 100 };
    private readonly Button _fixHeader = new() { Text = "Fix scan header…", Enabled = false, ToolTip = HelpText.FixHeader };
    /// <summary>Profile metrics…, beside the export; the window opens the pop-up (crcrewso, 2026-12-04).</summary>
    public Button MetricsButton { get; } = new() { Text = "Profile metrics…", ToolTip = DSC.Shared.HelpText.ProfileMetricsButton };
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

        var browseDoses = new Button { Text = "Browse", ToolTip = _doses.ToolTip };
        browseDoses.Click += (_, _) => Browse(_doses, "Doses: a folder of RT Dose and RT Plan files", _scans);
        var browseScans = new Button { Text = "Browse", ToolTip = _scans.ToolTip };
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
        // The profile metrics (MetricsButton's pop-up): the figure's box follows at once.
        // The page lives as long as the window, so the handler is never removed (WPF unloads a hidden tab).
        ProfileMetricChoice.Changed += () => Application.Instance.AsyncInvoke(ShowSelected);
        _tableChoice.SelectedIndexChanged += (_, _) => { if (!_settingLayout) LayoutChosen?.Invoke(_tableChoice.SelectedIndex == 1); };
        _grid.SelectionChanged += (_, _) => ShowSelected();
        _savePlot.Click += (_, _) => SavePlot();
        _fixHeader.Click += (_, _) => { if (_grid.SelectedItem is ScanPairRow row) FixHeader(row); };
        _saveListed.Click += async (_, _) => await SaveListedAsync();
        _export.Click += async (_, _) => await ExportAsync();
        _dosePercent.TextChanged += (_, _) => NoteCriterionChanged();
        _distanceMm.TextChanged += (_, _) => NoteCriterionChanged();
        _test.SelectedIndexChanged += (_, _) => NoteCriterionChanged();
        _reference.SelectedIndexChanged += (_, _) => NoteCriterionChanged();
        _local.SelectedIndexChanged += (_, _) => NoteCriterionChanged();
        _cutoff.TextChanged += (_, _) => NoteCriterionChanged();
        _depthShift.CheckedChanged += (_, _) => NoteCriterionChanged();
        _sessionScale.CheckedChanged += (_, _) => NoteCriterionChanged();
        _passRate.TextChanged += (_, _) => NoteCriterionChanged();

        // One vertical section per part with its own columns: a DynamicLayout shares column widths within a section.
        var layout = new DynamicLayout { DefaultSpacing = new Size(8, 6), Padding = new Padding(6, 12, 6, 12) };
        layout.BeginVertical();
        void FolderRow(string caption, TextBox folder, Button browse, string patternCaption, TextBox pattern)
        {
            layout.BeginHorizontal();
            layout.Add(Caption(caption, folder, 60));
            layout.Add(folder, xscale: true);
            layout.Add(browse);
            layout.Add(Caption(patternCaption, pattern, 120));
            layout.Add(pattern);
            layout.EndHorizontal();
        }
        FolderRow("Doses", _doses, browseDoses, "Plan label filter", _planFilter);
        FolderRow("Scans", _scans, browseScans, "Skip folders", _exclude);
        layout.EndVertical();
        layout.BeginVertical();
        // Wrapping rows, as Avalonia's (UX15 S4): at the 900 px minimum neither row fits on one line.
        layout.Add(new WrapRow(8, new Control[] { new Label { Text = "Criterion", Font = SystemFonts.Bold(), VerticalAlignment = VerticalAlignment.Center } },
            new Control[] { Caption("Dose difference %", _dosePercent), _dosePercent }, new Control[] { Caption("DTA mm", _distanceMm), _distanceMm }, new Control[] { Caption("Test", _test), _test },
            new Control[] { Caption("Reference", _reference), _reference }, new Control[] { Caption("% of", _local), _local }, new Control[] { Caption("Threshold %", _cutoff), _cutoff },
            new Control[] { Caption("Pass rate limit %", _passRate), _passRate }, new Control[] { _depthShift }, new Control[] { _sessionScale }), xscale: true);
        layout.EndVertical();
        layout.BeginVertical();
        layout.Add(new WrapRow(8, new Control[] { Caption("Energy", _energy), _energy }, new Control[] { Caption("Field", _field), _field },
            new Control[] { Caption("Algorithm", _algorithm), _algorithm }, new Control[] { Caption("Detector", _chamber), _chamber }, new Control[] { Caption("Curve", _curve), _curve },
            new Control[] { Caption("Show", _show), _show }, new Control[] { Caption("Find", _find), _find }, new Control[] { _listed }, null,
            new Control[] { Caption("Table", _tableChoice), _tableChoice, Columns.Button }), xscale: true);
        layout.EndVertical();

        var tables = _tables = new TabControl();
        // The filters act on Pairs only, so they rest while Unpaired shows (UX15 S2).
        tables.SelectedIndexChanged += (_, _) => EnableFilters();
        // As Scans vs scans (UX15 P5): the wheel zooms the position axis only, about the cursor, each plot's height
        // following the data in view; a double click shows the whole scan. ScottPlot's own handling is off.
        _plot.UserInputProcessor.Disable();
        _plot.MouseWheel += (_, e) =>
        {
            if (_drawn.Count == 0) return;
            var pixel = new ScottPlot.Pixel(e.Location.X * _plot.DisplayScale, e.Location.Y * _plot.DisplayScale);
            var plot = _plot.Multiplot.GetPlotAtPixel(pixel) ?? _plot.Multiplot.GetPlot(0);
            ProfilePlot.ZoomX(_plot.Multiplot, _drawn, plot.GetCoordinates(pixel).X, e.Delta.Height > 0 ? 0.8 : 1.25);
            _plot.Refresh();
            e.Handled = true;
        };
        _plot.MouseDoubleClick += (_, e) =>
        {
            if (_drawn.Count == 0) return;
            ProfilePlot.ResetZoom(_plot.Multiplot, _drawn);
            _plot.Refresh();
            e.Handled = true;
        };
        // The legend comes and goes with the figure's height, as in Avalonia (UX15 C7).
        double drawnHeight = 0;
        _plot.SizeChanged += (_, _) =>
        {
            if (ProfilePlot.RoomForLegend(_plot.Height) != ProfilePlot.RoomForLegend(drawnHeight)) ShowSelected();
            drawnHeight = _plot.Height;
        };
        tables.Pages.Add(new TabPage(_grid) { Text = "Pairs" });
        tables.Pages.Add(new TabPage(_unpaired) { Text = "Unpaired" });
        var splitter = _split = new Splitter
        {
            Orientation = Orientation.Horizontal,
            // A share of the panel, as Avalonia's 5:6 (UX15 C7), not a pixel position.
            FixedPanel = SplitterFixedPanel.None,
            RelativePosition = BesideShare,
            Panel1 = tables,
            Panel2 = _plot,
        };
        layout.BeginVertical(yscale: true);
        layout.Add(splitter, xscale: true, yscale: true);
        layout.EndVertical();

        layout.BeginVertical();
        layout.Add(new WrapRow(8, new Control[] { Caption("Format", _format), _format, _savePlot }, new Control[] { _fixHeader }, new Control[] { _saveListed },
            new Control[] { Caption("Plots in the export", _exportPlots), _exportPlots }), xscale: true);
        layout.EndVertical();
        // Actions and status, as Doses vs doses has them (UX15 C6).
        layout.BeginVertical();
        layout.AddRow(new TableLayout(new TableRow(new TableCell(_status, true), new StackLayout
        {
            Orientation = Orientation.Horizontal, Spacing = 8, VerticalContentAlignment = VerticalAlignment.Top,   // not stretched by a long status
            Items = { _busy, _run, _cancel, _clear, MetricsButton, _export },
        })) { Spacing = new Size(8, 0) });
        layout.EndVertical();
        layout.BeginVertical();
        layout.Add(_details);
        layout.Add(_note);
        layout.EndVertical();
        Content = layout;

        DrawSelected(null, null);
    }

    /// <summary>A caption that shows its control's hover text too (UX15 C14), as the Settings tab's labels do.</summary>
    private static Label Caption(string text, Control tipFrom, int? width = null)
    {
        var label = Caption(text, width);
        label.ToolTip = tipFrom.ToolTip;
        label.LoadComplete += (_, _) => label.ToolTip = tipFrom.ToolTip;   // a tip set after the layout still counts
        return label;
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
            var fix = new ButtonMenuItem { Text = "Fix this scan's header…" };
            fix.Click += (_, _) => FixHeader(row);
            return new MenuItem[] { new SeparatorMenuItem(), fix };
        });
        _grid.Columns.Add(Col("Row", r => r.Row.ToString(System.Globalization.CultureInfo.InvariantCulture), 50, DSC.Shared.HelpText.ScanRow));
        _grid.Columns.Add(Col("Energy", r => r.Energy, 70, DSC.Shared.HelpText.ScanEnergy));
        _grid.Columns.Add(Col("Field", r => r.Field, 140, DSC.Shared.HelpText.ScanField));
        _grid.Columns.Add(Col("Curve", r => r.Curve, 80, DSC.Shared.HelpText.ScanCurve));
        _grid.Columns.Add(Col("Depth mm", r => r.Depth, 70, DSC.Shared.HelpText.ScanDepth));
        _grid.Columns.Add(Col("Scanned", r => r.Scanned, 90, DSC.Shared.HelpText.ScanScanned));
        _grid.Columns.Add(Col("Detector", r => r.Chamber, 150, DSC.Shared.HelpText.ScanChamber));
        _grid.Columns.Add(Col("Pass %", r => r.PassRate, 60, HelpText.PassRate));
        _grid.Columns.Add(Col("Points", r => r.Points, 80, HelpText.ScanPoints));
        _grid.Columns.Add(Col("Max γ", r => r.MaxGamma, 60, HelpText.ScanMaxGamma));
        _grid.Columns.Add(Col("Outcome", r => r.OutcomeText, 160, HelpText.ScanOutcome));
        _grid.Columns.Add(Col("Header", r => r.HeaderFlag, 70, HelpText.ScanHeader));
        _grid.Columns.Add(Col("Scan", r => r.Scan, 260, DSC.Shared.HelpText.ScanName));
        _grid.Columns.Add(Col("Dose", r => r.DoseFile, 200, DSC.Shared.HelpText.ScanDoseFile));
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
        Number(_dosePercent), Number(_distanceMm),
        _test.SelectedValue is ProfileTest t ? t : ProfileTest.Gamma,
        _reference.SelectedValue is ProfileReference r ? r : ProfileReference.Measured,
        !_local.IsGlobal, Number(_cutoff), _depthShift.Checked == true, Number(_passRate), _sessionScale.Checked == true);

    /// <summary>A criterion box's number; not a number gives NaN, which the run refuses with a reason.</summary>
    private static double Number(TextBox box) =>
        double.TryParse(box.Text, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double v) ? v : double.NaN;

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
        _run.Enabled = !busy;
        _cancel.Enabled = busy;
        _busy.Visible = busy;
        _export.Enabled = _clear.Enabled = !busy && _result is not null;
        // Rows, not a result: a run that paired nothing has none to plot or filter (UX15 S3).
        _saveListed.Enabled = !busy && _all.Count > 0;
        // A chosen row, as Avalonia (UX15 C8).
        _fixHeader.Enabled = !busy && _ran is not null && _grid.SelectedItem is ScanPairRow;
        EnableFilters();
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
        Refilter();
        SetBusy(!_run.Enabled);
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
        _listed.Text = _result is null ? "" : HelpText.Listed(keep.Count, _all.Count, "pair");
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
        _fixHeader.Enabled = _run.Enabled && _ran is not null && row is not null;
        var all = ChosenRows();
        var chosen = Chosen();
        if (all.Length > 1 && chosen.Length > 0 && _ran is { } many)
        {
            _details.Text = ScanRows.Chosen(all) + ScanRows.Details(row ?? all[^1]);
            _savePlot.Enabled = true;
            ProfilePlot.FillMany(_plot.Multiplot, chosen.Select(r => (r.Pair.Result!, ScanRows.Labels(r, many.Scans))).ToArray(), _tableAbove,
                ProfilePlot.RoomForLegend(_plot.Height));
            _drawn = chosen.Select(r => r.Pair.Result!).ToArray();
            _plot.Refresh();
            return;
        }
        var result = row?.Pair.Result;
        var labels = row is not null && result is not null && _ran is { } ran ? ScanRows.Labels(row, ran.Scans) : null;
        _details.Text = row is null ? "" : ScanRows.Details(row);
        _savePlot.Enabled = result is not null;
        DrawSelected(result, labels);
    }

    /// <summary>The comparisons the figure shows, for its zoom.</summary>
    private IReadOnlyList<ProfileComparisonResult> _drawn = Array.Empty<ProfileComparisonResult>();

    private void DrawSelected(ProfileComparisonResult? result, ProfilePlotLabels? labels)
    {
        _drawn = result is not null && labels is not null ? new[] { result } : Array.Empty<ProfileComparisonResult>();
        if (result is not null && labels is not null) ProfilePlot.Fill(_plot.Multiplot, result, labels, _tableAbove, ProfilePlot.RoomForLegend(_plot.Height));
        else ProfilePlot.Empty(_plot.Multiplot, ScanRows.EmptyFigure(_result is not null, _all.Count > 0), _tableAbove);
        _plot.Refresh();
    }

    private Splitter? _split;
    private TabControl? _tables;

    /// <summary>The table's share of the panel, as Avalonia's grid: 5 of 11 beside the figure, 5 of 9 above it (UX15 C7).</summary>
    private const double BesideShare = 5.0 / 11, AboveShare = 5.0 / 9;

    /// <summary>The filters need rows, and act on Pairs only (UX15 S2, S3).</summary>
    private void EnableFilters()
    {
        bool on = _run.Enabled && _all.Count > 0 && (_tables?.SelectedIndex ?? 0) == 0;
        _energy.Enabled = _field.Enabled = _algorithm.Enabled = _chamber.Enabled = _curve.Enabled = _show.Enabled = _find.Enabled = on;
    }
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
            split.RelativePosition = tableAbove ? AboveShare : BesideShare;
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
