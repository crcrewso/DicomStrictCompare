using DSC.Library.Profiles;
using System.Collections.ObjectModel;
using System.Globalization;
using DSC.Library.Comparing;
using DSC.Library.Matching;
using DSC.Shared;
using DSC.Shared.ViewModels;
using Eto.Drawing;
using Eto.Forms;

namespace DSC.EtoApp;

/// <summary>
/// The window, written the way Eto is meant to be written: controls are fields, layout is built in
/// code with DynamicLayout, and the form itself handles its events. There is no separate view model;
/// the state the window needs (the last session, the criteria) is held here and the shared runner does
/// the work on a background thread.
/// </summary>
public sealed class MainForm : Form
{
    // A row of the editable criteria grid. Eto's GridView binds to plain properties.
    private sealed class CriterionRow
    {
        public double DoseDifferencePercent { get; set; } = 2.0;
        public double DistanceMm { get; set; } = 2.0;
        public double ThresholdPercent { get; set; } = 10.0;
        public bool Global { get; set; } = true;
        public bool Gamma { get; set; }
        public BeamsCompared AppliesTo { get; set; } = BeamsCompared.Both;
        public string AppliesToText
        {
            get => AppliesTo.ToString();
            set => AppliesTo = Enum.TryParse<BeamsCompared>(value, out var b) ? b : BeamsCompared.Both;
        }
        // The grid edits text: invariant culture, and a number that doesn't parse keeps the old value (RV25).
        public string DoseDifferenceText { get => Say(DoseDifferencePercent); set => DoseDifferencePercent = Read(value, DoseDifferencePercent, "Dose difference %"); }
        public string DistanceText { get => Say(DistanceMm); set => DistanceMm = Read(value, DistanceMm, "DTA mm"); }
        public string ThresholdText { get => Say(ThresholdPercent); set => ThresholdPercent = Read(value, ThresholdPercent, "Threshold %"); }

        /// <summary>Why the last edit was refused, for the status line; null when it was taken.</summary>
        public string? Rejected { get; set; }

        private double Read(string? text, double kept, string what)
        {
            if (double.TryParse(text?.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var v) && double.IsFinite(v))
            {
                Rejected = null;
                return v;
            }
            Rejected = $"{what}: '{text}' is not a number (a point for decimals, as in 2.5); kept {Say(kept)}.";
            return kept;
        }

        private static string Say(double d) => d.ToString("R", CultureInfo.InvariantCulture);

        public DtaSpec ToSpec() => new(DoseDifferencePercent, DistanceMm, ThresholdPercent, Global, Gamma, AppliesTo);

        /// <summary>The line the list shows. WPF's UI Automation names a list item by its ToString, so a screen reader
        /// reads this, not the type name (VW18).</summary>
        public override string ToString() => ToSpec().Label;
        public static CriterionRow From(DtaSpec s) => new()
        {
            DoseDifferencePercent = s.DoseDifferencePercent, DistanceMm = s.DistanceMm,
            ThresholdPercent = s.ThresholdPercent, Global = s.Global, Gamma = s.Gamma, AppliesTo = s.AppliesTo,
        };
    }

    private readonly TextBox _referenceFolder = new() { ToolTip = DSC.Shared.HelpText.ReferenceFolder, PlaceholderText = "Folder of RT Dose and RT Plan files" };
    private readonly TextBox _evaluatedFolder = new() { ToolTip = DSC.Shared.HelpText.EvaluatedFolder, PlaceholderText = "Folder of RT Dose and RT Plan files" };
    private readonly TextBox _referenceAlias = new() { ToolTip = DSC.Shared.HelpText.Alias, Text = "Reference", Width = 160 };
    private readonly TextBox _evaluatedAlias = new() { ToolTip = DSC.Shared.HelpText.Alias, Text = "Evaluated", Width = 160 };
    // Each folder's algorithm, for doses whose plan label and beam name name none (crcrewso, 2026-11-16).
    private readonly TextBox _referenceAlgorithm = new() { PlaceholderText = "if names lack it", Width = 140, ToolTip = DSC.Shared.HelpText.FolderAlgorithm };
    private readonly TextBox _evaluatedAlgorithm = new() { PlaceholderText = "if names lack it", Width = 140, ToolTip = DSC.Shared.HelpText.FolderAlgorithm };
    private readonly TextBox _algorithmNames = new() { Text = AlgorithmTokens.Default.ToString(), Width = 420,
        ToolTip = DSC.Shared.HelpText.AlgorithmNames };
    private readonly TextBox _machineNames = new() { Width = 420, PlaceholderText = "e.g. TrueBeamB = TrueBeamC; TrueBeamD = TrueBeamA",
        ToolTip = DSC.Shared.HelpText.MachineNames };
    private readonly TextBox _energyNames = new() { Width = 420, PlaceholderText = "e.g. 15X = 16X",
        ToolTip = DSC.Shared.HelpText.EnergyNames };
    private readonly RadioButtonList _strategy = new()
    {
        Orientation = Orientation.Horizontal,
        // One hover text for the list: Eto gives its choices none of their own. Plan UID is hidden (crcrewso, 2026-12-03).
        ToolTip = string.Join("\n", MatchModes.Window.Select(m => $"{m.Label}: {DSC.Shared.HelpText.MatchHelp(m.Strategy)}")),
    };
    /// <summary>A mode the command line chose that the list doesn't show (<c>--match uid</c>), until a choice is clicked.</summary>
    private DoseMatchStrategy? _hiddenStrategy;
    /// <summary>The beam-parameter match's settings, chosen in its pop-up (DM2) and kept with the settings.</summary>
    private BeamMatchSettings _beamMatch = BeamMatchSettings.Default;
    private readonly Button _beamParameters = new() { Text = "Parameters…", ToolTip = DSC.Shared.HelpText.BeamMatchButton };

    private readonly ObservableCollection<CriterionRow> _criteria = new();
    private readonly ListBox _criteriaList = new() { ToolTip = DSC.Shared.HelpText.CriteriaList };
    private readonly ObservableCollection<ResultRow> _rows = new();
    private readonly GridView _resultsGrid = new();
    // Which Results columns show, and their order, kept with the settings (crcrewso, 2026-12-02).
    private readonly ColumnChooser _resultColumns;
    private readonly CheckBox _onlyFlagged = new() { Text = HelpText.OnlyFlaggedLabel, ToolTip = HelpText.OnlyFlagged };
    // The Results filters, as Avalonia's (UX15 P2; rules in DoseRows): plans and criteria ticked, what to show, words to find.
    private readonly CheckListButton _planFilter = new(new CheckList("plans")) { Enabled = false, ToolTip = HelpText.ResultPlanFilter };
    private readonly CheckListButton _criterionFilter = new(new CheckList("criteria")) { Enabled = false, ToolTip = HelpText.ResultCriterionFilter };
    private readonly DropDown _resultShow = new() { ToolTip = HelpText.ResultShow, Width = 130 };
    private readonly TextBox _resultFind = new() { ToolTip = HelpText.ResultFind, Width = 200, PlaceholderText = "e.g. STBjaw 10x10" };

    /// <summary>"12 of 78 rows listed", as every table says it (UX15 C12).</summary>
    private readonly Label _resultsListed = new() { VerticalAlignment = VerticalAlignment.Center };
    // A pale amber that reads in light and dark themes; failing rows will take another colour (2026-11-20 §5).
    private static readonly Color FlagColor = Color.FromArgb(255, 214, 120, 110);
    private readonly ListBox _unmatched = new() { ToolTip = DSC.Shared.HelpText.Unmatched };
    private readonly CheckBox _unmatchedEvaluated = new() { Text = "Also evaluated doses with no reference", ToolTip = DSC.Shared.HelpText.UnmatchedEvaluated };
    private readonly Label _unmatchedNote = new() { TextColor = Colors.Gray, VerticalAlignment = VerticalAlignment.Center };
    private DSC.Library.Matching.DoseMatchResult? _lastMatch;

