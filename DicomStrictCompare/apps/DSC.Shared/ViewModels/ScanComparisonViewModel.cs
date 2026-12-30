using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DSC.Library.Profiles;
using DSC.Plots;
using DSC.Shared.Graphs;
using DSC.Shared.Logging;

namespace DSC.Shared.ViewModels;

/// <summary>
/// The Doses vs scans tab (crcrewso, 2026-11-17: separate the folders of dose versus dose from those of dose versus
/// scans). Its own doses and scans folders, its own one-dimensional criterion, and a run of the library's batch
/// (<see cref="ProfileBatch"/>, as <c>DSC.Profiles</c> runs it) over every scan and every dose it pairs with. The rows
/// are filtered on screen; the chosen row's figure is <see cref="SelectedResult"/>, which the view draws with
/// <see cref="ProfilePlot"/>; exporting writes the files <c>DSC.Profiles</c> writes. Knows nothing about controls.
/// </summary>
public sealed partial class ScanComparisonViewModel : ObservableObject
{
    private readonly Func<string, string?, Task<string?>> _pickFolder;
    private IReadOnlyList<ScanPairRow> _all = Array.Empty<ScanPairRow>();
    /// <summary>Every pair compared, the ignored and outdated among them; <see cref="_shown"/> is the same with those set apart.</summary>
    private ProfileBatchResult? _result;
    private ProfileBatchResult? _shown;
    private IReadOnlyList<ScanPairRow> _ignoredRows = Array.Empty<ScanPairRow>();
    private IReadOnlyList<ScanPairRow> _outdatedRows = Array.Empty<ScanPairRow>();
    private IgnoredPairs _ignored = IgnoredPairs.Empty;
    private RunInputs? _ran;
    private readonly AppLog _logFile;
    /// <summary>The lines of the run whose rows are shown, for its export.</summary>
    private RunLog? _runLog;
    private CancellationTokenSource? _cancel;
    private string? _offeredDoses;
    private readonly LastFolders _folders;

    /// <summary>What a run was given, kept for the export and the plot labels.</summary>
    private sealed record RunInputs(string Doses, string Scans, string? PlanFilter, string? ExcludeFolders, ProfileComparisonOptions Options,
        string DosesAlias, string ScansAlias)
    {
        /// <summary>The export's name: the two sides and when they were compared.</summary>
        public string Stem { get; } = ExportFolder.Stem(DosesAlias, ScansAlias, DateTime.UtcNow);
        public ProfilePlotLabels Sides { get; } = ProfilePlotLabels.Sides(ScansAlias, DosesAlias);
    }

    /// <summary>
    /// Shows the header-fix form and says what the person chose; set by the window. Unset, Fix header does nothing.
    /// </summary>
    public Func<HeaderFixViewModel, Task<HeaderFixOutcome>>? EditHeaderFix { get; set; }

    private bool CanFixHeader(ScanPairRow? row) => (row ?? SelectedRow) is not null && !IsRunning && _ran is not null;

