using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DSC.Library.Profiles;
using DSC.Plots;
using DSC.Shared.Graphs;
using DSC.Shared.Logging;

namespace DSC.Shared.ViewModels;

/// <summary>
/// The Scans vs scans tab (crcrewso, 2026-11-30): two folders of water-tank scans, A and B, each scan of A paired with
/// every scan of B of the same beam and curve (<see cref="ScanSetBatch"/>) and compared at a one-dimensional criterion.
/// Rows, filters, the figure and the export work as on the Doses vs scans tab, with the sides named by the sets' aliases.
/// Knows nothing about controls.
/// </summary>
public sealed partial class ScanSetViewModel : ObservableObject
{
    private readonly Func<string, string?, Task<string?>> _pickFolder;
    private IReadOnlyList<ScanSetRow> _all = Array.Empty<ScanSetRow>();
    /// <summary>Every pair compared, the ignored and outdated among them; <see cref="_shown"/> is the same with those set apart.</summary>
    private ScanSetResult? _result;
    private ScanSetResult? _shown;
    private IReadOnlyList<ScanSetRow> _ignoredRows = Array.Empty<ScanSetRow>();
    private IReadOnlyList<ScanSetRow> _outdatedRows = Array.Empty<ScanSetRow>();
    private IgnoredPairs _ignored = IgnoredPairs.Empty;
    private RunInputs? _ran;
    private readonly AppLog _logFile;
    /// <summary>The lines of the run whose rows are shown, for its export.</summary>
    private RunLog? _runLog;
    private CancellationTokenSource? _cancel;
    private readonly LastFolders _folders;

    /// <summary>What a run was given, kept for the export, the labels and the note when the criterion changes.</summary>
    private sealed record RunInputs(string FolderA, string FolderB, string AliasA, string AliasB, ProfileComparisonOptions Options)
    {
        /// <summary>The export's name: the two sets and when they were compared.</summary>
        public string Stem { get; } = ExportFolder.Stem(AliasA, AliasB, DateTime.UtcNow);
    }

    public ScanSetViewModel(Func<string, string?, Task<string?>> pickFolder, AppLog? logFile = null, LastFolders? folders = null)
    {
        _logFile = logFile ?? AppLog.None;
        _pickFolder = pickFolder;
        _folders = folders ?? new LastFolders();
        EnergyFilter.Changed += (_, _) => { RefillFields(); Refilter(); };
        FieldFilter.Changed += (_, _) => Refilter();
        ChamberFilter.Changed += (_, _) => Refilter();
    }

    public string ConventionNote => ScanSetRows.ConventionNote;
    public IReadOnlyList<ProfileTest> Tests => ScanRows.Tests;
    public IReadOnlyList<string> PlotFormats => ScanRows.PlotFormats;
    public IReadOnlyList<PlotSelection> PlotSelections => ScanRows.PlotSelections;
    public IReadOnlyList<string> Shows => ScanSetRows.Shows;

    // ---- inputs ----
    [ObservableProperty] private string _folderA = "";
    [ObservableProperty] private string _folderB = "";
    partial void OnFolderAChanged(string value) => FixesLightA.Look(value);
    partial void OnFolderBChanged(string value) => FixesLightB.Look(value);
    /// <summary>Each folder's header fixes file: there or not, and what the run made of it.</summary>
    public HeaderFixesLight FixesLightA { get; } = new();
    public HeaderFixesLight FixesLightB { get; } = new();
    [ObservableProperty] private string _aliasA = ScanSetRows.DefaultAliasA;
    [ObservableProperty] private string _aliasB = ScanSetRows.DefaultAliasB;
    [ObservableProperty] private string _excludeFolders = "";
    /// <summary>Leaves out scans measured again later (<see cref="RepeatedScans"/>); without it they are flagged. Nothing is compared again.</summary>
    [ObservableProperty] private bool _newestOnly;
    partial void OnNewestOnlyChanged(bool value)
    {
        if (_ran is not { } ran || _result is not { } result || IsRunning) return;
        SetResult(result, ran.FolderA, ran.FolderB, ran.AliasA, ran.AliasB, ran.Options);
    }