    /// <summary>The source doses with no target, and with the tick the target's too (crcrewso, 2026-12-02).</summary>
    private void FillUnmatched(DSC.Library.Matching.DoseMatchResult? match)
    {
        _lastMatch = match;
        _unmatched.Items.Clear();
        bool all = _unmatchedEvaluated.Checked == true;
        foreach (var line in UnmatchedList.Lines(match, all, _referenceAlias.Text, _evaluatedAlias.Text)) _unmatched.Items.Add(line);
        _unmatchedNote.Text = UnmatchedList.HiddenNote(match, all, _evaluatedAlias.Text) ?? "";
    }
    private readonly ListBox _planFindings = new() { ToolTip = DSC.Shared.HelpText.PlanFindings };
    private readonly TextArea _log = new() { ToolTip = DSC.Shared.HelpText.Log, ReadOnly = true, Wrap = true, Font = Fonts.Monospace(9) };
    private readonly Label _status = new() { Text = "Choose two folders of RT Dose and RT Plan files." };
    private readonly ProgressBar _progress = new() { Indeterminate = true, Visible = false, Width = 160 };

    private readonly Button _match = new() { Text = "Match", ToolTip = DSC.Shared.HelpText.MatchButton };
    private readonly Button _run = new() { ToolTip = DSC.Shared.HelpText.RunComparison, Text = "Run" };
    private readonly Button _cancel = new() { Text = "Cancel", Enabled = false };
    private readonly Button _clearResults = new() { Text = "Clear", ToolTip = DSC.Shared.HelpText.ClearResults };
    private readonly Button _export = new() { ToolTip = DSC.Shared.HelpText.ExportResults, Text = "Export results (CSV)", Enabled = false };

    private ComparisonSession? _session;
    private CancellationTokenSource? _cancelSource;
    private readonly GraphPage _graphs;
    private readonly ScanPage _scans;
    private readonly ScanSetPage _scanSets;
    private readonly ViewerPage _viewer = new();
    private TabPage? _viewerTab;
    private TabPage? _scansTab;
    private readonly TabControl _tabs = new();
    private TabPage? _graphsTab;   // selected by reference: an index went stale when the Plans tab was added
    // Two comparisons with nothing in common but the doses (crcrewso, 2026-11-17): each tab its own inputs, run and results.
    private readonly TabControl _workflows = new();

    // Kept with a comparison, because they can change results: Max and GPU float.
    private readonly DropDown _maximum = new() { ToolTip = HelpText.Maximum };
    private readonly CheckBox _gpuFloat = new() { Text = HelpText.GpuFloatLabel, ToolTip = HelpText.GpuFloat };

    // This machine's settings (MachineSettings, kept in its file and saved as they change). None changes a count.
    // Engines by plain name, with what the chosen one does underneath (crcrewso, 2026-11-17); hover text is HelpText's.
    private readonly DropDown _engine = new() { ToolTip = HelpText.Engine, Width = 280 };
    private readonly Label _engineDescription = new() { Wrap = WrapMode.Word, Width = 560, TextColor = Colors.Gray };
    private readonly DropDown _threads = new() { ToolTip = HelpText.Threads };
    // Steppers here, text boxes in Avalonia's Settings: each toolkit's own number control, kept on purpose (UX15 P6;
    // design/window-differences.md). The scans tabs use text boxes in both, as a stepper row didn't fit (C13).
    private readonly NumericStepper _pairsAtOnce = new() { MinValue = 0, MaxValue = 256, Width = 90, ToolTip = HelpText.PairsAtOnce };
    private readonly CheckBox _partialTargetReads = new() { ToolTip = HelpText.TargetBoxOnly };
    private readonly NumericStepper _readers = new() { MinValue = 0, MaxValue = 64, Width = 90, ToolTip = HelpText.Readers };
    private readonly NumericStepper _pairsHeld = new() { MinValue = 1, MaxValue = 64, Width = 90, ToolTip = HelpText.Held };
    private readonly DropDown _theme = new() { ToolTip = HelpText.Theme, Width = 160 };
    /// <summary>The profile metrics' ticks and the IEC banding (crcrewso, 2026-12-03); the scans tabs' plots and exports follow.</summary>
    private readonly Dictionary<ProfileMetric, CheckBox> _metricBoxes = ProfileMetricChoice.Metrics.ToDictionary(m => m.Metric,
        m => new CheckBox { Text = m.Label, ToolTip = HelpText.ProfileMetric(m.Metric) });
    private readonly CheckBox _iecHalfField = new() { Text = HelpText.IecHalfFieldLabel, ToolTip = HelpText.IecBanding };

    /// <summary>
    /// The profile metrics' pop-up, opened by either scans tab's Profile metrics… (crcrewso, 2026-12-04): one setting in
    /// three places. Its boxes are its own, each tied to the Settings tab's, which the settings are saved from.
    /// </summary>
    private void ShowMetrics()
    {
        var pairs = _metricBoxes.Append(new KeyValuePair<ProfileMetric, CheckBox>((ProfileMetric)(-1), _iecHalfField))
            .Select(kv => (Source: kv.Value, Box: new CheckBox { Text = kv.Value.Text, ToolTip = kv.Value.ToolTip, Checked = kv.Value.Checked }))
            .ToArray();
        foreach (var (source, box) in pairs) box.CheckedChanged += (_, _) => source.Checked = box.Checked;
        var metrics = new TableLayout { Spacing = new Size(24, 4) };
        var shown = ProfileMetricChoice.Metrics.Select(m => pairs.First(p => ReferenceEquals(p.Source, _metricBoxes[m.Metric])).Box).ToArray();
        for (int i = 0; i < shown.Length; i += 2)
            metrics.Rows.Add(new TableRow(shown[i], i + 1 < shown.Length ? shown[i + 1] : null, null));
        var close = new Button { Text = "Close" };
        var dialog = new Dialog { Title = "Profile metrics", Resizable = true, DefaultButton = close, AbortButton = close };
        close.Click += (_, _) => dialog.Close();
        dialog.Content = new DynamicLayout(
            new Label { Text = HelpText.ProfileMetricsSection, Wrap = WrapMode.Word, Width = 680 },
            metrics,
            new TableLayout(new TableRow(pairs[^1].Box, null)),
            new TableLayout(new TableRow(null, close)))
        { Padding = new Padding(16), DefaultSpacing = new Size(6, 10) };
        dialog.ShowModal(this);
    }

    private ProfileMetricChoice MetricChoice() => new(_metricBoxes.Where(b => b.Value.Checked == true).Select(b => b.Key),
        _iecHalfField.Checked == true ? IecBanding.HalfField : IecBanding.FullField);

    /// <summary>The scans tabs' table above the figure; chosen in either tab (UX17).</summary>
    private bool _tableAbove;
    private readonly Button _resetSettings = new() { Text = "Reset all settings to default", ToolTip = HelpText.ResetSettings };
    private readonly Button _help = new() { Text = "Help (F1)", ToolTip = HelpText.OpenHelp };
    private readonly Button _helpTop = new() { Text = "Help (F1)", ToolTip = HelpText.OpenHelp };
    private readonly int[] _threadCounts = MachineSettings.ThreadCounts(CpuTopology.MaxThreads, CpuTopology.PhysicalCores).ToArray();
    private bool _loadingSettings;