    /// <summary>
    /// Opens the header-fix form for a row's scan (the selected row's by default) and saves the answer in the scans
    /// folder's fixes file, then recalculates the scans it touches (MP3).
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanFixHeader))]
    private async Task FixHeaderAsync(ScanPairRow? row)
    {
        row ??= SelectedRow;
        if (row is null || _ran is null || EditHeaderFix is null) return;
        var (fixes, problem) = ScanRows.LoadFixes(_ran.Scans);
        if (fixes is null) { Status = problem!; return; }
        var form = HeaderFixViewModel.For(row, _ran.Scans, fixes, ScanRows.ScansInFile(_result!, row.Pair.Scan.File));
        form.ApplyNow = () => AnswerAsync(fixes, form, HeaderFixOutcome.Save);
        var outcome = await EditHeaderFix(form);
        if (outcome == HeaderFixOutcome.Save && form.AlreadyApplied) return;   // Apply did it; nothing changed since
        await AnswerAsync(fixes, form, outcome);
    }

    /// <summary>
    /// Removes the header fix a row's scan has, from its right-click menu (crcrewso, 2026-12-21: "remove fix should also be
    /// available as a right click"): the scan's own, or the file's when that's the one it has; then recalculates, as the
    /// form's Remove fix does.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanFixHeader))]
    private async Task RemoveHeaderFixAsync(ScanPairRow? row)
    {
        row ??= SelectedRow;
        if (row?.Pair.Scan.HeaderFix is not { } fix || _ran is null || _result is null) return;
        var (fixes, problem) = ScanRows.LoadFixes(_ran.Scans);
        if (fixes is null) { Status = problem!; return; }
        var form = HeaderFixViewModel.For(row, _ran.Scans, fixes, ScanRows.ScansInFile(_result, row.Pair.Scan.File));
        form.WholeFile = fix.Scan is null;
        await AnswerAsync(fixes, form, HeaderFixOutcome.Remove);
    }

    /// <summary>Saves or removes the form's fix and recalculates the scans it touches: Save, Remove, and Apply (which leaves the form open).</summary>
    private async Task AnswerAsync(ScanHeaderFixes fixes, HeaderFixViewModel form, HeaderFixOutcome outcome)
    {
        var (said, changed) = ScanRows.Answer(fixes, form, outcome);
        if (said is not null) Status = said;
        if (!changed || _result is null || _ran is not { } ran) return;
        // The fix takes effect at once: its scan, or its file's, is recalculated with the run's own inputs (MP3).
        var affected = ScanRows.FixedScans(ran.Scans, form, outcome);
        _rescore?.Cancel();
        IsRunning = true;
        try
        {
            var merged = await Task.Run(() => ScanRows.Recalculate(_result, ran.Doses, ran.Scans, ran.PlanFilter, ran.ExcludeFolders, ran.Options, affected));
            SetResult(merged, ran.Doses, ran.Scans, ran.PlanFilter, ran.ExcludeFolders, ran.Options, ran.DosesAlias, ran.ScansAlias);
            SelectedRow = Rows.FirstOrDefault(r => affected(r.Pair.Scan)) ?? SelectedRow;   // stay on the scan just fixed
            int n = _all.Count(r => affected(r.Pair.Scan));
            Status = $"{said} Recalculated: {n} pair(s).{ScanRows.UnpairedAfterFix(merged, affected)} " + Status;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or InvalidOperationException)
        {
            Status = $"{said} It couldn't be recalculated ({ex.Message}); run again to apply it.";
            _runLog?.Failed("Recalculating after a header fix", ex);
        }
        finally { IsRunning = false; }
    }

    private bool CanIgnore(ScanPairRow? row) => (row ?? SelectedRow) is not null && !IsRunning && _ran is not null;

    /// <summary>
    /// Leaves a problematic pair out of the table, the counts and the exports (UX26, crcrewso 2026-12-21), or brings an ignored
    /// one back, and keeps that in the scans folder for the next run. Nothing is compared again.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanIgnore))]
    private async Task ToggleIgnoredAsync(ScanPairRow? row)
    {
        row ??= SelectedRow;
        if (row is null || _ran is not { } ran || _result is not { } result) return;
        var pair = IgnoredPair.Of(row.Pair, ran.Scans);
        var (ignored, problem) = await Task.Run(() => ScanRows.ChangeIgnored(ran.Scans, pair, !row.Ignored));
        if (ignored is null) { Status = problem!; return; }
        if (!ReferenceEquals(result, _result) || IsRunning) return;   // a run started meanwhile reads the file itself
        int at = Rows.IndexOf(row);
        _ignored = ignored;
        SetResult(result, ran.Doses, ran.Scans, ran.PlanFilter, ran.ExcludeFolders, ran.Options, ran.DosesAlias, ran.ScansAlias);
        if (at >= 0 && Rows.Count > 0) SelectedRow = Rows[Math.Min(at, Rows.Count - 1)];   // the next pair, not the top of the table
        Status = (row.Ignored ? "Back in the table: " : "Ignored (Show, Ignored brings it back): ") + $"{row.Scan} with {row.DoseFile}" + ". " + Status;
    }

    public ScanComparisonViewModel(Func<string, string?, Task<string?>> pickFolder, AppLog? logFile = null, LastFolders? folders = null)
    {
        _logFile = logFile ?? AppLog.None;
        _pickFolder = pickFolder;
        _folders = folders ?? new LastFolders();
        EnergyFilter.Changed += OnEnergiesChanged;
        FieldFilter.Changed += (_, _) => Refilter();
        AlgorithmFilter.Changed += (_, _) => Refilter();
        ChamberFilter.Changed += (_, _) => Refilter();
    }

    public string ConventionNote => ScanRows.ConventionNote;
    public IReadOnlyList<ProfileTest> Tests => ScanRows.Tests;
    /// <summary>The two sides, by their aliases (crane, 2026-12-29), so the choice reads as the figure does.</summary>
    public IReadOnlyList<ReferenceChoice> References { get; } = ScanRows.References.Select(r => new ReferenceChoice(r)).ToArray();
    public ReferenceChoice ReferenceChoice { get => References.First(r => r.Value == Reference); set { if (value is not null) Reference = value.Value; } }
    partial void OnScansAliasChanged(string value) => NameReferences();
    partial void OnDosesAliasChanged(string value) => NameReferences();
    private void NameReferences()
    {
        foreach (var r in References)
            r.Name = r.Value == ProfileReference.Measured ? ScanRows.NullIfBlank(ScansAlias) ?? ProfileBatchReport.DefaultScansAlias
                : ScanRows.NullIfBlank(DosesAlias) ?? ProfileBatchReport.DefaultDosesAlias;
    }
    public IReadOnlyList<string> PlotFormats => ScanRows.PlotFormats;
    public IReadOnlyList<PlotSelection> PlotSelections => ScanRows.PlotSelections;
    public IReadOnlyList<string> Shows => ScanRows.Shows;

    // ---- inputs ----
    [ObservableProperty] private string _dosesFolder = "";
    /// <summary>The sides' names in the figure and export, as the other tabs have (crcrewso, 2026-12-29: "calculated vs measured").</summary>
    [ObservableProperty] private string _dosesAlias = ProfileBatchReport.DefaultDosesAlias;
    [ObservableProperty] private string _scansAlias = ProfileBatchReport.DefaultScansAlias;
    [ObservableProperty] private string _scansFolder = "";
    partial void OnScansFolderChanged(string value) => FixesLight.Look(value);
    /// <summary>The scans folder's header fixes file: there or not, and what the run made of it.</summary>
    public HeaderFixesLight FixesLight { get; } = new();
    [ObservableProperty] private string _planFilter = "";
    [ObservableProperty] private string _excludeFolders = "";
    /// <summary>Leaves out scans measured again later (<see cref="RepeatedScans"/>); without it they are flagged. Nothing is compared again.</summary>
    [ObservableProperty] private bool _newestOnly;
    partial void OnNewestOnlyChanged(bool value)
    {
        if (_ran is not { } ran || _result is not { } result || IsRunning) return;
        SetResult(result, ran.Doses, ran.Scans, ran.PlanFilter, ran.ExcludeFolders, ran.Options, ran.DosesAlias, ran.ScansAlias);
    }

    // The criterion: 1%/1 mm gamma, measurement as reference, by default (crcrewso, 2026-11-15: "1% or tighter for
    // analysis and validation").
    [ObservableProperty] private double _dosePercent = 1;
    [ObservableProperty] private double _distanceMm = 1;
    [ObservableProperty] private ProfileTest _test = ProfileTest.Gamma;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(ReferenceChoice))] private ProfileReference _reference = ProfileReference.Measured;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(Scope))] private bool _local;
    public string Scope { get => DisplayNames.Scope(!Local); set => Local = value == DisplayNames.Local; }
    public IReadOnlyList<string> ScopeChoices => DisplayNames.ScopeChoices;
    [ObservableProperty] private double _thresholdPercent = 10;
    [ObservableProperty] private bool _depthShift;
    /// <summary>Scale each session's curves by its PDD at dmax (MP7, crcrewso 2026-12-04).</summary>
    [ObservableProperty] private bool _scaleBySession;
    /// <summary>A pair passes when at least this % of its tested points pass (crcrewso, 2026-11-30: 95%).</summary>
    [ObservableProperty] private double _passRatePercent = 95;

    /// <summary>The tab's folders, names, filters and criterion, kept for the next start; null for a starting value.</summary>
    internal LastDosesVsScans LastUsed
    {
        get => new()
        {
            DosesFolder = Last.Unless(DosesFolder, ""), ScansFolder = Last.Unless(ScansFolder, ""),
            DosesAlias = Last.Unless(DosesAlias, ProfileBatchReport.DefaultDosesAlias), ScansAlias = Last.Unless(ScansAlias, ProfileBatchReport.DefaultScansAlias),
            PlanFilter = Last.Unless(PlanFilter, ""), Reference = Last.Unless(Reference, ProfileReference.Measured), ScaleBySession = Last.Unless(ScaleBySession, false),
            ExcludeFolders = Last.Unless(ExcludeFolders, ""), NewestOnly = Last.Unless(NewestOnly, false), DosePercent = Last.Unless(DosePercent, 1), DistanceMm = Last.Unless(DistanceMm, 1),
            Test = Last.Unless(Test, ProfileTest.Gamma), Local = Last.Unless(Local, false), ThresholdPercent = Last.Unless(ThresholdPercent, 10),
            DepthShift = Last.Unless(DepthShift, false), PassRatePercent = Last.Unless(PassRatePercent, 95),
            PlotFormat = Last.Unless(PlotFormat, "png"), ExportPlots = Last.Unless(ExportPlots, PlotSelection.Failing),
        };
        set
        {
            DosesFolder = value.DosesFolder ?? "";
            ScansFolder = value.ScansFolder ?? "";
            DosesAlias = value.DosesAlias ?? ProfileBatchReport.DefaultDosesAlias;
            ScansAlias = value.ScansAlias ?? ProfileBatchReport.DefaultScansAlias;
            PlanFilter = value.PlanFilter ?? "";
            Reference = value.Reference ?? ProfileReference.Measured;
            ScaleBySession = value.ScaleBySession ?? false;
            ExcludeFolders = value.ExcludeFolders ?? "";
            NewestOnly = value.NewestOnly ?? false;
            DosePercent = value.DosePercent ?? 1;
            DistanceMm = value.DistanceMm ?? 1;
            Test = value.Test ?? ProfileTest.Gamma;
            Local = value.Local ?? false;
            ThresholdPercent = value.ThresholdPercent ?? 10;
            DepthShift = value.DepthShift ?? false;
            PassRatePercent = value.PassRatePercent ?? 95;
            PlotFormat = value.PlotFormat is { } format && PlotFormats.Contains(format) ? format : "png";
            ExportPlots = value.ExportPlots ?? PlotSelection.Failing;
        }
    }

    public ProfileComparisonOptions Options => ScanRows.Options(DosePercent, DistanceMm, Test, Reference, Local, ThresholdPercent, DepthShift, PassRatePercent, ScaleBySession);

    partial void OnDosePercentChanged(double value) => NoteCriterionChanged();
    partial void OnDistanceMmChanged(double value) => NoteCriterionChanged();
    partial void OnTestChanged(ProfileTest value) => NoteCriterionChanged();
    partial void OnReferenceChanged(ProfileReference value) => NoteCriterionChanged();
    partial void OnLocalChanged(bool value) => NoteCriterionChanged();
    partial void OnThresholdPercentChanged(double value) => NoteCriterionChanged();
    partial void OnDepthShiftChanged(bool value) => NoteCriterionChanged();
    partial void OnScaleBySessionChanged(bool value) => NoteCriterionChanged();
    partial void OnPassRatePercentChanged(double value) => NoteCriterionChanged();

    // ---- run state ----
    [ObservableProperty, NotifyCanExecuteChangedFor(nameof(RunCommand), nameof(CancelCommand), nameof(ExportCommand), nameof(SaveListedPlotsCommand), nameof(FixHeaderCommand), nameof(ToggleIgnoredCommand), nameof(ClearCommand))]
    private bool _isRunning;
    private const string StartStatus = "Choose a folder of doses (RT Dose and RT Plan) and a folder of PTW mcc scans, then run.";
    [ObservableProperty] private string _status = StartStatus;
    [ObservableProperty] private string _details = "";
    [ObservableProperty, NotifyCanExecuteChangedFor(nameof(ExportCommand), nameof(SaveListedPlotsCommand), nameof(ClearCommand))]
    private bool _hasResult;

    // ---- results ----
    public ObservableCollection<ScanPairRow> Rows { get; } = new();
    public ObservableCollection<string> Unpaired { get; } = new();
    /// <summary>The energies to list, any number ticked; the field sizes offered are those measured at the ticked energies.</summary>
    public CheckList EnergyFilter { get; } = new("energies");
    public CheckList FieldFilter { get; } = new("field sizes");
    /// <summary>The doses' algorithms (MP2): with AAA and AXB both ticked, a scan shows a row for each.</summary>
    public CheckList AlgorithmFilter { get; } = new("algorithms");
    /// <summary>The scans' detectors (crcrewso, 2026-12-03).</summary>
    public CheckList ChamberFilter { get; } = new("detectors");
    public ObservableCollection<string> Curves { get; } = new() { ScanRows.AnyCurve };
    [ObservableProperty] private string? _selectedCurve = ScanRows.AnyCurve;
    [ObservableProperty] private string _show = ScanRows.AllPairs;
    /// <summary>Words every listed row must contain (<see cref="ScanRows.Matches"/>): "10FFF 6x6".</summary>
    [ObservableProperty] private string _find = "";
    [ObservableProperty] private string _listed = "";
    /// <summary>The colours of the listed rows' flags, and how many rows have each.</summary>
    [ObservableProperty] private IReadOnlyList<RowFlagCount> _flagKey = Array.Empty<RowFlagCount>();
    [ObservableProperty, NotifyCanExecuteChangedFor(nameof(FixHeaderCommand))] private ScanPairRow? _selectedRow;

    /// <summary>The selected row's comparison and its figure's labels; null when there is nothing to draw.</summary>
    [ObservableProperty] private ProfileComparisonResult? _selectedResult;
    [ObservableProperty] private ProfilePlotLabels? _selectedLabels;
    [ObservableProperty, NotifyCanExecuteChangedFor(nameof(SavePlotCommand))] private bool _canSavePlot;

    /// <summary>
    /// Every chosen row with a comparison, in row order, and its figure's labels: more than one draws them together
    /// (crcrewso, 2026-12-02: "selectable with ctrl click so we can generate the same multi view as we can in dose v
    /// dose"). The view reports its chosen rows through <see cref="Choose"/>.
    /// </summary>
    [ObservableProperty] private IReadOnlyList<(ProfileComparisonResult Result, ProfilePlotLabels Labels)> _chosenPairs =
        Array.Empty<(ProfileComparisonResult, ProfilePlotLabels)>();
    private IReadOnlyList<ScanPairRow> _chosenRows = Array.Empty<ScanPairRow>();

    /// <summary>The rows the table has chosen (Ctrl or Shift click); <see cref="SelectedRow"/> stays the current one.</summary>
    public void Choose(IEnumerable<ScanPairRow> rows)
    {
        ArgumentNullException.ThrowIfNull(rows);
        _chosenRows = rows.Distinct().OrderBy(r => r.Row).ToArray();
        RefreshChosen();
    }

    private void RefreshChosen()
    {
        ChosenPairs = _ran is null ? Array.Empty<(ProfileComparisonResult, ProfilePlotLabels)>()
            : _chosenRows.Where(r => r.Pair.Result is not null).Select(r => (r.Pair.Result!, ScanRows.Labels(r, _ran.Scans, _ran.Sides))).ToArray();
        CanSavePlot = ChosenPairs.Count > 0;
        Details = _chosenRows.Count > 1
            ? ScanRows.Chosen(_chosenRows) + (SelectedRow is { } row ? ScanRows.Details(row, _ran?.Sides) : "")
            : SelectedRow is { } one ? ScanRows.Details(one, _ran?.Sides) : "";
    }

    /// <summary>How many rows the table has chosen, compared or not: more than one draws <see cref="ChosenPairs"/>.</summary>
    public int ChosenCount => _chosenRows.Count;

    // ---- export ----
    [ObservableProperty] private string _plotFormat = "png";
    [ObservableProperty] private PlotSelection _exportPlots = PlotSelection.Failing;

    /// <summary>
    /// The dose-versus-dose source folder, offered as this tab's doses folder: taken while the doses box is empty or still
    /// holds the last folder offered, so typing or browsing one here keeps it.
    /// </summary>
    public void OfferDosesFolder(string? sourceFolder)
    {
        if (DosesFolder.Length > 0 && !string.Equals(DosesFolder, _offeredDoses, StringComparison.Ordinal)) return;
        _offeredDoses = sourceFolder ?? "";
        DosesFolder = _offeredDoses;
    }

    /// <summary>The command line's choices: <c>--doses</c>, <c>--scans</c> and <c>--exclude</c>; with both folders, the tab runs.</summary>
    public async Task ApplyAsync(LaunchOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        if (options.DosesFolder is { } doses) DosesFolder = doses;
        if (options.ScanFolder is { } scans) ScansFolder = scans;
        if (options.ExcludeFolders is { } exclude) ExcludeFolders = exclude;
        if (options.DosesAlias is { } dosesAlias) DosesAlias = dosesAlias;
        if (options.ScansAlias is { } scansAlias) ScansAlias = scansAlias;
        if (options.ScanFolder is not null && await Task.Run(() => Directory.Exists(DosesFolder))) await RunCommand.ExecuteAsync(null);
    }

    [RelayCommand]
    private async Task BrowseDosesAsync()
    {
        var picked = await _folders.PickAsync(_pickFolder, "Doses: a folder of RT Dose and RT Plan files", "DosesVsScans.Doses", DosesFolder, ScansFolder);
        if (picked is not null) DosesFolder = picked;
    }

    [RelayCommand]
    private async Task BrowseScansAsync()
    {
        var picked = await _folders.PickAsync(_pickFolder, "Scans: a folder of PTW mcc files", "DosesVsScans.Scans", ScansFolder, DosesFolder);
        if (picked is not null) ScansFolder = picked;
    }

    private bool CanRun() => !IsRunning;

    /// <summary>The folders are looked for as part of the run: busy, and Cancel stops the wait.</summary>
    private void Looking(CancellationTokenSource? cancel)
    {
        _cancel = cancel;
        IsRunning = cancel is not null;
        if (cancel is not null) Status = FolderLook.Said;
    }

    [RelayCommand(CanExecute = nameof(CanRun))]
    private async Task RunAsync()
    {
        var options = Options;
        string doses = DosesFolder.Trim(), scans = ScansFolder.Trim();
        string? plan = ScanRows.NullIfBlank(PlanFilter), exclude = ScanRows.NullIfBlank(ExcludeFolders);
        string dosesAlias = ScanRows.NullIfBlank(DosesAlias) ?? ProfileBatchReport.DefaultDosesAlias, scansAlias = ScanRows.NullIfBlank(ScansAlias) ?? ProfileBatchReport.DefaultScansAlias;
        if (dosesAlias == scansAlias) { Status = "Give the doses and the scans different names."; return; }
        var (done, found) = await FolderLook.Async<(ScanHeaderFixes? Fixes, IgnoredPairs? Ignored, string? Problem)>(() =>
        {
            if (ScanRows.Refusal(doses, scans, plan, exclude, options) is { } refusal) return (null, null, refusal);
            var (read, problem) = ScanRows.LoadFixes(scans);
            var (left, problemIgnored) = ScanRows.LoadIgnored(scans);
            return (read, left, problem ?? problemIgnored);
        }, Looking);
        if (!done) { Status = "Cancelled."; return; }
        if (found.Problem is not null || found.Fixes is not { } fixes || found.Ignored is not { } ignored)
        {
            Status = found.Problem!;
            _logFile.Write("Doses vs scans, not started: " + Status, doses, scans);
            return;
        }

        _rescore?.Cancel();
        IsRunning = true;
        _cancel = new CancellationTokenSource();
        var token = _cancel.Token;
        var log = _logFile.Start("Doses vs scans", new[]
        {
            options.ToString(),
            $"Plan filter: {(plan is null ? "none" : "set")}; excluded folders: {(exclude is null ? "none" : "set")}",
        }, doses, scans);
        var progress = new Progress<string>(m => { Status = m; log.Progress(m); });
        Status = $"Reading the scans under {scans}";
        try
        {
            var result = await Task.Run(() =>
            {
                var r = ProfileBatch.Run(scans, doses, new ProfileBatchOptions(options, plan, exclude, HeaderFixes: fixes), m => ((IProgress<string>)progress).Report(m), token);
                ScanRows.ReleaseGrids();
                return r;
            }, token);
            _ignored = ignored;
            SetResult(result, doses, scans, plan, exclude, options, dosesAlias, scansAlias);
            _runLog = log;
            log.Errors("file(s) or folder(s) not read", result.UnreadableScans.Concat(result.UnreadableDoses).Select(u => ((string?)u.Reason, (string?)u.Path, (string?)null)));
            log.Errors("pair(s) not compared", result.Rows.Select(r => (r.Failure, (string?)r.Scan.File, (string?)r.Dose.Dose.SourcePath)));
            log.Say(ScanRows.Summary(_shown!, _all, options));
        }
        catch (OperationCanceledException)
        {
            Status = "Cancelled; the rows shown are from the run before.";
            log.Say("Cancelled");
        }
        catch (Exception ex)
        {
            Status = $"Failed: {ex.GetType().Name}: {ex.Message}";
            log.Failed("The run", ex);
        }
        finally
        {
            IsRunning = false;
            _cancel.Dispose();
            _cancel = null;
        }
    }

    private bool CanCancel() => IsRunning;

    private bool CanClear() => HasResult && !IsRunning;

    /// <summary>Empties the results: pairs, unpaired scans, filters' choices and the plot. Folders and the criterion stay, ready to
    /// run again (crcrewso, 2026-12-01: "a clear button for the two scan tabs", results only).</summary>
    [RelayCommand(CanExecute = nameof(CanClear))]
    private void Clear()
    {
        _rescore?.Cancel();
        _result = null;
        _ran = null;
        _all = _ignoredRows = _outdatedRows = Array.Empty<ScanPairRow>();
        _ignored = IgnoredPairs.Empty;
        _shown = null;
        Unpaired.Clear();
        _refilling = true;
        EnergyFilter.SetChoices(Array.Empty<string>());
        AlgorithmFilter.SetChoices(Array.Empty<string>());
        ChamberFilter.SetChoices(Array.Empty<string>());
        Refill(Curves, new[] { ScanRows.AnyCurve });
        SelectedCurve = ScanRows.AnyCurve;
        _refilling = false;
        RefillFields();
        HasResult = false;
        HasRows = false;
        Refilter();
        Status = StartStatus;
    }

    [RelayCommand(CanExecute = nameof(CanCancel))]
    private void Cancel() => _cancel?.Cancel();

    /// <summary>Shows a finished batch: its rows, the filter choices, the scans that didn't pair. A run ends here; so can a test.</summary>
    public void SetResult(ProfileBatchResult result, string dosesFolder, string scansFolder, string? planFilter, string? excludeFolders, ProfileComparisonOptions options,
        string dosesAlias = ProfileBatchReport.DefaultDosesAlias, string scansAlias = ProfileBatchReport.DefaultScansAlias)
    {
        ArgumentNullException.ThrowIfNull(result);
        _result = result;
        _ran = new RunInputs(dosesFolder, scansFolder, planFilter, excludeFolders, options, dosesAlias, scansAlias);
        var shown = _ignored.Split(result, scansFolder);
        if (NewestOnly) shown = RepeatedScans.NewestOnly(shown);
        _shown = shown;
        _all = ScanRows.Build(shown, scansFolder);
        _ignoredRows = ScanRows.Build(shown, scansFolder, shown.Ignored);
        _outdatedRows = ScanRows.Build(shown, scansFolder, shown.Outdated);

        Unpaired.Clear();
        foreach (var line in ScanRows.Unpaired(shown, scansFolder)) Unpaired.Add(line);
        string? curve = SelectedCurve;
        _refilling = true;
        EnergyFilter.SetChoices(ScanRows.Energies(_all).Skip(1));
        AlgorithmFilter.SetChoices(ScanRows.Algorithms(_all));
        ChamberFilter.SetChoices(ScanRows.Chambers(_all));
        Refill(Curves, ScanRows.Curves(_all));
        SelectedCurve = Keep(Curves, curve, ScanRows.AnyCurve);
        _refilling = false;
        RefillFields();
        HasResult = true;
        HasRows = _all.Count + _ignoredRows.Count + _outdatedRows.Count > 0;
        Refilter();
        Status = ScanRows.Summary(shown, _all, options, _ran.Sides);
        FixesLight.Ran(scansFolder, result.FixedScans, result.UnusedFixes.Count);
    }

    private static void Refill(ObservableCollection<string> list, IReadOnlyList<string> items)
    {
        list.Clear();
        foreach (var i in items) list.Add(i);
    }

    private static string Keep(IReadOnlyCollection<string> list, string? current, string any) =>
        current is not null && list.Contains(current) ? current : any;

    /// <summary>
    /// The field-size choices measured at the ticked energies only (crcrewso, 2026-11-17: choices "populated
    /// dynamically"), so ticking 10 MV FFF offers just its fields. A field keeps its tick while it stays offered.
    /// </summary>
    private void RefillFields()
    {
        var energies = EnergyFilter.Checked;
        FieldFilter.SetChoices(ScanRows.Fields(energies is null ? _all : _all.Where(r => energies.Contains(r.Energy))).Skip(1));
    }

    // While a choice list is refilled, a list control may clear its selection: that isn't the user's choice.
    private bool _refilling;

    private void OnEnergiesChanged(object? sender, EventArgs e)
    {
        RefillFields();
        Refilter();
    }

    partial void OnSelectedCurveChanged(string? value) { if (!_refilling) Refilter(); }
    partial void OnShowChanged(string value) => Refilter();
    partial void OnFindChanged(string value) => Refilter();

    /// <summary>Show, Outdated lists the pairs Newest only left out, rather than nothing.</summary>
    private bool ListsLeftOut => Show == ScanRows.OutdatedPairs && _outdatedRows.Count > 0;

    private void Refilter()
    {
        var from = Show == ScanRows.IgnoredOnly ? _ignoredRows : ListsLeftOut ? _outdatedRows : _all;
        var keep = ScanRows.Filter(from, EnergyFilter.Checked, FieldFilter.Checked, SelectedCurve, Show, Find, AlgorithmFilter.Checked, ChamberFilter.Checked);
        var previous = SelectedRow;
        Rows.Clear();
        foreach (var r in keep) Rows.Add(r);
        FlagKey = RowFlag.Key(keep.Select(r => r.Flags));
        Listed = !HasResult ? "" : HelpText.Listed(keep.Count, from.Count, "pair");
        SelectedRow = keep.FirstOrDefault(r => ReferenceEquals(r, previous)) ?? keep.FirstOrDefault();
    }

    partial void OnSelectedRowChanged(ScanPairRow? value)
    {
        if (value?.Pair.Result is { } result && _ran is not null)
        {
            SelectedLabels = ScanRows.Labels(value, _ran.Scans, _ran.Sides);
            SelectedResult = result;
        }
        else
        {
            SelectedLabels = null;
            SelectedResult = null;
        }
        if (value is null) _chosenRows = Array.Empty<ScanPairRow>();
        else if (!_chosenRows.Contains(value)) _chosenRows = new[] { value };
        RefreshChosen();
    }

    private void NoteCriterionChanged()
    {
        if (_ran is null || IsRunning) return;
        var options = Options;
        if (_result is { } result && options != _ran.Options && !ProfileBatch.CanRescore(result, options))
        {
            // Rows made without kept voxels, or a wider depth-shift search: only a new run can say.
            _rescore?.Cancel();
            Status = $"The rows are at {ProfilePlot.Criterion(_ran.Options, _ran.Sides)}; run again to compare at {ProfilePlot.Criterion(options, _ran.Sides)}.";
            return;
        }
        Rescoring = RescoreAsync();
    }

    private CancellationTokenSource? _rescore;

    /// <summary>The rescore a criterion change started, if one is under way: for a test to wait on.</summary>
    public Task? Rescoring { get; private set; }

    /// <summary>How long a criterion has to stay put before the rows are rescored, so typing 2.5 doesn't rescore at 2.</summary>
    public TimeSpan RescoreDelay { get; set; } = TimeSpan.FromMilliseconds(300);

    /// <summary>
    /// The rows compared again at the criterion now set, from the dose voxels each pair kept (<see cref="ProfileBatch.Rescore"/>),
    /// without opening a file (crcrewso, 2026-12-07: rescore "without having to reopen all of the dose files"). A newer
    /// change, a run, a header fix or Clear supersedes it.
    /// </summary>
    private async Task RescoreAsync()
    {
        _rescore?.Cancel();
        var cts = new CancellationTokenSource();
        _rescore = cts;
        try
        {
            await Task.Delay(RescoreDelay, cts.Token);
            if (_result is not { } before || _ran is not { } ran || IsRunning) return;
            var options = Options;
            if (options == ran.Options)
            {
                Status = ScanRows.Summary(_shown ?? before, _all, options, ran.Sides);
                return;
            }
            // Only the criterion is checked: the folders needn't be there any more, since nothing is read from them.
            if (ScanRows.CriterionRefusal(options) is { } refusal)
            {
                Status = refusal;
                return;
            }
            if (!ProfileBatch.CanRescore(before, options))
            {
                Status = $"The rows are at {ProfilePlot.Criterion(ran.Options, ran.Sides)}; run again to compare at {ProfilePlot.Criterion(options, ran.Sides)}.";
                return;
            }
            Status = $"Rescoring at {ProfilePlot.Criterion(options, ran.Sides)} from the doses already read";
            var result = await Task.Run(() => ProfileBatch.Rescore(before, options, cts.Token), cts.Token);
            if (!ReferenceEquals(_result, before) || IsRunning || cts.IsCancellationRequested) return;
            int? selected = SelectedRow?.Row;
            SetResult(result, ran.Doses, ran.Scans, ran.PlanFilter, ran.ExcludeFolders, options, ran.DosesAlias, ran.ScansAlias);
            if (selected is { } row) SelectedRow = Rows.FirstOrDefault(r => r.Row == row) ?? SelectedRow;
            Status = "Rescored from the doses already read; no file opened. " + Status;
            _runLog?.Say($"Rescored at {options}");
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException)
        {
            Status = $"Couldn't rescore ({ex.Message}); run again.";
            _runLog?.Failed("Rescoring", ex);
        }
        finally
        {
            if (ReferenceEquals(_rescore, cts)) _rescore = null;
            cts.Dispose();
        }
    }

    /// <summary>Saves the figure on screen, as <see cref="PlotFormat"/>, into a folder the user picks.</summary>
    [RelayCommand(CanExecute = nameof(CanSavePlot))]
    private async Task SavePlotAsync()
    {
        var rows = _chosenRows.Where(r => r.Pair.Result is not null).ToArray();
        if (rows.Length == 0 || ChosenPairs.Count == 0) return;
        var folder = await _folders.PickToSaveAsync(_pickFolder, "Folder for the plot", "DosesVsScans.Plot", ScansFolder);
        if (folder is null) return;
        string path = Path.Combine(folder, ScanRows.PlotFileName(rows, PlotFormat));
        try
        {
            ProfilePlot.SaveMany(ChosenPairs, path);
            Status = $"Saved {path}";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            Status = $"The plot couldn't be saved: {ex.Message}";
            _logFile.Failed("Saving a plot", ex);
        }
    }

    private bool CanUseResult() => HasResult && !IsRunning;

    /// <summary>The run paired something: the filters and Save plots of listed pairs need rows (UX15 S3).</summary>
    [ObservableProperty, NotifyCanExecuteChangedFor(nameof(SaveListedPlotsCommand))] private bool _hasRows;
    private bool CanUseRows() => HasRows && !IsRunning;

    /// <summary>The figure's text with no pair drawn.</summary>
    public string EmptyFigure => ScanRows.EmptyFigure(HasResult, HasRows);

    /// <summary>A plot of every row the filters list, into a new folder inside the one the user picks, filed and named as the export's.</summary>
    [RelayCommand(CanExecute = nameof(CanUseRows))]
    private async Task SaveListedPlotsAsync()
    {
        if (_ran is null || Rows.Count == 0) return;
        if (Show == ScanRows.IgnoredOnly) { Status = "Ignored pairs aren't exported: choose another Show."; return; }
        if (ListsLeftOut) { Status = "These pairs are left out: untick Newest only to save their plots."; return; }
        var folder = await _folders.PickToSaveAsync(_pickFolder, "Folder for the plots", "DosesVsScans.Plots", ScansFolder);
        if (folder is null) return;
        var jobs = Rows.Select(r => (r.Row, r.Pair)).ToArray();
        string format = PlotFormat, scans = _ran.Scans, name = _ran.Stem + "-plots";
        var sides = _ran.Sides;
        string made = "";
        var cancel = _cancel = new CancellationTokenSource();
        IsRunning = true;
        try
        {
            var progress = new Progress<string>(m => { if (IsRunning) Status = m; });
            var written = await Task.Run(() => ProfilePlotExport.WriteInto(made = ExportFolder.New(folder, name), scans, jobs, format,
                say: m => ((IProgress<string>)progress).Report(m), cancellationToken: cancel.Token, subfolder: ScanRows.PlotSubfolder, sides: sides));
            int skipped = jobs.Count(j => j.Pair.Result is null), failed = jobs.Length - skipped - written.Count;
            Status = $"Saved {written.Count} plot(s) in {made}" + (skipped > 0 ? $"; {skipped} listed row(s) have no comparison to draw" : "")
                + (failed > 0 ? $"; {failed} plot(s) couldn't be written" : "");
        }
        catch (OperationCanceledException) { Status = $"Cancelled: the plots drawn before it stopped are in {made}"; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            Status = $"The plots couldn't be saved: {ex.Message}";
            _logFile.Failed("Saving the plots", ex);
        }
        finally
        {
            IsRunning = false;
            _cancel = null;
            cancel.Dispose();
        }
    }

    /// <summary>Writes what <c>DSC.Profiles</c> writes for this run, with the plots <see cref="ExportPlots"/> asks for, into a new folder inside the one the user picks.</summary>
    [RelayCommand(CanExecute = nameof(CanUseResult))]
    private async Task ExportAsync()
    {
        if (_shown is null || _ran is null) return;
        var folder = await _folders.PickToSaveAsync(_pickFolder, "Folder for the results", "DosesVsScans.Export", ScansFolder);
        if (folder is null) return;
        var (result, ran, plots, format) = (_shown, _ran, ExportPlots, PlotFormat);
        var cancel = _cancel = new CancellationTokenSource();
        IsRunning = true;
        try
        {
            var progress = new Progress<string>(m => { Status = m; if (m.Contains("couldn't", StringComparison.Ordinal)) _runLog?.Say(m); });
            string? log = _runLog?.Text;
            Status = await Task.Run(() => ScanRows.Export(folder, ran.Stem, ran.Scans, ran.Doses, ran.Options, ran.PlanFilter, ran.ExcludeFolders, result, plots, format,
                m => ((IProgress<string>)progress).Report(m), cancel.Token, scansAlias: ran.ScansAlias, dosesAlias: ran.DosesAlias, log: log));
            _runLog?.Say("Exported");
        }
        catch (OperationCanceledException) { Status = ExportFolder.Cancelled; _runLog?.Say(Status); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            Status = $"The results couldn't be written: {ex.Message}";
            _runLog?.Failed("The export", ex);
        }
        finally
        {
            IsRunning = false;
            _cancel = null;
            cancel.Dispose();
        }
    }
}