    // The Doses vs scans tab's defaults: 1%/1 mm gamma. Set A is the reference, as its label says (crcrewso, 2026-12-29).
    [ObservableProperty] private double _dosePercent = 1;
    [ObservableProperty] private double _distanceMm = 1;
    [ObservableProperty] private ProfileTest _test = ProfileTest.Gamma;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(Scope))] private bool _local;
    public string Scope { get => DisplayNames.Scope(!Local); set => Local = value == DisplayNames.Local; }
    public IReadOnlyList<string> ScopeChoices => DisplayNames.ScopeChoices;
    [ObservableProperty] private double _thresholdPercent = 10;
    [ObservableProperty] private bool _depthShift;
    /// <summary>A pair passes when at least this % of its tested points pass (crcrewso, 2026-11-30: 95%).</summary>
    [ObservableProperty] private double _passRatePercent = 95;

    /// <summary>The tab's folders, names, filter and criterion, kept for the next start; null for a starting value.</summary>
    internal LastScansVsScans LastUsed
    {
        get => new()
        {
            ReferenceFolder = Last.Unless(FolderA, ""), EvaluatedFolder = Last.Unless(FolderB, ""),
            ReferenceAlias = Last.Unless(AliasA, ScanSetRows.DefaultAliasA), EvaluatedAlias = Last.Unless(AliasB, ScanSetRows.DefaultAliasB),
            ExcludeFolders = Last.Unless(ExcludeFolders, ""), NewestOnly = Last.Unless(NewestOnly, false), DosePercent = Last.Unless(DosePercent, 1), DistanceMm = Last.Unless(DistanceMm, 1),
            Test = Last.Unless(Test, ProfileTest.Gamma), Local = Last.Unless(Local, false), ThresholdPercent = Last.Unless(ThresholdPercent, 10),
            DepthShift = Last.Unless(DepthShift, false), PassRatePercent = Last.Unless(PassRatePercent, 95),
            PlotFormat = Last.Unless(PlotFormat, "png"), ExportPlots = Last.Unless(ExportPlots, PlotSelection.Failing),
        };
        set
        {
            FolderA = value.ReferenceFolder ?? "";
            FolderB = value.EvaluatedFolder ?? "";
            AliasA = value.ReferenceAlias ?? ScanSetRows.DefaultAliasA;
            AliasB = value.EvaluatedAlias ?? ScanSetRows.DefaultAliasB;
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

    public ProfileComparisonOptions Options => ScanRows.Options(DosePercent, DistanceMm, Test,
        ProfileReference.Measured, Local, ThresholdPercent, DepthShift, PassRatePercent);

    partial void OnDosePercentChanged(double value) => NoteCriterionChanged();
    partial void OnDistanceMmChanged(double value) => NoteCriterionChanged();
    partial void OnTestChanged(ProfileTest value) => NoteCriterionChanged();
    partial void OnLocalChanged(bool value) => NoteCriterionChanged();
    partial void OnThresholdPercentChanged(double value) => NoteCriterionChanged();
    partial void OnDepthShiftChanged(bool value) => NoteCriterionChanged();
    partial void OnPassRatePercentChanged(double value) => NoteCriterionChanged();

    // ---- run state ----
    [ObservableProperty, NotifyCanExecuteChangedFor(nameof(RunCommand), nameof(CancelCommand), nameof(ExportCommand), nameof(SaveListedPlotsCommand), nameof(FixHeaderACommand), nameof(FixHeaderBCommand), nameof(ClearCommand), nameof(ToggleIgnoredCommand))]
    private bool _isRunning;
    private const string StartStatus = "Choose two folders of PTW mcc scans, the reference (a baseline, say) and the one to evaluate, then run.";
    [ObservableProperty] private string _status = StartStatus;
    [ObservableProperty] private string _details = "";
    [ObservableProperty, NotifyCanExecuteChangedFor(nameof(ExportCommand), nameof(SaveListedPlotsCommand), nameof(FixHeaderACommand), nameof(FixHeaderBCommand), nameof(ClearCommand))]
    private bool _hasResult;

    // ---- results ----
    public ObservableCollection<ScanSetRow> Rows { get; } = new();
    public ObservableCollection<string> Unpaired { get; } = new();
    public CheckList EnergyFilter { get; } = new("energies");
    public CheckList FieldFilter { get; } = new("field sizes");
    /// <summary>The detectors either set used (crcrewso, 2026-12-03); a pair stays while both of its are ticked.</summary>
    public CheckList ChamberFilter { get; } = new("detectors");
    public ObservableCollection<string> Curves { get; } = new() { ScanRows.AnyCurve };
    [ObservableProperty] private string? _selectedCurve = ScanRows.AnyCurve;
    [ObservableProperty] private string _show = ScanRows.AllPairs;
    [ObservableProperty] private string _find = "";
    [ObservableProperty] private string _listed = "";
    /// <summary>The colours of the listed rows' flags, and how many rows have each.</summary>
    [ObservableProperty] private IReadOnlyList<RowFlagCount> _flagKey = Array.Empty<RowFlagCount>();
    [ObservableProperty, NotifyCanExecuteChangedFor(nameof(FixHeaderACommand), nameof(FixHeaderBCommand))] private ScanSetRow? _selectedRow;

    /// <summary>Shows the header-fix form and says what the person chose; set by the window. Unset, the fix commands do nothing.</summary>
    public Func<HeaderFixViewModel, Task<HeaderFixOutcome>>? EditHeaderFix { get; set; }

    private bool CanFixHeader(ScanSetRow? row) => (row ?? SelectedRow) is not null && !IsRunning && _ran is not null;

    /// <summary>The header-fix form for a row's set A scan; saved in set A's folder (crcrewso, 2026-12-01: "the profile v
    /// profile comparison should also have header fix tooling"). Saving runs the comparison again with the fix (MP3).</summary>
    [RelayCommand(CanExecute = nameof(CanFixHeader))]
    private Task FixHeaderAAsync(ScanSetRow? row) => FixHeaderAsync(row, setA: true);

    /// <summary>As <see cref="FixHeaderAAsync"/>, for the row's set B scan, saved in set B's folder.</summary>
    [RelayCommand(CanExecute = nameof(CanFixHeader))]
    private Task FixHeaderBAsync(ScanSetRow? row) => FixHeaderAsync(row, setA: false);

    private async Task FixHeaderAsync(ScanSetRow? row, bool setA)
    {
        row ??= SelectedRow;
        if (row is null || _ran is null || _result is null || EditHeaderFix is null) return;
        string folder = setA ? _ran.FolderA : _ran.FolderB;
        var scan = setA ? row.Pair.A : row.Pair.B;
        var (fixes, problem) = ScanRows.LoadFixes(folder);
        if (fixes is null) { Status = problem!; return; }
        var form = HeaderFixViewModel.For(scan, setA ? row.Pair.HeaderCheckA : row.Pair.HeaderCheckB, folder, fixes,
            ScanSetRows.ScansInFile(_result, scan.File, setA));
        form.ApplyNow = () => AnswerAsync(fixes, form, HeaderFixOutcome.Save);
        var outcome = await EditHeaderFix(form);
        if (outcome == HeaderFixOutcome.Save && form.AlreadyApplied) return;   // Apply did it; nothing changed since
        await AnswerAsync(fixes, form, outcome);
    }

    /// <summary>Removes the header fix a row's set A scan has, from its right-click menu (crcrewso, 2026-12-21), as the form's Remove fix does.</summary>
    [RelayCommand(CanExecute = nameof(CanFixHeader))]
    private Task RemoveHeaderFixAAsync(ScanSetRow? row) => RemoveHeaderFixAsync(row, setA: true);

    /// <summary>As <see cref="RemoveHeaderFixAAsync"/>, for the row's set B scan.</summary>
    [RelayCommand(CanExecute = nameof(CanFixHeader))]
    private Task RemoveHeaderFixBAsync(ScanSetRow? row) => RemoveHeaderFixAsync(row, setA: false);

    private async Task RemoveHeaderFixAsync(ScanSetRow? row, bool setA)
    {
        row ??= SelectedRow;
        if (row is null || _ran is null || _result is null) return;
        var scan = setA ? row.Pair.A : row.Pair.B;
        if (scan.HeaderFix is not { } fix) return;
        string folder = setA ? _ran.FolderA : _ran.FolderB;
        var (fixes, problem) = ScanRows.LoadFixes(folder);
        if (fixes is null) { Status = problem!; return; }
        var form = HeaderFixViewModel.For(scan, setA ? row.Pair.HeaderCheckA : row.Pair.HeaderCheckB, folder, fixes,
            ScanSetRows.ScansInFile(_result, scan.File, setA));
        form.WholeFile = fix.Scan is null;
        await AnswerAsync(fixes, form, HeaderFixOutcome.Remove);
    }

    private bool CanIgnore(ScanSetRow? row) => (row ?? SelectedRow) is not null && !IsRunning && _ran is not null;

    /// <summary>
    /// Leaves a problematic pair out of the table, the counts and the exports (UX26, crcrewso 2026-12-21), or brings an ignored
    /// one back, and keeps that in the reference scans' folder for the next run. Nothing is compared again.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanIgnore))]
    private async Task ToggleIgnoredAsync(ScanSetRow? row)
    {
        row ??= SelectedRow;
        if (row is null || _ran is not { } ran || _result is not { } result) return;
        var pair = IgnoredPair.Of(row.Pair, ran.FolderA, ran.FolderB);
        var (ignored, problem) = await Task.Run(() => ScanRows.ChangeIgnored(ran.FolderA, pair, !row.Ignored));
        if (ignored is null) { Status = problem!; return; }
        if (!ReferenceEquals(result, _result) || IsRunning) return;   // a run started meanwhile reads the file itself
        int at = Rows.IndexOf(row);
        _ignored = ignored;
        SetResult(result, ran.FolderA, ran.FolderB, ran.AliasA, ran.AliasB, ran.Options);
        if (at >= 0 && Rows.Count > 0) SelectedRow = Rows[Math.Min(at, Rows.Count - 1)];   // the next pair, not the top of the table
        Status = (row.Ignored ? "Back in the table: " : "Ignored (Show, Ignored brings it back): ") + $"{row.ScanA} with {row.ScanB}" + ". " + Status;
    }

    /// <summary>Saves or removes the form's fix and runs the comparison again: Save, Remove, and Apply (form left open).</summary>
    private async Task AnswerAsync(ScanHeaderFixes fixes, HeaderFixViewModel form, HeaderFixOutcome outcome)
    {
        var (said, changed) = ScanRows.Answer(fixes, form, outcome);
        if (said is not null) Status = said;
        if (!changed) return;
        // Scans vs scans runs in a moment and a fix to one set can change the other's pairs, so the whole comparison runs
        // again with the fix (MP3).
        await RunCommand.ExecuteAsync(null);
        Status = $"{said} Ran again: " + Status;
    }
    [ObservableProperty] private ProfileComparisonResult? _selectedResult;
    [ObservableProperty] private ProfilePlotLabels? _selectedLabels;
    [ObservableProperty, NotifyCanExecuteChangedFor(nameof(SavePlotCommand))] private bool _canSavePlot;

    // ---- export ----
    [ObservableProperty] private string _plotFormat = "png";
    [ObservableProperty] private PlotSelection _exportPlots = PlotSelection.Failing;

    [RelayCommand]
    private async Task BrowseAAsync()
    {
        var picked = await _folders.PickAsync(_pickFolder, "Reference: a folder of PTW mcc scans", "ScansVsScans.Reference", FolderA, FolderB);
        if (picked is not null) FolderA = picked;
    }

    [RelayCommand]
    private async Task BrowseBAsync()
    {
        var picked = await _folders.PickAsync(_pickFolder, "Evaluated: a folder of PTW mcc scans", "ScansVsScans.Evaluated", FolderB, FolderA);
        if (picked is not null) FolderB = picked;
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
        string a = FolderA.Trim(), b = FolderB.Trim(), exclude = ExcludeFolders.Trim();
        string aliasA = Alias(AliasA, ScanSetRows.DefaultAliasA), aliasB = Alias(AliasB, ScanSetRows.DefaultAliasB);
        var (done, found) = await FolderLook.Async<(ScanHeaderFixes? A, ScanHeaderFixes? B, IgnoredPairs? Ignored, string? Problem)>(() =>
        {
            if (!Directory.Exists(a)) return (null, null, null, "Choose the reference: a folder of PTW mcc scans.");
            if (!Directory.Exists(b)) return (null, null, null, "Choose the evaluated set: a folder of PTW mcc scans.");
            if (aliasA == aliasB) return (null, null, null, "Give the two sets different names.");
            // The folders are checked above, so this is the pattern and the criterion.
            if (ScanRows.Refusal(a, b, null, ScanRows.NullIfBlank(exclude), options) is { } refusal) return (null, null, null, refusal);
            var (inA, problemA) = ScanRows.LoadFixes(a);
            var (inB, problemB) = ScanRows.LoadFixes(b);
            var (left, problemIgnored) = ScanRows.LoadIgnored(a);
            return (inA, inB, left, problemA ?? problemB ?? problemIgnored);
        }, Looking);
        if (!done) { Status = "Cancelled."; return; }
        if (found.Problem is not null)
        {
            Status = found.Problem;
            _logFile.Write("Scans vs scans, not started: " + Status, a, b);
            return;
        }
        var (fixesA, fixesB) = (found.A!, found.B!);

        IsRunning = true;
        _cancel = new CancellationTokenSource();
        var token = _cancel.Token;
        var log = _logFile.Start("Scans vs scans", new[]
        {
            options.ToString(), $"Excluded folders: {(exclude.Length == 0 ? "none" : "set")}",
        }, a, b);
        var progress = new Progress<string>(m => { Status = m; log.Progress(m); });
        Status = "Reading the scans";
        try
        {
            var result = await Task.Run(() => ScanSetBatch.Run(a, b, new ScanSetOptions(options, ScanRows.NullIfBlank(exclude), fixesA, fixesB),
                m => ((IProgress<string>)progress).Report(m), token), token);
            _ignored = found.Ignored!;
            SetResult(result, a, b, aliasA, aliasB, options);
            _runLog = log;
            log.Errors("file(s) or folder(s) not read", result.UnreadableA.Concat(result.UnreadableB).Select(u => ((string?)u.Reason, (string?)u.Path, (string?)null)));
            log.Errors("pair(s) not compared", result.Rows.Select(r => (r.Failure, (string?)r.A.File, (string?)r.B.File)));
            log.Say(ScanSetRows.Summary(_shown!, _all, options, ScanSetRows.Sides(ScanSetRows.DefaultAliasA, ScanSetRows.DefaultAliasB)));
        }
        catch (OperationCanceledException) { Status = "Cancelled; the rows shown are from the run before."; log.Say("Cancelled"); }
        catch (Exception ex)
        { Status = $"Failed: {ex.GetType().Name}: {ex.Message}"; log.Failed("The run", ex); }
        finally
        {
            IsRunning = false;
            _cancel.Dispose();
            _cancel = null;
        }
    }

    private static string Alias(string alias, string fallback) => string.IsNullOrWhiteSpace(alias) ? fallback : alias.Trim();

    private bool CanCancel() => IsRunning;

    [RelayCommand(CanExecute = nameof(CanCancel))]
    private void Cancel() => _cancel?.Cancel();

    /// <summary>Shows a finished batch: its rows, the filter choices, the scans that didn't pair.</summary>
    public void SetResult(ScanSetResult result, string folderA, string folderB, string aliasA, string aliasB, ProfileComparisonOptions options)
    {
        ArgumentNullException.ThrowIfNull(result);
        _result = result;
        _ran = new RunInputs(folderA, folderB, aliasA, aliasB, options);
        var shown = _ignored.Split(result, folderA, folderB);
        if (NewestOnly) shown = RepeatedScans.NewestOnly(shown);
        _shown = shown;
        _all = ScanSetRows.Build(shown, folderA, folderB);
        _ignoredRows = ScanSetRows.Build(shown, folderA, folderB, shown.Ignored);
        _outdatedRows = ScanSetRows.Build(shown, folderA, folderB, shown.Outdated);
        Unpaired.Clear();
        foreach (var line in ScanSetRows.Unpaired(shown, folderA, folderB, aliasA, aliasB)) Unpaired.Add(line);
        string? curve = SelectedCurve;
        _refilling = true;
        EnergyFilter.SetChoices(ScanSetRows.Energies(_all));
        ChamberFilter.SetChoices(ScanSetRows.Chambers(_all));
        Curves.Clear();
        foreach (var c in ScanSetRows.Curves(_all)) Curves.Add(c);
        SelectedCurve = curve is not null && Curves.Contains(curve) ? curve : ScanRows.AnyCurve;
        _refilling = false;
        RefillFields();
        HasResult = true;
        HasRows = _all.Count + _ignoredRows.Count + _outdatedRows.Count > 0;
        Refilter();
        Status = ScanSetRows.Summary(shown, _all, options, ScanSetRows.Sides(aliasA, aliasB));
        FixesLightA.Ran(folderA, result.FixedScansA, result.UnusedFixesA.Count);
        FixesLightB.Ran(folderB, result.FixedScansB, result.UnusedFixesB.Count);
    }

    private bool _refilling;

    private bool CanClear() => HasResult && !IsRunning;

    /// <summary>Empties the results: pairs, unpaired scans, filters' choices and the plot. Folders, names and the criterion stay,
    /// ready to run again (crcrewso, 2026-12-01: "a clear button for the two scan tabs", results only).</summary>
    [RelayCommand(CanExecute = nameof(CanClear))]
    private void Clear()
    {
        _result = null;
        _ran = null;
        _all = _ignoredRows = _outdatedRows = Array.Empty<ScanSetRow>();
        _ignored = IgnoredPairs.Empty;
        _shown = null;
        Unpaired.Clear();
        _refilling = true;
        EnergyFilter.SetChoices(Array.Empty<string>());
        ChamberFilter.SetChoices(Array.Empty<string>());
        Curves.Clear();
        Curves.Add(ScanRows.AnyCurve);
        SelectedCurve = ScanRows.AnyCurve;
        _refilling = false;
        RefillFields();
        HasResult = false;
        HasRows = false;
        Refilter();
        Status = StartStatus;
    }

    private void RefillFields()
    {
        var energies = EnergyFilter.Checked;
        FieldFilter.SetChoices(ScanSetRows.Fields(energies is null ? _all : _all.Where(r => energies.Contains(r.Energy))));
    }

    partial void OnSelectedCurveChanged(string? value) { if (!_refilling) Refilter(); }
    partial void OnShowChanged(string value) => Refilter();
    partial void OnFindChanged(string value) => Refilter();

    /// <summary>Show, Outdated lists the pairs Newest only left out, rather than nothing.</summary>
    private bool ListsLeftOut => Show == ScanRows.OutdatedPairs && _outdatedRows.Count > 0;

    private void Refilter()
    {
        var from = Show == ScanRows.IgnoredOnly ? _ignoredRows : ListsLeftOut ? _outdatedRows : _all;
        var keep = ScanSetRows.Filter(from, EnergyFilter.Checked, FieldFilter.Checked, SelectedCurve, Show, Find, ChamberFilter.Checked);
        var previous = SelectedRow;
        Rows.Clear();
        foreach (var r in keep) Rows.Add(r);
        FlagKey = RowFlag.Key(keep.Select(r => r.Flags));
        Listed = !HasResult ? "" : HelpText.Listed(keep.Count, from.Count, "pair");
        SelectedRow = keep.FirstOrDefault(r => ReferenceEquals(r, previous)) ?? keep.FirstOrDefault();
    }

    partial void OnSelectedRowChanged(ScanSetRow? value)
    {
        if (value?.Pair.Result is { } result && _ran is not null)
        {
            SelectedLabels = ScanSetRows.Labels(value, _ran.AliasA, _ran.AliasB);
            SelectedResult = result;
        }
        else
        {
            SelectedLabels = null;
            SelectedResult = null;
        }
        CanSavePlot = SelectedResult is not null;
        Details = value is null || _ran is null ? "" : ScanSetRows.Details(value, _ran.AliasA, _ran.AliasB);
    }

    private void NoteCriterionChanged()
    {
        if (_ran is null || IsRunning || Options == _ran.Options) return;
        var sides = ScanSetRows.Sides(_ran.AliasA, _ran.AliasB);
        Status = $"The rows are at {ProfilePlot.Criterion(_ran.Options, sides)}; run again to compare at {ProfilePlot.Criterion(Options, sides)}.";
    }

    [RelayCommand(CanExecute = nameof(CanSavePlot))]
    private async Task SavePlotAsync()
    {
        if (SelectedRow is not { } row || SelectedResult is not { } result || SelectedLabels is not { } labels) return;
        var folder = await _folders.PickToSaveAsync(_pickFolder, "Folder for the plot", "ScansVsScans.Plot", FolderA);
        if (folder is null) return;
        string path = Path.Combine(folder, ScanSetRows.PlotFileName(row, PlotFormat));
        try { ProfilePlot.Save(result, labels, path); Status = $"Saved {path}"; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException) { Status = $"The plot couldn't be saved: {ex.Message}"; _logFile.Failed("Saving a plot", ex); }
    }

    private bool CanUseResult() => HasResult && !IsRunning;

    /// <summary>The run paired something: the filters and Save plots of listed pairs need rows (UX15 S3).</summary>
    [ObservableProperty, NotifyCanExecuteChangedFor(nameof(SaveListedPlotsCommand))] private bool _hasRows;
    private bool CanUseRows() => HasRows && !IsRunning;

    /// <summary>The figure's text with no pair drawn.</summary>
    public string EmptyFigure => ScanRows.EmptyFigure(HasResult, HasRows);

    /// <summary>A plot of every listed row that has a comparison, into a new folder inside the one the user picks, filed as the export's.</summary>
    [RelayCommand(CanExecute = nameof(CanUseRows))]
    private async Task SaveListedPlotsAsync()
    {
        if (_ran is null || Rows.Count == 0) return;
        if (Show == ScanRows.IgnoredOnly) { Status = "Ignored pairs aren't exported: choose another Show."; return; }
        if (ListsLeftOut) { Status = "These pairs are left out: untick Newest only to save their plots."; return; }
        var folder = await _folders.PickToSaveAsync(_pickFolder, "Folder for the plots", "ScansVsScans.Plots", FolderA);
        if (folder is null) return;
        var rows = Rows.Where(r => r.Pair.Result is not null).ToArray();
        var (format, aliasA, aliasB, name) = (PlotFormat, _ran.AliasA, _ran.AliasB, _ran.Stem + "-plots");
        string made = "";
        var cancel = _cancel = new CancellationTokenSource();
        IsRunning = true;
        try
        {
            int saved = 0;
            var progress = new Progress<string>(m => { if (IsRunning) Status = m; });
            var failed = await Task.Run(() => ScanSetRows.SavePlots(made = ExportFolder.New(folder, name), rows, aliasA, aliasB, format, (_, _) => Interlocked.Increment(ref saved),
                ((IProgress<string>)progress).Report, cancel.Token));
            Status = $"Saved {saved} plot(s) in {made}" + (Rows.Count > rows.Length ? $"; {Rows.Count - rows.Length} listed row(s) have no comparison to draw" : "")
                + (failed.Count > 0 ? $"; {failed[0]}" + (failed.Count > 1 ? $", and {failed.Count - 1} more" : "") : "");
        }
        catch (OperationCanceledException) { Status = $"Cancelled: the plots drawn before it stopped are in {made}"; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException) { Status = $"The plots couldn't be saved: {ex.Message}"; _logFile.Failed("Saving the plots", ex); }
        finally { IsRunning = false; _cancel = null; cancel.Dispose(); }
    }

    /// <summary>The results and unpaired CSVs, and the plots <see cref="ExportPlots"/> asks for, into a new folder inside the one the user picks.</summary>
    [RelayCommand(CanExecute = nameof(CanUseResult))]
    private async Task ExportAsync()
    {
        if (_shown is null || _ran is null) return;
        var folder = await _folders.PickToSaveAsync(_pickFolder, "Folder for the results", "ScansVsScans.Export", FolderA);
        if (folder is null) return;
        var (result, ran, rows, plots, format) = (_shown, _ran, _all, ExportPlots, PlotFormat);
        var cancel = _cancel = new CancellationTokenSource();
        IsRunning = true;
        try
        {
            var progress = new Progress<string>(m => Status = m);
            string? log = _runLog?.Text;
            Status = await Task.Run(() => ScanSetRows.Export(folder, ran.Stem, rows, result, ran.FolderA, ran.FolderB, ran.AliasA, ran.AliasB, ran.Options,
                plots, format, m => ((IProgress<string>)progress).Report(m), log, cancel.Token));
            _runLog?.Say("Exported");
        }
        catch (OperationCanceledException) { Status = ExportFolder.Cancelled; _runLog?.Say(Status); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException) { Status = $"The results couldn't be written: {ex.Message}"; _runLog?.Failed("The export", ex); }
        finally { IsRunning = false; _cancel = null; cancel.Dispose(); }
    }
}