    public MainForm()
    {
        _graphs = new GraphPage(ComparisonRunner.LoadGrid, () => (_referenceAlias.Text, _evaluatedAlias.Text));
        _scans = new ScanPage(PickFolder);
        _scanSets = new ScanSetPage(PickFolder);
        _scans.MetricsButton.Click += (_, _) => ShowMetrics();
        _scanSets.MetricsButton.Click += (_, _) => ShowMetrics();
        _resultColumns = new ColumnChooser(_resultsGrid, ColumnLayout.Results, ColumnName, HelpText.ResultColumns);
        // The source folder is offered to the Doses vs scans tab until a doses folder is chosen there.
        _referenceFolder.TextChanged += (_, _) => _scans.OfferDosesFolder(_referenceFolder.Text);
        Title = AppVersion.Title("Eto");
        // GTK's pixbuf loader refuses the icon's PNG-compressed sizes ("Compressed icons are not supported"), which ended
        // the app at start on Linux; without the icon the window still opens.
        try { Icon = Icon.FromResource("DSC.EtoApp.dsc.ico", typeof(MainForm).Assembly); }
        catch (Exception) { }
        ClientSize = new Size(1280, 820);
        MinimumSize = new Size(900, 600);

        foreach (var d in DtaSpec.Defaults) _criteria.Add(CriterionRow.From(d));
        BuildResultsGrid();
        // One right-click menu: copying, then View difference. A second menu on the grid's ContextMenu never showed on
        // WPF, where the copy menu took the click (crcrewso, 2026-12-02: "does not have the option").
        GridCopy.Attach(_resultsGrid, ViewDifferenceItems);
        WireEvents();
        BuildSettings();

        // DynamicLayout: rows and columns described in code, with scaling flags instead of a grid of
        // sizes. BeginVertical/BeginHorizontal is Eto's own layout idiom.
        var layout = new DynamicLayout { DefaultSpacing = new Size(8, 6), Padding = new Padding(12) };

        // A DynamicLayout shares column widths across every row of one vertical section, so each
        // part of the window with its own column structure gets its own BeginVertical/EndVertical:
        // the folder rows, the splitter, and the action bar. (Measured 2026-11-08: without that, the
        // splitter landed in the status line's first column and the tabs never reached the right edge.)
        layout.BeginVertical();
        void FolderRow(string caption, TextBox folder, string dialogTitle, TextBox alias, TextBox algorithm)
        {
            layout.BeginHorizontal();
            layout.Add(new Label { Text = caption, Width = 130, VerticalAlignment = VerticalAlignment.Center, ToolTip = folder.ToolTip });
            layout.Add(folder, xscale: true);
            layout.Add(BrowseButton(folder, dialogTitle, ReferenceEquals(folder, _referenceFolder) ? _evaluatedFolder : _referenceFolder));
            layout.Add(new Label { Text = "Alias", VerticalAlignment = VerticalAlignment.Center, ToolTip = alias.ToolTip });
            layout.Add(alias);
            layout.Add(new Label { Text = "Algorithm", VerticalAlignment = VerticalAlignment.Center, ToolTip = algorithm.ToolTip });
            layout.Add(algorithm);
            layout.EndHorizontal();
        }
        FolderRow("Reference", _referenceFolder, "Reference folder", _referenceAlias, _referenceAlgorithm);
        FolderRow("Evaluated", _evaluatedFolder, "Evaluated folder", _evaluatedAlias, _evaluatedAlgorithm);
        layout.BeginHorizontal();
        layout.Add(new Label { Text = "Match doses by", Width = 130, VerticalAlignment = VerticalAlignment.Center, ToolTip = _strategy.ToolTip });
        layout.Add(new StackLayout(_strategy, _beamParameters) { Orientation = Orientation.Horizontal, Spacing = 16, VerticalContentAlignment = VerticalAlignment.Center }, xscale: true);
        layout.EndHorizontal();
        layout.EndVertical();

        var criteriaPanel = CriteriaPanel();

        var tabs = _tabs;
        var results = new DynamicLayout { DefaultSpacing = new Size(6, 6) };
        // Its own table, so the button's column doesn't narrow the grid below (a DynamicLayout shares column widths).
        Label Caption(string text, Control c) => new() { Text = text, VerticalAlignment = VerticalAlignment.Center, ToolTip = c.ToolTip };
        results.Add(new WrapRow(8, new Control[] { Caption("Plan", _planFilter), _planFilter }, new Control[] { Caption("Criterion", _criterionFilter), _criterionFilter },
            new Control[] { Caption("Show", _resultShow), _resultShow }, new Control[] { Caption("Find", _resultFind), _resultFind }, new Control[] { _onlyFlagged },
            new Control[] { _resultsListed }, null, new Control[] { _resultColumns.Button }));
        _resultShow.DataStore = DoseRows.Shows;
        _resultShow.SelectedIndex = 0;
        _planFilter.List.Changed += (_, _) => ShowRows();
        _criterionFilter.List.Changed += (_, _) => ShowRows();
        _resultShow.SelectedIndexChanged += (_, _) => ShowRows();
        _resultFind.TextChanged += (_, _) => ShowRows();
        results.Add(_resultsGrid, yscale: true);
        tabs.Pages.Add(new TabPage(results) { Text = "Results" });
        _unmatchedEvaluated.CheckedChanged += (_, _) => FillUnmatched(_lastMatch);
        tabs.Pages.Add(new TabPage(new TableLayout(
            new TableRow(new TableLayout(new TableRow(_unmatchedEvaluated, _unmatchedNote, null)) { Spacing = new Size(12, 0) }),
            new TableRow(_unmatched) { ScaleHeight = true }) { Spacing = new Size(0, 6), Padding = new Padding(0, 4, 0, 0) }) { Text = "Unpaired" });
        tabs.Pages.Add(new TabPage(_planFindings) { Text = "Plans" });
        tabs.Pages.Add(new TabPage(_log) { Text = "Log" });
        tabs.Pages.Add(_graphsTab = new TabPage(_graphs) { Text = "Graphs", Padding = new Padding(6) });
        // The difference viewer, a Doses vs doses sub-tab since 2026-12-01 (crcrewso, UX1): it only compares doses.
        tabs.Pages.Add(_viewerTab = new TabPage(_viewer) { Text = "3D viewer" });

        var splitter = new Splitter
        {
            Orientation = Orientation.Horizontal,
            Position = 340,
            FixedPanel = SplitterFixedPanel.Panel1,
            Panel1 = criteriaPanel,
            Panel2 = tabs,
        };

        // The 3D viewer has its own doses, Max and tolerance: the criteria step aside while it shows (UX15 S1).
        int criteriaWidth = splitter.Position;
        tabs.SelectedIndexChanged += (_, _) =>
        {
            bool viewer = ReferenceEquals(tabs.SelectedPage, _viewerTab);
            if (viewer == !criteriaPanel.Visible) return;
            if (viewer) criteriaWidth = splitter.Position;
            criteriaPanel.Visible = !viewer;
            splitter.Position = viewer ? 0 : criteriaWidth;
        };

        // The section itself must scale vertically, or it takes its preferred height and pushes the
        // action bar below the window (measured 2026-11-08).
        layout.BeginVertical(yscale: true);
        layout.Add(splitter, xscale: true, yscale: true);
        layout.EndVertical();

        layout.BeginVertical();
        layout.BeginHorizontal();
        // Wrapped, so a long summary takes a second line; unwrapped, GTK gave it its full width and it ran under the buttons.
        _status.Wrap = WrapMode.Word;
        _status.VerticalAlignment = VerticalAlignment.Center;
        layout.Add(_status, xscale: true);
        layout.Add(_progress);
        layout.Add(_match);
        layout.Add(_run);
        layout.Add(_cancel);
        layout.Add(_clearResults);
        layout.Add(_export);
        layout.EndHorizontal();
        layout.EndVertical();

        _workflows.Pages.Add(new TabPage(layout) { Text = "Doses vs doses" });
        _scansTab = new TabPage(_scans) { Text = "Doses vs scans" };
        _workflows.Pages.Add(_scansTab);
        _workflows.Pages.Add(new TabPage(_scanSets) { Text = "Scans vs scans" });
        // This machine's settings serve every tab that compares doses, so they have a top tab of their own (2026-11-17).
        _workflows.Pages.Add(SettingsPage());
        // A Help button on every tab, at the right of the tab headers (crcrewso, 2026-12-02: "inline with the tabs, but on
        // the right"), as Avalonia has it. Eto has no slot there, so each platform's own control gets it; anywhere else
        // it goes in a row above the tabs.
        Content = HelpBesideTabs()
            ? _workflows
            : new TableLayout(
                new TableRow(new TableLayout(new TableRow(new TableCell(null, true), _helpTop))),
                new TableRow(_workflows) { ScaleHeight = true }) { Padding = new Padding(0, 2, 6, 0), Spacing = new Size(0, 2) };

        // Command-line pre-fill and scripted run, the same path a click takes.
        var options = LaunchOptions.FromCommandLine();
        if (options.ReferenceFolder is not null) _referenceFolder.Text = options.ReferenceFolder;
        if (options.EvaluatedFolder is not null) _evaluatedFolder.Text = options.EvaluatedFolder;
        if (options.ReferenceAlias is not null) _referenceAlias.Text = options.ReferenceAlias;
        if (options.EvaluatedAlias is not null) _evaluatedAlias.Text = options.EvaluatedAlias;
        if (options.AddGamma) _criteria.Add(CriterionRow.From(DtaSpec.DefaultGamma));
        if (options.GpuFloat) _gpuFloat.Checked = true;
        if (options.BeamMatch is { } beamText && BeamMatchSettings.Parse(beamText) is { } beamSettings) _beamMatch = beamSettings;
        if (options.Match is { } match)
        {
            int at = MatchModes.Window.ToList().FindIndex(m => m.Strategy == match);
            if (at >= 0) _strategy.SelectedIndex = at;
            else { _hiddenStrategy = match; _strategy.SelectedIndex = -1; }
        }
        if (options.CanAutoRun)
        {
            Shown += async (_, _) =>
            {
                await RunAsync();
                if (options.ExportFolder is not null && _session is not null)
                {
                    var written = CsvReport.Write(_session, options.ExportFolder);
                    _status.Text = _session.Summary + " - wrote " + string.Join(" and ", written.Select(Path.GetFileName));
                }
                if (options.ShowGraphs) _tabs.SelectedPage = _graphsTab;
                _graphs.Apply(options);
                await ApplyScansAsync(options);
            };
        }
        else if (options.ShowGraphs || options.ScanFolder is not null)
        {
            Shown += async (_, _) =>
            {
                if (options.ShowGraphs) _tabs.SelectedPage = _graphsTab;
                _graphs.Apply(options);
                await ApplyScansAsync(options);
            };
        }
    }

    /// <summary>With a scans folder on the command line, opens the Doses vs scans tab, which runs when it has a doses folder.</summary>
    private async Task ApplyScansAsync(LaunchOptions options)
    {
        if (options.ScanFolder is null) return;
        _workflows.SelectedPage = _scansTab;
        await _scans.ApplyAsync(options);
    }

    private string? _lastPicked;
    private string? _lastExportFolder;

    /// <summary>
    /// Where a Browse dialog opens: the parent of this field's previous choice (crcrewso, 2026-11-08),
    /// else the parent of the other field's folder, else the last folder picked anywhere.
    /// </summary>
    private string? StartFor(string? own, string? other) =>
        DSC.Shared.ViewModels.MainViewModel.ParentOf(own)
        ?? DSC.Shared.ViewModels.MainViewModel.ParentOf(other)
        ?? _lastPicked;

    private string? PickFolder(string title, string? start)
    {
        // Eto's dialog is the platform's own folder dialog on every OS; Directory is its start folder.
        var dialog = new SelectFolderDialog { Title = title };
        if (start is not null) dialog.Directory = start;
        if (dialog.ShowDialog(this) != DialogResult.Ok) return null;
        _lastPicked = dialog.Directory;
        return dialog.Directory;
    }

    private Button BrowseButton(TextBox target, string title, TextBox other)
    {
        var button = new Button { Text = "Browse", ToolTip = target.ToolTip };
        button.Click += (_, _) =>
        {
            var picked = PickFolder(title, StartFor(target.Text, other.Text));
            if (picked is not null) target.Text = picked;
        };
        return button;
    }

    /// <summary>Switches to the 3D viewer: Doses vs doses, then its sub-tab.</summary>
    private void ShowViewer()
    {
        _workflows.SelectedIndex = 0;
        _tabs.SelectedPage = _viewerTab;
    }

    /// <summary>"View difference" on a result row opens its pair in the 3D viewer, with the row's criterion and maximum.</summary>
    /// <summary>The right-clicked result row's View difference, opening its pair in the 3D viewer.</summary>
    private IEnumerable<MenuItem> ViewDifferenceItems(object item)
    {
        // The row carries its pair's paths and maximum, so this works while the run goes on (crcrewso, 2026-11-30).
        if (item is not ResultRow { SourcePath: not null, TargetPath: not null } row) yield break;
        var view = new ButtonMenuItem { Text = "View difference" };
        view.Click += (_, _) =>
        {
            ShowViewer();
            _ = _viewer.ShowAsync(row);
        };
        yield return new SeparatorMenuItem();
        yield return view;
    }

    /// <summary>
    /// The criteria list with Add, Remove and Max: one line per criterion, its settings below for the one selected
    /// (crcrewso, 2026-11-30: the grid of columns was "a bit onerous"). A refused number is reported on the status line.
    /// </summary>
    private Control CriteriaPanel()
    {
        // A ListBox, not a one-column GridView: GTK squashed the grid's rows into each other.
        var list = _criteriaList;
        list.ItemTextBinding = Binding.Delegate<object, string>(o => o.ToString() ?? "");
        list.DataStore = _criteria;

        var tolerance = new TextBox { ToolTip = HelpText.Tolerance };
        var distance = new TextBox { ToolTip = HelpText.Distance };
        var threshold = new TextBox { ToolTip = HelpText.Threshold };
        var global = new ScopeDropDown(HelpText.Global, true);
        var gamma = new CheckBox { Text = "Gamma", ToolTip = HelpText.Gamma };
        var appliesTo = new DropDown { ToolTip = HelpText.AppliesTo };
        foreach (var b in Enum.GetValues<BeamsCompared>()) appliesTo.Items.Add(DisplayNames.Of(b));
        var editor = new TableLayout
        {
            Spacing = new Size(8, 6),
            Rows =
            {
                new TableRow(Caption("Dose difference %", HelpText.Tolerance), new TableCell(tolerance, true)),
                new TableRow(Caption("DTA mm", HelpText.Distance), new TableCell(distance, true)),
                new TableRow(Caption("Threshold %", HelpText.Threshold), new TableCell(threshold, true)),
                new TableRow(Caption("% of", HelpText.Global), new TableCell(global, true)),
                new TableRow(null, gamma),
                new TableRow(Caption("Applies to", HelpText.AppliesTo), new TableCell(appliesTo, true)),
            },
        };
        bool showing = false;
        CriterionRow? Selected() => list.SelectedValue as CriterionRow;
        void Show()
        {
            var r = Selected();
            editor.Visible = r is not null;
            if (r is null) return;
            showing = true;
            tolerance.Text = r.DoseDifferenceText; distance.Text = r.DistanceText; threshold.Text = r.ThresholdText;
            global.IsGlobal = r.Global; gamma.Checked = r.Gamma;
            appliesTo.SelectedIndex = Array.IndexOf(Enum.GetValues<BeamsCompared>(), r.AppliesTo);
            showing = false;
        }
        void Changed()
        {
            if (showing || Selected() is not { } r) return;
            if (r.Rejected is { } why) { r.Rejected = null; _status.Text = why; }
            // Reload the list so the edited line reads right, keeping the selection.
            int at = list.SelectedIndex;
            showing = true;
            list.DataStore = null;
            list.DataStore = _criteria;
            list.SelectedIndex = at;
            showing = false;
            Show();
        }
        // Numbers are taken when the box is left or Enter is pressed, so a half-typed "2." isn't refused.
        void Number(TextBox box, Action<CriterionRow, string> set)
        {
            void Take() { if (!showing && Selected() is { } r) { set(r, box.Text); Changed(); } }
            box.LostFocus += (_, _) => Take();
            box.KeyDown += (_, e) => { if (e.Key == Keys.Enter) Take(); };
        }
        Number(tolerance, (r, t) => r.DoseDifferenceText = t);
        Number(distance, (r, t) => r.DistanceText = t);
        Number(threshold, (r, t) => r.ThresholdText = t);
        global.SelectedIndexChanged += (_, _) => { if (!showing && Selected() is { } r) { r.Global = global.IsGlobal; Changed(); } };
        gamma.CheckedChanged += (_, _) => { if (!showing && Selected() is { } r) { r.Gamma = gamma.Checked == true; Changed(); } };
        appliesTo.SelectedIndexChanged += (_, _) =>
        {
            if (!showing && Selected() is { } r && appliesTo.SelectedIndex >= 0) { r.AppliesTo = Enum.GetValues<BeamsCompared>()[appliesTo.SelectedIndex]; Changed(); }
        };
        list.SelectedIndexChanged += (_, _) => { if (!showing) Show(); };
        Show();

        // As Avalonia's panel (UX15 C4): the list takes the height; the editor, Add and Remove side by side, and Max sit
        // below it, so they don't move when a criterion is chosen.
        var panel = new DynamicLayout { DefaultSpacing = new Size(8, 6) };
        panel.AddRow(new Label { Text = "Criteria", Font = SystemFonts.Bold() });
        panel.Add(list, yscale: true);
        panel.AddRow(editor);
        var add = new Button { Text = "Add" };
        var remove = new Button { Text = "Remove" };
        add.Click += (_, _) => { _criteria.Add(new CriterionRow()); list.SelectedIndex = _criteria.Count - 1; };
        remove.Click += (_, _) => { if (Selected() is { } r) _criteria.Remove(r); Show(); };
        panel.AddRow(new TableLayout(new TableRow(add, remove, null)) { Spacing = new Size(8, 0) });
        panel.AddRow(new Label { Text = "Global reference dose", ToolTip = HelpText.Maximum });
        panel.AddRow(_maximum);
        return panel;

        static Label Caption(string text, string tip) => new() { Text = text, VerticalAlignment = VerticalAlignment.Center, ToolTip = tip };
    }

    private void BuildResultsGrid()
    {
        _resultsGrid.DataStore = _rows;
        // Rows a header check flagged are tinted; the Checks cell's marker says the same without colour.
        _resultsGrid.CellFormatting += (_, e) =>
        {
            if (e.Item is ResultRow { Flagged: true }) e.BackgroundColor = FlagColor;
        };
        _onlyFlagged.CheckedChanged += (_, _) => ShowRows();
        // Each column sorts by its own key, numbers as numbers (crcrewso, 2026-11-30: "I can't sort the eto table").
        GridColumn Col(string header, string tip, Func<ResultRow, string> get, int width = 90, Func<ResultRow, IComparable?>? key = null)
        {
            var column = new GridColumn
            {
                HeaderText = header, HeaderToolTip = tip, Width = width, Sortable = true,
                DataCell = new TextBoxCell { Binding = Binding.Delegate(get) },
            };
            _sortKeys[column] = (header, key ?? get);
            return column;
        }
        _resultsGrid.Columns.Add(Col("Key", HelpText.Key, r => r.Key, 320));
        _resultsGrid.Columns.Add(Col("Criterion", HelpText.Criterion, r => r.Criterion.Label, 180));
        _resultsGrid.Columns.Add(Col("Ambiguous", HelpText.Ambiguous, r => r.WorstOf, 90, r => r.Candidates));
        _resultsGrid.Columns.Add(Col("Global ref. dose", HelpText.MaximumUsed, r => r.MaximumUsed ?? "", 140));
        _resultsGrid.Columns.Add(Col("Edge check", HelpText.EdgeCheck, r => r.EdgeCheck, 120));
        _resultsGrid.Columns.Add(Col("Checks", HelpText.Checks, r => r.ChecksDisplay, 300));
        _resultsGrid.Columns.Add(Col("Evaluated", HelpText.Compared, r => r.Compared.ToString("N0"), key: r => r.Compared));
        _resultsGrid.Columns.Add(Col("Failed", HelpText.Failed, r => r.Failed.ToString("N0"), key: r => r.Failed));
        _resultsGrid.Columns.Add(Col("Pass %", HelpText.PassRateDoses, r => r.PassRatePercent is { } p ? p.ToString("0.000") : "", key: r => r.PassRatePercent));
        _resultsGrid.Columns.Add(Col("Max γ", HelpText.MaxGammaDoses, r => r.MaxGamma is { } g ? g.ToString("0.00") : "", 60, r => r.MaxGamma));
        _resultsGrid.Columns.Add(Col("Ref. MU", HelpText.ReferenceMu, r => r.ReferenceMonitorUnits?.ToString("0.#") ?? "", 70, r => r.ReferenceMonitorUnits));
        _resultsGrid.Columns.Add(Col("Eval. MU", HelpText.EvaluatedMu, r => r.EvaluatedMonitorUnits?.ToString("0.#") ?? "", 70, r => r.EvaluatedMonitorUnits));
        _resultsGrid.Columns.Add(Col("s", HelpText.Seconds, r => r.ElapsedSeconds.ToString("0.0"), 50, r => r.ElapsedSeconds));
        _resultsGrid.Columns.Add(Col("Error", HelpText.Failure, r => r.Failure ?? "", 240));

        // Headers drag to reorder; the order and hidden columns are kept with the settings.
        foreach (var chooser in new[] { _resultColumns, _scans.Columns, _scanSets.Columns }) chooser.Changed += SaveSettings;
        Shown += (_, _) => _resultColumns.Ready();

        // A header click sorts by that column; a second click on it reverses. Eto 2.13 has no sort arrow, so the
        // header text carries one.
        _resultsGrid.ColumnHeaderClick += (_, e) =>
        {
            _sortDescending = e.Column == _sortColumn && !_sortDescending;
            _sortColumn = e.Column;
            foreach (var (column, (header, _)) in _sortKeys)
                column.HeaderText = column == _sortColumn ? header + (_sortDescending ? " ▼" : " ▲") : header;
            ShowRows();
        };
        // A sorted or filtered view is a copy, so it is rebuilt as a run adds rows: once per batch, not per row.
        _rows.CollectionChanged += (_, _) =>
        {
            if ((_sortColumn is null && _onlyFlagged.Checked != true) || _refreshQueued) return;
            _refreshQueued = true;
            Application.Instance.AsyncInvoke(() => { _refreshQueued = false; ShowRows(); });
        };
    }

    private readonly Dictionary<GridColumn, (string Header, Func<ResultRow, IComparable?> Key)> _sortKeys = new();
    private GridColumn? _sortColumn;
    private bool _sortDescending, _refreshQueued;

    private void WireEvents()
    {
        foreach (var m in MatchModes.Window) _strategy.Items.Add(m.Label);
        _strategy.SelectedIndex = 0;
        _strategy.SelectedIndexChanged += (_, _) => { if (_strategy.SelectedIndex >= 0) _hiddenStrategy = null; };
        _beamParameters.Click += (_, _) =>
        {
            var editor = new BeamMatchEditor(_beamMatch);
            if (!new BeamMatchDialog(editor).ShowModal(this)) return;
            _beamMatch = editor.ToSettings();
            _hiddenStrategy = null;
            _strategy.SelectedIndex = MatchModes.Window.ToList().FindIndex(m => m.Strategy == DoseMatchStrategy.BeamParameters);
            SaveSettings();
        };
        _run.Click += async (_, _) => await RunAsync();
        _match.Click += async (_, _) => await MatchAsync();
        _cancel.Click += (_, _) => _cancelSource?.Cancel();
        _clearResults.Click += (_, _) => ClearResults();
        _export.Click += (_, _) => Export();
    }

    // ---- Settings ----

    private void BuildSettings()
    {
        foreach (var m in Enum.GetValues<MaximumKind>()) _maximum.Items.Add(DisplayNames.Of(m));
        // CAX Max by default (crcrewso, 2026-11-18), as MainViewModel.
        _maximum.SelectedIndex = Array.IndexOf(Enum.GetValues<MaximumKind>(), MaximumKind.CaxMax);
        foreach (var e in EngineChoice.All) _engine.Items.Add(e.Label);
        foreach (int n in _threadCounts) _threads.Items.Add(n == CpuTopology.PhysicalCores ? $"{n} (recommended)" : n.ToString());

        foreach (var t in Enum.GetValues<AppTheme>()) _theme.Items.Add(t.ToString());

        ShowSettings(MachineSettings.Load(MachineSettings.DefaultPath, out var problem));
        if (problem is not null) _status.Text = problem;

        _engine.SelectedIndexChanged += (_, _) =>
        {
            _engineDescription.Text = EngineChoice.All[Math.Max(0, _engine.SelectedIndex)].Description;
            SaveSettings();
        };
        _threads.SelectedIndexChanged += (_, _) => SaveSettings();
        _pairsAtOnce.ValueChanged += (_, _) => SaveSettings();
        _partialTargetReads.CheckedChanged += (_, _) => SaveSettings();
        _readers.ValueChanged += (_, _) => SaveSettings();
        _pairsHeld.ValueChanged += (_, _) => SaveSettings();
        _algorithmNames.TextChanged += (_, _) => SaveSettings();
        _machineNames.TextChanged += (_, _) => SaveSettings();
        _energyNames.TextChanged += (_, _) => SaveSettings();
        _theme.SelectedIndexChanged += (_, _) => { ApplyTheme(SelectedTheme()); SaveSettings(); };
        foreach (var page in new Action<Action<bool>>[] { h => _scans.LayoutChosen += h, h => _scanSets.LayoutChosen += h })
            page(above => { _tableAbove = above; ApplyScansLayout(); SaveSettings(); });
        _gpuFloat.CheckedChanged += (_, _) => SaveSettings();
        foreach (var box in _metricBoxes.Values.Append(_iecHalfField))
            box.CheckedChanged += (_, _) => { if (_loadingSettings) return; ProfileMetricChoice.Current = MetricChoice(); SaveSettings(); };
        _help.Click += (_, _) => OpenHelp();
        _helpTop.Click += (_, _) => OpenHelp();
        // F1 anywhere opens the user guide (RD13).
        KeyDown += (_, e) => { if (e.Key == Keys.F1) { e.Handled = true; OpenHelp(); } };
        _resetSettings.Click += (_, _) =>
        {
            ShowSettings(MachineSettings.Defaults);
            SaveSettings();
            _status.Text = "Settings reset to the defaults.";
        };
    }

    /// <summary>The Settings tab's controls set to <paramref name="settings"/>, without saving, and its theme applied.</summary>
    private void ShowSettings(MachineSettings settings)
    {
        _loadingSettings = true;
        try
        {
            _engine.SelectedIndex = EngineChoice.All.ToList().FindIndex(e => e.Kind == settings.Engine);
            _engineDescription.Text = EngineChoice.For(settings.Engine).Description;
            _threads.SelectedIndex = Array.IndexOf(_threadCounts, MachineSettings.ListedThreads(_threadCounts, settings.Threads));
            _pairsAtOnce.Value = settings.PairsAtOnce ?? 0;
            _partialTargetReads.Checked = settings.PartialTargetReads;
            _readers.Value = settings.Readers;
            _pairsHeld.Value = settings.PairsHeld;
            _algorithmNames.Text = settings.AlgorithmTokens ?? AlgorithmTokens.Default.ToString();
            _machineNames.Text = settings.MachineNames ?? "";
            _energyNames.Text = settings.EnergyNames ?? "";
            _theme.SelectedIndex = Array.IndexOf(Enum.GetValues<AppTheme>(), settings.Theme);
            _tableAbove = settings.ScansLayout == ScansLayout.Above;
            _gpuFloat.Checked = settings.GpuFloat;
            _resultColumns.Load(settings.ResultsColumnOrder, settings.ResultsHiddenColumns);
            _beamMatch = BeamMatchSettings.Parse(settings.BeamMatch) ?? BeamMatchSettings.Default;
            _scans.Columns.Load(settings.ScanPairsColumnOrder, settings.ScanPairsHiddenColumns);
            _scanSets.Columns.Load(settings.ScanSetPairsColumnOrder, settings.ScanSetPairsHiddenColumns);
            var chosen = settings.MetricChoice();
            foreach (var (metric, box) in _metricBoxes) box.Checked = chosen.Shown.Contains(metric);
            _iecHalfField.Checked = chosen.Banding == IecBanding.HalfField;
        }
        finally { _loadingSettings = false; }
        ProfileMetricChoice.Current = MetricChoice();
        ApplyTheme(settings.Theme);
        ApplyScansLayout();
    }

    /// <summary>A Results column's own name; its header text may carry a sort arrow.</summary>
    private string ColumnName(GridColumn column) => _sortKeys.TryGetValue(column, out var k) ? k.Header : column.HeaderText ?? "";

    /// <summary>Both scans tabs follow the Table choice made in either (UX6, UX17).</summary>
    private void ApplyScansLayout()
    {
        _scans.SetLayout(_tableAbove);
        _scanSets.SetLayout(_tableAbove);
    }

    private AppTheme SelectedTheme() => Enum.GetValues<AppTheme>()[Math.Max(0, _theme.SelectedIndex)];

    /// <summary>
    /// Puts a native Help button at the right end of the main tabs' header strip: GTK's notebook has a slot for it (its
    /// action widget); WPF's tab control has none, so the button is drawn over its top-right corner by an adorner, which
    /// leaves Eto's layout alone. False where neither applies.
    /// </summary>
    private bool HelpBesideTabs()
    {
#if WINDOWS
        if (_workflows.ControlObject is not System.Windows.Controls.TabControl tabs) return false;
        var button = new System.Windows.Controls.Button
        {
            Content = "Help (F1)", ToolTip = HelpText.OpenHelp, Padding = new System.Windows.Thickness(8, 1, 8, 1),
        };
        button.Click += (_, _) => OpenHelp();
        bool added = false;
        tabs.Loaded += (_, _) =>
        {
            if (added || System.Windows.Documents.AdornerLayer.GetAdornerLayer(tabs) is not { } layer) return;
            layer.Add(new HelpAdorner(tabs, button));
            added = true;
        };
        return true;
#else
        if (_workflows.ControlObject is not Gtk.Notebook notebook) return false;
        var button = new Gtk.Button("Help (F1)") { TooltipText = HelpText.OpenHelp };
        button.Clicked += (_, _) => OpenHelp();
        button.ShowAll();
        notebook.SetActionWidget(button, Gtk.PackType.End);
        return true;
#endif
    }

#if WINDOWS
    /// <summary>Holds the Help button at the top right of the tab control, over the end of its header strip.</summary>
    private sealed class HelpAdorner : System.Windows.Documents.Adorner
    {
        private readonly System.Windows.Controls.Button _button;
        private readonly System.Windows.Media.VisualCollection _children;

        public HelpAdorner(System.Windows.UIElement tabs, System.Windows.Controls.Button button) : base(tabs)
        {
            _button = button;
            _children = new System.Windows.Media.VisualCollection(this) { button };
        }

        protected override int VisualChildrenCount => _children.Count;

        protected override System.Windows.Media.Visual GetVisualChild(int index) => _children[index];

        protected override System.Windows.Size MeasureOverride(System.Windows.Size constraint)
        {
            _button.Measure(constraint);
            return AdornedElement.RenderSize;
        }

        protected override System.Windows.Size ArrangeOverride(System.Windows.Size finalSize)
        {
            var size = _button.DesiredSize;
            _button.Arrange(new System.Windows.Rect(Math.Max(0, finalSize.Width - size.Width - 4), 2, size.Width, size.Height));
            return finalSize;
        }
    }
#endif

#if !WINDOWS
    private static (string Name, bool PreferDark)? s_systemTheme;

    /// <summary>A GTK 3 theme by that name is installed (or is GTK's built-in Adwaita).</summary>
    private static bool ThemeInstalled(string name)
    {
        if (name == "Adwaita") return true;
        string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        string dataHome = Environment.GetEnvironmentVariable("XDG_DATA_HOME") is { Length: > 0 } h ? h : Path.Combine(home, ".local", "share");
        string dataDirs = Environment.GetEnvironmentVariable("XDG_DATA_DIRS") is { Length: > 0 } d ? d : "/usr/local/share:/usr/share";
        var roots = new[] { Path.Combine(dataHome, "themes"), Path.Combine(home, ".themes") }
            .Concat(dataDirs.Split(':', StringSplitOptions.RemoveEmptyEntries).Select(x => Path.Combine(x, "themes")));
        return roots.Any(r => Directory.Exists(Path.Combine(r, name, "gtk-3.0")));
    }
#endif

    /// <summary>
    /// The theme on GTK. Many themes are dark by name (adw-gtk3-dark, Breeze-Dark) and ignore GTK's dark preference, so
    /// Dark and Light switch to the installed twin; with no twin, the built-in Adwaita and the preference do it. System
    /// restores what GTK had at start. WPF has no supported switch in Eto, so on Windows the window keeps following
    /// Windows (the Settings tab says so).
    /// </summary>
    private static void ApplyTheme(AppTheme theme)
    {
#if !WINDOWS
        var gtk = Gtk.Settings.Default;
        s_systemTheme ??= (gtk.ThemeName ?? "Adwaita", gtk.ApplicationPreferDarkTheme);
        var (system, systemDark) = s_systemTheme.Value;
        if (theme == AppTheme.System)
        {
            gtk.ThemeName = system;
            gtk.ApplicationPreferDarkTheme = systemDark;
            return;
        }
        bool dark = theme == AppTheme.Dark;
        string light = system.EndsWith("-dark", StringComparison.OrdinalIgnoreCase) ? system[..^5] : system;
        string? twin = dark
            ? new[] { light + "-dark", light + "-Dark" }.FirstOrDefault(ThemeInstalled)
            : ThemeInstalled(light) ? light : null;
        gtk.ThemeName = twin ?? (dark ? "Adwaita" : ThemeInstalled(light) ? light : "Adwaita");
        gtk.ApplicationPreferDarkTheme = dark;
#endif
    }

    /// <summary>The Algorithm names setting, or the default list when it doesn't parse (the status line says why).</summary>
    /// <summary>The Machine names setting, or none when it doesn't parse (the status line says why).</summary>
    private NameAliases ParsedMachineNames()
    {
        try { return NameAliases.Parse(_machineNames.Text); }
        catch (FormatException ex) { _status.Text = $"Machine names not understood, so none are used: {ex.Message}"; return NameAliases.None; }
    }

    private NameAliases ParsedEnergyNames()
    {
        try { return NameAliases.Parse(_energyNames.Text); }
        catch (FormatException ex) { _status.Text = $"Energy names not understood, so none are used: {ex.Message}"; return NameAliases.None; }
    }

    private AlgorithmTokens ParsedAlgorithmNames()
    {
        try { return AlgorithmTokens.Parse(_algorithmNames.Text); }
        catch (FormatException ex) { _status.Text = $"Algorithm names not understood, using the default list: {ex.Message}"; return AlgorithmTokens.Default; }
    }

    private MachineSettings CurrentSettings()
    {
        int threads = _threadCounts[Math.Max(0, _threads.SelectedIndex)];
        return new MachineSettings
        {
            Engine = EngineChoice.All[Math.Max(0, _engine.SelectedIndex)].Kind,
            Threads = threads == CpuTopology.PhysicalCores ? null : threads,
            PairsAtOnce = _pairsAtOnce.Value > 0 ? (int)_pairsAtOnce.Value : null,
            PartialTargetReads = _partialTargetReads.Checked == true,
            Readers = (int)_readers.Value,
            PairsHeld = Math.Max(1, (int)_pairsHeld.Value),
            AlgorithmTokens = _algorithmNames.Text == AlgorithmTokens.Default.ToString() ? null : _algorithmNames.Text,
            MachineNames = string.IsNullOrWhiteSpace(_machineNames.Text) ? null : _machineNames.Text,
            EnergyNames = string.IsNullOrWhiteSpace(_energyNames.Text) ? null : _energyNames.Text,
            Theme = SelectedTheme(),
            ScansLayout = _tableAbove ? ScansLayout.Above : ScansLayout.Beside,
            GpuFloat = _gpuFloat.Checked == true,
            ResultsColumnOrder = _resultColumns.Order,
            ResultsHiddenColumns = _resultColumns.Hidden,
            ScanPairsColumnOrder = _scans.Columns.Order,
            ScanPairsHiddenColumns = _scans.Columns.Hidden,
            ScanSetPairsColumnOrder = _scanSets.Columns.Order,
            ScanSetPairsHiddenColumns = _scanSets.Columns.Hidden,
            ProfileMetrics = MachineSettings.MetricsToSave(MetricChoice().Shown),
            IecBanding = _iecHalfField.Checked == true ? IecBanding.HalfField : IecBanding.FullField,
            BeamMatch = _beamMatch.Format() == BeamMatchSettings.Default.Format() ? null : _beamMatch.Format(),
        };
    }

    /// <summary>The machine settings with the comparison's Max and GPU precision.</summary>
    private RunSettings RunSettings() => CurrentSettings().ToRun(Enum.GetValues<MaximumKind>()[Math.Max(0, _maximum.SelectedIndex)],
        _gpuFloat.Checked == true ? GpuPrecision.Float : GpuPrecision.Double);

    private void SaveSettings()
    {
        if (_loadingSettings) return;
        try { CurrentSettings().Save(MachineSettings.DefaultPath); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { _status.Text = $"Settings not saved: {ex.Message}"; }
    }

    private TabPage SettingsPage()
    {
        // A label shows its setting's hover text too (crcrewso, 2026-12-02).
        Label L(string text, Control setting) => new() { Text = text, VerticalAlignment = VerticalAlignment.Center, ToolTip = setting.ToolTip };
        // A row each, labels 160 wide and each control at its own width, as Avalonia's (UX15 C3): in one table the engine's
        // description widened the whole column and every control with it.
        var table = new DynamicLayout { DefaultSpacing = new Size(12, 8) };
        void Row(Control? label, Control control) =>
            table.AddRow(new TableLayout(new TableRow(new TableCell(label ?? new Label()) , control, new TableCell(null, true))) { Spacing = new Size(12, 0) });
        Label W(Label label) { label.Width = 160; return label; }
        _engineDescription.Width = 560;
        Row(W(L("Engine", _engine)), _engine);
        Row(W(new Label()), _engineDescription);
        Row(W(L("Threads", _threads)), _threads);
        Row(W(L("Pairs at once", _pairsAtOnce)), _pairsAtOnce);
        Row(W(L("Evaluated box only", _partialTargetReads)), _partialTargetReads);
        Row(W(L("Readers", _readers)), _readers);
        Row(W(L("Held", _pairsHeld)), _pairsHeld);
        Row(W(L("Theme", _theme)), _theme);
        if (OperatingSystem.IsWindows())
            Row(W(new Label()), new Label { Text = "Saved, but this window follows Windows' own setting; the Avalonia window applies it.", Wrap = WrapMode.Word, TextColor = Colors.Gray, Width = 560 });
        var layout = new DynamicLayout { Padding = new Padding(12), DefaultSpacing = new Size(8, 10) };
        layout.AddRow(new Label { Text = "Settings for this machine. They change how fast a comparison runs, never its counts, and are kept for this user on this machine.", Wrap = WrapMode.Word, Width = 720 });
        layout.AddRow(table);
        // GPU float moved here from beside Max (crcrewso, 2026-11-17); not a machine setting, as the label says.
        layout.AddRow(new Label { Text = "Graphics-card precision", Font = SystemFonts.Bold() });
        layout.AddRow(new Label { Text = HelpText.GpuFloatSection, Wrap = WrapMode.Word, Width = 720 });
        layout.AddRow(new TableLayout(new TableRow(_gpuFloat, null)));
        layout.AddRow(new Label { Text = "Pairing", Font = SystemFonts.Bold() });
        layout.AddRow(new Label { Text = DSC.Shared.HelpText.PairingSection, Wrap = WrapMode.Word, Width = 720 });
        layout.AddRow(new TableLayout(new TableRow(W(L("Algorithm names", _algorithmNames)), _algorithmNames, new TableCell(null, true)),
            new TableRow(W(L("Machine names", _machineNames)), _machineNames, new TableCell(null, true)),
            new TableRow(W(L("Energy names", _energyNames)), _energyNames, new TableCell(null, true))) { Spacing = new Size(12, 8) });
        layout.AddRow(new Label { Text = "Profile metrics", Font = SystemFonts.Bold() });
        layout.AddRow(new Label { Text = HelpText.ProfileMetricsSettings, Wrap = WrapMode.Word, Width = 720 });
        var metrics = new TableLayout { Spacing = new Size(24, 4) };
        var boxes = ProfileMetricChoice.Metrics.Select(m => _metricBoxes[m.Metric]).ToArray();
        for (int i = 0; i < boxes.Length; i += 2)
            metrics.Rows.Add(new TableRow(boxes[i], i + 1 < boxes.Length ? boxes[i + 1] : null, null));
        layout.AddRow(metrics);
        layout.AddRow(new TableLayout(new TableRow(_iecHalfField, null)));
        layout.AddRow(new Label { Text = "Kept in " + MachineSettings.DefaultPath, Wrap = WrapMode.Word, Width = 720 });
        layout.AddRow(new TableLayout(new TableRow(_resetSettings, _help, null)) { Spacing = new Size(8, 0) });
        layout.Add(null, yscale: true);
        // Scrolls: the profile metrics' account runs past a short window (2026-12-04).
        return new TabPage(new Scrollable { Content = layout, Border = BorderType.None, ExpandContentWidth = true }) { Text = "Settings" };
    }

    /// <summary>All rows (live while a run adds them), or a sorted copy, of all or of the flagged ones.</summary>
    /// <summary>The plan and criterion lists from the rows, keeping ticks; after a run ends or is cleared.</summary>
    private void FillResultFilters()
    {
        _planFilter.List.SetChoices(DoseRows.Plans(_rows));
        _criterionFilter.List.SetChoices(DoseRows.Criteria(_rows));
        _planFilter.Enabled = _criterionFilter.Enabled = _rows.Count > 0;
    }

    private void ShowRows()
    {
        var words = DSC.Shared.Graphs.ScanRows.Words(_resultFind.Text);
        bool filtered = _onlyFlagged.Checked == true || _planFilter.List.Checked is not null || _criterionFilter.List.Checked is not null
            || _resultShow.SelectedIndex > 0 || words.Length > 0;
        IEnumerable<ResultRow> rows = !filtered ? _rows : _rows.Where(r => DoseRows.Keeps(r, _planFilter.List.Checked, _criterionFilter.List.Checked,
            _resultShow.SelectedValue as string, words, _onlyFlagged.Checked == true)).ToList();
        if (_sortColumn is not null && _sortKeys.TryGetValue(_sortColumn, out var sort))
        {
            // Empty cells last either way; ties keep the run's order.
            // Text as shown, numbers within it as numbers (crcrewso, 2026-12-02: "sortable by the display string").
            var withKey = rows.Select(r => (Row: r, Key: sort.Key(r) is string s ? DSC.Library.Profiles.NaturalOrder.Key(s) : sort.Key(r))).ToList();
            var keyed = withKey.Where(p => p.Key is not null);
            var order = Comparer<IComparable?>.Create((a, b) => a is string x && b is string y
                ? StringComparer.OrdinalIgnoreCase.Compare(x, y) : Comparer<IComparable?>.Default.Compare(a, b));
            rows = (_sortDescending ? keyed.OrderByDescending(p => p.Key, order) : keyed.OrderBy(p => p.Key, order))
                .Concat(withKey.Where(p => p.Key is null)).Select(p => p.Row);
        }
        var shown = _sortColumn is null && !filtered ? (IList<ResultRow>)_rows : rows.ToList();
        _resultsGrid.DataStore = shown;
        _resultsListed.Text = _rows.Count == 0 ? "" : HelpText.Listed(shown.Count, _rows.Count, "row");
    }

    /// <summary>The run as the controls describe it, for a run or a preview.</summary>
    private ComparisonRequest BuildRequest()
    {
        var strategy = _hiddenStrategy ?? MatchModes.Window[Math.Max(0, _strategy.SelectedIndex)].Strategy;
        var run = RunSettings();
        return new ComparisonRequest(
            _referenceFolder.Text, _evaluatedFolder.Text, _referenceAlias.Text, _evaluatedAlias.Text,
            _criteria.Select(c => c.ToSpec()).ToList(), strategy,
            DegreeOfParallelism: run.PairsAtOnce, Maximum: run.Maximum, Comparer: run.ComparerOrDefault,
            PartialTargetReads: run.PartialTargetReads, Queue: run.Queue,
            ReferenceAlgorithm: string.IsNullOrWhiteSpace(_referenceAlgorithm.Text) ? null : _referenceAlgorithm.Text,
            EvaluatedAlgorithm: string.IsNullOrWhiteSpace(_evaluatedAlgorithm.Text) ? null : _evaluatedAlgorithm.Text,
            Algorithms: ParsedAlgorithmNames(), BeamMatch: _beamMatch, MachineNames: ParsedMachineNames(), EnergyNames: ParsedEnergyNames());
    }

    /// <summary>
    /// Match without comparing (crcrewso, 2026-11-30): the pairs and the rows a run would give, and what doesn't pair,
    /// in the Unmatched tab. The last run's rows are left as they were.
    /// </summary>
    private async Task MatchAsync()
    {
        if (!Directory.Exists(_referenceFolder.Text) || !Directory.Exists(_evaluatedFolder.Text)) { _status.Text = "Both folders must exist."; return; }
        if (_criteria.Count == 0) { _status.Text = "Add at least one criterion."; return; }
        SetRunning(true);
        _cancelSource = new CancellationTokenSource();
        var token = _cancelSource.Token;
        try
        {
            var request = BuildRequest();
            var progress = new Progress<string>(line => Application.Instance.AsyncInvoke(() => _status.Text = line));
            var preview = await Task.Run(() => ComparisonRunner.Preview(request, progress, token), token);
            FillUnmatched(preview.Match);
            _status.Text = preview.Summary;
        }
        catch (OperationCanceledException) { _status.Text = "Cancelled."; }
        catch (Exception ex) { _status.Text = $"Failed: {ex.GetType().Name}: {ex.Message}"; }
        finally
        {
            _cancelSource.Dispose();
            _cancelSource = null;
            SetRunning(false);
        }
    }

    private async Task RunAsync()
    {
        if (!Directory.Exists(_referenceFolder.Text) || !Directory.Exists(_evaluatedFolder.Text))
        {
            _status.Text = "Both folders must exist.";
            return;
        }
        if (_criteria.Count == 0)
        {
            _status.Text = "Add at least one criterion.";
            return;
        }

        SetRunning(true);
        _rows.Clear();
        _onlyFlagged.Checked = false;
        FillResultFilters();
        FillUnmatched(null);
        _planFindings.Items.Clear();
        _log.Text = "";
        _session = null;
        _graphs.SetSession(null);
        _cancelSource = new CancellationTokenSource();

        var request = BuildRequest();

        // Application.Instance.Invoke is Eto's way back to the UI thread from the runner's worker.
        var progress = new Progress<string>(line => Application.Instance.Invoke(() =>
        {
            _log.Append(line + Environment.NewLine, scrollToCursor: true);
            _status.Text = line;
        }));

        // Rows as pairs finish (D30), replaced by the final ordered set when the run ends.
        var live = new RowBatcher<ResultRow>(_rows, post: a => Application.Instance.AsyncInvoke(a))
            { Flushed = n => _status.Text = $"Comparing: {n} result row(s) so far" };

        try
        {
            var session = await ComparisonRunner.RunAsync(request, progress, _cancelSource.Token, live.Progress);
            live.Stop();
            _rows.Clear();
            foreach (var row in session.Rows) _rows.Add(row);
            FillUnmatched(session.Match);
            foreach (var line in session.PlanFindings) _planFindings.Items.Add(line);
            _session = session;
            _graphs.SetSession(session);
            _status.Text = session.Summary;
        }
        catch (OperationCanceledException)
        {
            live.Stop();
            _status.Text = $"Cancelled. The {_rows.Count} row(s) shown are the pairs finished before it stopped; nothing was exported.";
        }
        catch (Exception ex)
        {
            live.Stop();
            _status.Text = $"Failed: {ex.GetType().Name}: {ex.Message}";
        }
        finally
        {
            SetRunning(false);
            FillResultFilters();   // also after a cancel, for the rows finished
            ShowRows();
            _cancelSource.Dispose();
            _cancelSource = null;
        }
    }

    private void Export()
    {
        if (_session is null) return;
        var folder = PickFolder("Folder for the spreadsheet", StartFor(_lastExportFolder, _referenceFolder.Text));
        if (folder is null) return;
        _lastExportFolder = folder;
        var written = CsvReport.Write(_session, folder);
        _status.Text = "Wrote " + string.Join(" and ", written.Select(Path.GetFileName));
    }

    /// <summary>The last run's results gone, as the scans tabs' Clear (UX15 C6); the folders and criteria stay.</summary>
    private void ClearResults()
    {
        _rows.Clear();
        _onlyFlagged.Checked = false;
        FillUnmatched(null);
        _planFindings.Items.Clear();
        _log.Text = "";
        _session = null;
        _graphs.SetSession(null);
        FillResultFilters();
        ShowRows();
        SetRunning(false);
        _status.Text = "Cleared. The folders and criteria stay, ready to run again.";
    }

    private void SetRunning(bool running)
    {
        _clearResults.Enabled = !running;
        _run.Enabled = !running;
        _match.Enabled = !running;
        _cancel.Enabled = running;
        _export.Enabled = !running && _session is not null;
        _progress.Visible = running;
    }

    /// <summary>The user guide in the browser, at the part for the tab shown (RD13).</summary>
    private void OpenHelp()
    {
        try
        {
            var url = DSC.Shared.Help.HelpServer.Shared.UrlFor(DSC.Shared.Help.HelpServer.SectionFor(_workflows.SelectedPage?.Text, _tabs.SelectedPage?.Text));
            Application.Instance.Open(url.AbsoluteUri);
        }
        catch (Exception ex) when (ex is System.Net.HttpListenerException or InvalidOperationException) { }
    }
}
