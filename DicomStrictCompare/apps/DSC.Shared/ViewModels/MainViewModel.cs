using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DSC.Library.Matching;
using DSC.Library.Comparing;
using DSC.Shared.Logging;

namespace DSC.Shared.ViewModels;

/// <summary>One criterion row in the editable criteria list.</summary>
public sealed partial class CriterionViewModel : ObservableObject
{
    [ObservableProperty, NotifyPropertyChangedFor(nameof(Label))] private double _doseDifferencePercent = 2.0;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(Label))] private double _distanceMm = 2.0;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(Label))] private double _thresholdPercent = 10.0;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(Label)), NotifyPropertyChangedFor(nameof(Scope))] private bool _global = true;

    /// <summary>Global or local as the windows list it: "Global reference dose" or "Each point (local)".</summary>
    public string Scope { get => DisplayNames.Scope(Global); set => Global = value != DisplayNames.Local; }
    public static IReadOnlyList<string> ScopeChoices => DisplayNames.ScopeChoices;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(Label))] private bool _gamma;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(Label))] private BeamsCompared _appliesTo = BeamsCompared.Both;

    /// <summary>The criterion in one line, as the criteria list shows it: "Gamma 3%/2 mm/10%, global" (crcrewso, 2026-11-30).</summary>
    public string Label => ToSpec().Label;

    /// <summary>The choices for the "Applies to" column.</summary>
    public static IReadOnlyList<BeamsCompared> AppliesToChoices { get; } = Enum.GetValues<BeamsCompared>();

    public CriterionViewModel() { }

    public CriterionViewModel(DtaSpec spec)
    {
        _doseDifferencePercent = spec.DoseDifferencePercent;
        _distanceMm = spec.DistanceMm;
        _thresholdPercent = spec.ThresholdPercent;
        _global = spec.Global;
        _gamma = spec.Gamma;
        _appliesTo = spec.AppliesTo;
    }

    public DtaSpec ToSpec() => new(DoseDifferencePercent, DistanceMm, ThresholdPercent, Global, Gamma, AppliesTo);
}

/// <summary>
/// The whole window's state, for the Avalonia window, which is MVVM. It knows nothing about controls: it exposes properties and
/// commands and the view binds to them. The only platform touch, picking a folder, is injected.
/// </summary>
public sealed partial class MainViewModel : ObservableObject
{
    /// <summary>(title, suggested start folder or null) to the folder picked or null.</summary>
    private readonly Func<string, string?, Task<string?>> _pickFolder;
    private CancellationTokenSource? _cancel;

    /// <summary>Where every tab's Browse and Save dialogs open.</summary>
    public LastFolders Folders { get; } = new();

    /// <param name="settingsPath">The machine settings file to load and keep (<see cref="MachineSettings.DefaultPath"/> in the apps); null keeps nothing.</param>
    public MainViewModel(Func<string, string?, Task<string?>> pickFolder, string? settingsPath = null, AppLog? logFile = null)
    {
        _pickFolder = pickFolder;
        LogFile = logFile ?? AppLog.None;
        Viewer = new ViewerViewModel { LogFile = LogFile };
        SettingsPath = settingsPath;
        foreach (var item in ProfileMetricItems) item.PropertyChanged += (_, _) => MetricsChanged();
        if (settingsPath is not null)
        {
            var file = MachineSettings.Load(settingsPath, out var problem, out var state);
            LoadSettings(file);
            _saved = MachineSettings with
            {
                LastDosesVsDoses = file.LastDosesVsDoses, LastDosesVsScans = file.LastDosesVsScans, LastScansVsScans = file.LastScansVsScans, LastWindow = file.LastWindow,
                LastFolders = file.LastFolders,
            };
            if (problem is not null)
            {
                Status = problem;
                LogFile.Write("Settings: " + problem, settingsPath);
            }
            SettingsLight = FileLight.Settings(settingsPath, state, state switch
            {
                LightState.None => "not made yet, defaults in use",
                LightState.Check => "loaded, with a note",
                LightState.Problem => "can't be read, defaults in use",
                _ => "loaded",
            }) with { Hover = problem ?? settingsPath };
        }
        foreach (var d in DtaSpec.Defaults) Criteria.Add(new CriterionViewModel(d));
        Criteria.CollectionChanged += (_, _) =>
        {
            MoveCriterionUpCommand.NotifyCanExecuteChanged();
            MoveCriterionDownCommand.NotifyCanExecuteChanged();
        };
        PlanFilter.Changed += (_, _) => RefilterResults();
        CriterionFilter.Changed += (_, _) => RefilterResults();
        Graph = new GraphViewModel(ComparisonRunner.LoadGrid) { LogFile = LogFile };
        Scans = new ScanComparisonViewModel(pickFolder, LogFile, Folders);
        ScanSets = new ScanSetViewModel(pickFolder, LogFile, Folders);
        // What a run was given is worth keeping even if the window never closes properly.
        PropertyChanged += (_, e) => { if (e.PropertyName == nameof(IsRunning) && IsRunning) Remember(); };
        Scans.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(Scans.IsRunning) && Scans.IsRunning) Remember(); };
        ScanSets.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(ScanSets.IsRunning) && ScanSets.IsRunning) Remember(); };
    }

    /// <summary>The source folder is offered to the Doses vs scans tab until a doses folder is chosen there.</summary>
    partial void OnReferenceFolderChanged(string value) => Scans.OfferDosesFolder(value);

    /// <summary>The Graphs tab: curves out of the matched pairs of the last run (crcrewso, 2026-11-09: "implement the graph feature").</summary>
    public GraphViewModel Graph { get; }

    /// <summary>The Doses vs scans tab: its own folders, criterion and results (crcrewso, 2026-11-17).</summary>
    public ScanComparisonViewModel Scans { get; }

    /// <summary>The Scans vs scans tab (2026-11-30): two folders of scans compared with each other.</summary>
    public ScanSetViewModel ScanSets { get; }

    /// <summary>The difference viewer (2026-11-18): a result row's pair as gamma and % difference maps in NiiVue.</summary>
    public ViewerViewModel Viewer { get; }

    /// <summary>This launch's log file, which every tab writes to (FX43).</summary>
    public AppLog LogFile { get; }

    /// <summary>The last run's own lines, for its export; null before one.</summary>
    private RunLog? _runLog;

    /// <summary>Opens a result row's pair in the viewer with the row's criterion and maximum; false for a row without its pair's paths.</summary>
    public bool ViewDifference(ResultRow row)
    {
        // The row carries its pair's paths and maximum, so this works while the run goes on (crcrewso, 2026-11-30).
        if (row.SourcePath is null || row.TargetPath is null) return false;
        _ = Viewer.ShowAsync(row, _sides.Reference, _sides.Evaluated);
        return true;
    }

    /// <summary>
    /// The folder a Browse dialog opens in for a box holding <paramref name="path"/>: its parent (crcrewso, 2026-11-08), so
    /// the folders beside it are listed. <see cref="LastFolders"/> has what follows for an empty box.
    /// </summary>
    public static string? ParentOf(string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return null;
        try
        {
            string full = Path.GetFullPath(path.Trim());
            string? parent = Path.GetDirectoryName(full);
            if (parent is not null && Directory.Exists(parent)) return parent;
            return Directory.Exists(full) ? full : null;
        }
        catch
        {
            return null;
        }
    }

    [ObservableProperty] private string _referenceFolder = "";
    [ObservableProperty] private string _evaluatedFolder = "";
    [ObservableProperty] private string _referenceAlias = "Reference";
    [ObservableProperty] private string _evaluatedAlias = "Evaluated";

    /// <summary>Each folder's algorithm, for doses whose plan label and beam name name none (crcrewso, 2026-11-16).</summary>
    [ObservableProperty] private string _referenceAlgorithm = "";
    [ObservableProperty] private string _evaluatedAlgorithm = "";
    /// <summary>How doses pair: one of <see cref="MatchModes.Window"/>, plan label and beam name by default; plan UID only from the command line.</summary>
    [ObservableProperty] private DoseMatchStrategy _matchStrategy = DoseMatchStrategy.PlanLabelAndBeamName;
    /// <summary>The beam-parameter match's settings as text (<see cref="BeamMatchSettings.Format"/>), chosen in its pop-up.</summary>
    [ObservableProperty] private string _beamMatch = BeamMatchSettings.Default.Format();
    public BeamMatchSettings BeamMatchSettings => BeamMatchSettings.Parse(BeamMatch) ?? BeamMatchSettings.Default;

    // One per radio button: a radio sets the strategy when checked.
    public bool MatchByPlanLabelAndBeamName { get => MatchStrategy == DoseMatchStrategy.PlanLabelAndBeamName; set { if (value) MatchStrategy = DoseMatchStrategy.PlanLabelAndBeamName; } }
    public bool MatchByIdentifier { get => MatchStrategy == DoseMatchStrategy.Identifier; set { if (value) MatchStrategy = DoseMatchStrategy.Identifier; } }
    public bool MatchByBeamParameters { get => MatchStrategy == DoseMatchStrategy.BeamParameters; set { if (value) MatchStrategy = DoseMatchStrategy.BeamParameters; } }

    partial void OnMatchStrategyChanged(DoseMatchStrategy value)
    {
        OnPropertyChanged(nameof(MatchByPlanLabelAndBeamName));
        OnPropertyChanged(nameof(MatchByIdentifier));
        OnPropertyChanged(nameof(MatchByBeamParameters));
    }

    /// <summary>
    /// The "Max" setting: Global Max, or CAX where the source plan's jaws are on axis (falling back to Global Max).
    /// </summary>
    // CAX Max by default (crcrewso, 2026-11-18); it falls back to Global Max where the jaws aren't on the axis.
    [ObservableProperty] private MaximumKind _maximum = MaximumKind.CaxMax;
    public IReadOnlyList<MaximumKind> MaximumChoices { get; } = Enum.GetValues<MaximumKind>();

    // ---- Machine settings: the Settings tab, kept in MachineSettings' file. None changes a count. ----

    /// <summary>The comparison engine; HandWritten, the reference, unless chosen. Used by both tabs.</summary>
    [ObservableProperty] private ComparerKind _engine = ComparerKind.HandWritten;

    /// <summary>The engines by plain name, with what each does (crcrewso, 2026-11-17); the setting keeps its code name.</summary>
    public IReadOnlyList<EngineChoice> EngineChoices => EngineChoice.All;

    /// <summary>The list's choice: the engine as an <see cref="EngineChoice"/>.</summary>
    public EngineChoice SelectedEngine
    {
        get => EngineChoice.For(Engine);
        set { if (value is not null) Engine = value.Kind; }
    }

    /// <summary>What the chosen engine does, for the line under the list.</summary>
    public string EngineDescription => SelectedEngine.Description;

    /// <summary>
    /// CPU threads, from 1 to every logical processor, SMT included, defaulting to the recommended one, one per usable
    /// core (crcrewso, 2026-11-15). Steps per <see cref="MachineSettings.ThreadCounts"/>. Saved as null when the
    /// recommended count is chosen, so the file follows the machine.
    /// </summary>
    [ObservableProperty] private ThreadChoice _threads = ChoiceFor(null);
    public IReadOnlyList<ThreadChoice> ThreadChoices => AllThreadChoices;
    private static readonly ThreadChoice[] AllThreadChoices = MachineSettings.ThreadCounts(CpuTopology.MaxThreads, CpuTopology.PhysicalCores)
        .Select(n => new ThreadChoice(n, n == CpuTopology.PhysicalCores)).ToArray();
    private static ThreadChoice ChoiceFor(int? threads)
    {
        int listed = MachineSettings.ListedThreads(AllThreadChoices.Select(c => c.Count).ToArray(), threads);
        return AllThreadChoices.First(c => c.Count == listed);
    }

    /// <summary>Pairs compared at once; 0 chooses from free memory (BatchComparer.PairsAtOnce).</summary>
    [ObservableProperty] private int _pairsAtOnce;

    /// <summary>Read each target only where the criteria and the edge check use it (not for gamma). Same counts.</summary>
    [ObservableProperty] private bool _partialTargetReads = MachineSettings.Defaults.PartialTargetReads;

    /// <summary>Files read at once into a queue ahead of the comparison; 0 has each worker read its own pair.</summary>
    [ObservableProperty] private int _readers = MachineSettings.Defaults.Readers;

    /// <summary>Loaded pairs the queue holds, when Readers is above 0.</summary>
    [ObservableProperty] private int _pairsHeld = MachineSettings.Defaults.PairsHeld;

    /// <summary>How a dose's algorithm is read from its names: <c>Algorithm = token, token; ...</c> (Settings tab).</summary>
    [ObservableProperty] private string _algorithmNames = DSC.Library.Matching.AlgorithmTokens.Default.ToString();
    /// <summary>Machines' other names, for matching by beam parameters (crcrewso, 2026-12-04); empty for none.</summary>
    [ObservableProperty] private string _machineNames = "";

    /// <summary>The Machine names setting, or none when it doesn't parse (the status line says why).</summary>
    public NameAliases ParsedMachineNames
    {
        get
        {
            try { return NameAliases.Parse(MachineNames); }
            catch (FormatException ex) { Status = $"Machine names not understood, so none are used: {ex.Message}"; return NameAliases.None; }
        }
    }

    /// <summary>Energies' other names, as 15X = 16X (crcrewso, 2026-12-04); empty for none.</summary>
    [ObservableProperty] private string _energyNames = "";

    public NameAliases ParsedEnergyNames
    {
        get
        {
            try { return NameAliases.Parse(EnergyNames); }
            catch (FormatException ex) { Status = $"Energy names not understood, so none are used: {ex.Message}"; return NameAliases.None; }
        }
    }

    /// <summary>The list as parsed, or the default when the text doesn't parse (the Status line says why).</summary>
    public DSC.Library.Matching.AlgorithmTokens ParsedAlgorithmTokens
    {
        get
        {
            try { return DSC.Library.Matching.AlgorithmTokens.Parse(AlgorithmNames); }
            catch (FormatException ex) { Status = $"Algorithm names not understood, using the default list: {ex.Message}"; return DSC.Library.Matching.AlgorithmTokens.Default; }
        }
    }

    /// <summary>Light, dark or the system's colours; each window applies it as it changes.</summary>
    [ObservableProperty] private AppTheme _theme = AppTheme.System;
    public IReadOnlyList<AppTheme> ThemeChoices { get; } = Enum.GetValues<AppTheme>();

    /// <summary>The compact view, as chosen; what the window shows is <see cref="ShowsCompact"/>.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowsCompact), nameof(CompactForSize))]
    private bool _compactView = MachineSettings.Defaults.CompactView;

    /// <summary>The smallest window the standard view is meant for, in the system's scaled pixels (crcrewso, 2026-12-29).</summary>
    public const int StandardWidth = 1200, StandardHeight = 780;

    /// <summary>False in a window too small for the standard view. Never saved: the choice comes back with the room.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowsCompact), nameof(CompactForSize))]
    private bool _standardFits = true;

    /// <summary>The compact view is on screen: chosen, or for want of room. The app applies it to its windows.</summary>
    public bool ShowsCompact => CompactView || !StandardFits;

    /// <summary>The standard view is chosen but the window is too small for it; the Settings tab says so.</summary>
    public bool CompactForSize => !CompactView && !StandardFits;

    /// <summary>The window's size, as it opens and changes.</summary>
    public void FitTo(double width, double height) => StandardFits = width >= StandardWidth && height >= StandardHeight;

    /// <summary>The scans tabs' table beside the figure or above it; each window rearranges both tabs as it changes.</summary>
    [ObservableProperty] private ScansLayout _scansLayout = ScansLayout.Left;
    /// <summary>The Results table's column order and hidden columns, kept with the settings; the window applies them.</summary>
    [ObservableProperty] private string[]? _resultsColumnOrder;
    [ObservableProperty] private string[]? _resultsHiddenColumns;
    /// <summary>The same for the Doses vs scans and Scans vs scans Pairs tables.</summary>
    [ObservableProperty] private string[]? _scanPairsColumnOrder;
    [ObservableProperty] private string[]? _scanPairsHiddenColumns;
    [ObservableProperty] private string[]? _scanSetPairsColumnOrder;
    [ObservableProperty] private string[]? _scanSetPairsHiddenColumns;

    /// <summary>The Settings tab's profile metrics, a tick each (crcrewso, 2026-12-03); the plots and exports follow them.</summary>
    public IReadOnlyList<ProfileMetricItem> ProfileMetricItems { get; } = DSC.Library.Profiles.ProfileMetricChoice.Metrics
        .Select(m => new ProfileMetricItem(m.Metric, m.Label, HelpText.ProfileMetric(m.Metric))
            { IsChecked = DSC.Library.Profiles.ProfileMetricChoice.DefaultSet.Contains(m.Metric) }).ToArray();
    [ObservableProperty] private DSC.Library.Profiles.IecBanding _iecBanding = DSC.Library.Profiles.IecBanding.FullField;

    /// <summary>The banding as the Settings tab's tick: the IEC region per half-field, as FauxPID's code does.</summary>
    public bool IecHalfField
    {
        get => IecBanding == DSC.Library.Profiles.IecBanding.HalfField;
        set => IecBanding = value ? DSC.Library.Profiles.IecBanding.HalfField : DSC.Library.Profiles.IecBanding.FullField;
    }

    /// <summary>PM2: measured profiles' metrics about their session's field centre (one shift per session and axis).</summary>
    [ObservableProperty] private bool _metricsAboutSessionCentre;
    partial void OnMetricsAboutSessionCentreChanged(bool value) => MetricsChanged();

    /// <summary>The figures' metrics box also names the detector (crcrewso, 2026-12-30).</summary>
    [ObservableProperty] private bool _metricsDetector;
    partial void OnMetricsDetectorChanged(bool value) => MetricsChanged();

    /// <summary>UX25: the profile figures' legend of file names and colours; the windows' figures and the saved images follow it.</summary>
    [ObservableProperty] private bool _profileLegend = true;
    partial void OnProfileLegendChanged(bool value)
    {
        DSC.Plots.ProfilePlot.LegendShown = value;
        SaveSettings();
    }

    /// <summary>
    /// Fixed depth offsets in mm by detector and modality, negative toward the surface (crcrewso, 2026-12-21: "support
    /// electron/photon diode/ion chamber having negative depth for depth correction"); the scans tabs' next run takes them.
    /// </summary>
    [ObservableProperty] private double _depthOffsetChamberPhotonMm;
    [ObservableProperty] private double _depthOffsetChamberElectronMm;
    [ObservableProperty] private double _depthOffsetDiodePhotonMm;
    [ObservableProperty] private double _depthOffsetDiodeElectronMm;
    partial void OnDepthOffsetChamberPhotonMmChanged(double value) => DepthOffsetsChanged();
    partial void OnDepthOffsetChamberElectronMmChanged(double value) => DepthOffsetsChanged();
    partial void OnDepthOffsetDiodePhotonMmChanged(double value) => DepthOffsetsChanged();
    partial void OnDepthOffsetDiodeElectronMmChanged(double value) => DepthOffsetsChanged();

    /// <summary>The four offsets, each held within ±<see cref="DSC.Library.Profiles.DepthOffsets.LimitMm"/> mm.</summary>
    public DSC.Library.Profiles.DepthOffsets DepthOffsets => new(Held(DepthOffsetChamberPhotonMm), Held(DepthOffsetChamberElectronMm),
        Held(DepthOffsetDiodePhotonMm), Held(DepthOffsetDiodeElectronMm));

    private static double Held(double mm) => double.IsFinite(mm)
        ? Math.Clamp(mm, -DSC.Library.Profiles.DepthOffsets.LimitMm, DSC.Library.Profiles.DepthOffsets.LimitMm) : 0;

    private void DepthOffsetsChanged()
    {
        DSC.Shared.Graphs.ScanRows.Offsets = DepthOffsets;
        SaveSettings();
    }

    /// <summary>The ticked metrics, the banding and the axis, as the plots and exports read them.</summary>
    public DSC.Library.Profiles.ProfileMetricChoice MetricChoice =>
        new(ProfileMetricItems.Where(i => i.IsChecked).Select(i => i.Metric), IecBanding, MetricsAboutSessionCentre, MetricsDetector);

    private void ApplyMetrics() => DSC.Library.Profiles.ProfileMetricChoice.Current = MetricChoice;

    /// <summary>Where the machine settings are kept, or null for not kept (tests).</summary>
    public string? SettingsPath { get; }
    private bool _loadingSettings;
    /// <summary>The settings as last read or saved, so a save writes only what changed since (<see cref="DSC.Shared.MachineSettings.Save"/>).</summary>
    private MachineSettings? _saved;
    /// <summary>Which graphics card, by part of its name: set in the file only, and kept.</summary>
    private string? _device;

    /// <summary>The settings file, whether it was read, and when it was last saved.</summary>
    [ObservableProperty] private FileLight _settingsLight = FileLight.Off;

    /// <summary>The Settings tab's values as a <see cref="MachineSettings"/>.</summary>
    public MachineSettings MachineSettings => new()
    {
        Engine = Engine,
        Threads = Threads.Recommended ? null : Threads.Count,
        PairsAtOnce = PairsAtOnce > 0 ? PairsAtOnce : null,
        PartialTargetReads = PartialTargetReads,
        Readers = Math.Max(0, Readers),
        PairsHeld = Math.Max(1, PairsHeld),
        Device = _device,
        AlgorithmTokens = AlgorithmNames == DSC.Library.Matching.AlgorithmTokens.Default.ToString() ? null : AlgorithmNames,
        MachineNames = string.IsNullOrWhiteSpace(MachineNames) ? null : MachineNames,
        EnergyNames = string.IsNullOrWhiteSpace(EnergyNames) ? null : EnergyNames,
        Theme = Theme,
        CompactView = CompactView,
        ScansLayout = ScansLayout,
        GpuFloat = GpuFloat,
        ResultsColumnOrder = ResultsColumnOrder,
        ResultsHiddenColumns = ResultsHiddenColumns,
        ScanPairsColumnOrder = ScanPairsColumnOrder,
        ScanPairsHiddenColumns = ScanPairsHiddenColumns,
        ScanSetPairsColumnOrder = ScanSetPairsColumnOrder,
        ScanSetPairsHiddenColumns = ScanSetPairsHiddenColumns,
        ProfileMetrics = MachineSettings.MetricsToSave(ProfileMetricItems.Where(i => i.IsChecked).Select(i => i.Metric)),
        IecBanding = IecBanding,
        MetricsAboutSessionCentre = MetricsAboutSessionCentre,
        MetricsDetector = MetricsDetector,
        ProfileLegend = ProfileLegend,
        DepthOffsetChamberPhotonMm = DepthOffsets.ChamberPhotonMm,
        DepthOffsetChamberElectronMm = DepthOffsets.ChamberElectronMm,
        DepthOffsetDiodePhotonMm = DepthOffsets.DiodePhotonMm,
        DepthOffsetDiodeElectronMm = DepthOffsets.DiodeElectronMm,
        BeamMatch = BeamMatchSettings.Format() == BeamMatchSettings.Default.Format() ? null : BeamMatchSettings.Format(),
        StartWhereLeftOff = StartWhereLeftOff,
        LastDosesVsDoses = !StartWhereLeftOff ? null : _remembers ? Last.Unless(LastUsed) : _saved?.LastDosesVsDoses,
        LastDosesVsScans = !StartWhereLeftOff ? null : _remembers ? Last.Unless(Scans.LastUsed) : _saved?.LastDosesVsScans,
        LastScansVsScans = !StartWhereLeftOff ? null : _remembers ? Last.Unless(ScanSets.LastUsed) : _saved?.LastScansVsScans,
        LastWindow = !StartWhereLeftOff ? null : !_remembers ? _saved?.LastWindow : Window == new LastWindow() ? null : Window,
        LastFolders = !StartWhereLeftOff ? null : _remembers ? Folders.Kept : _saved?.LastFolders,
    };

    // ---- the last time's folders, criteria, filters and window (crcrewso, 2026-12-29) ----

    [ObservableProperty] private bool _startWhereLeftOff = true;
    partial void OnStartWhereLeftOffChanged(bool value) => SaveSettings();

    /// <summary>False until <see cref="Apply"/> has put the last time's back, and for good in a window a script opened.</summary>
    private bool _remembers;

    /// <summary>The window's size, which the window keeps up to date and opens at.</summary>
    public LastWindow Window { get; set; } = new();

    /// <summary>This tab as it stands. Its criteria are null while they are the starting ones.</summary>
    private LastDoses LastUsed
    {
        get
        {
            var criteria = Criteria.Select(c => c.ToSpec()).ToArray();
            return new()
            {
                ReferenceFolder = Last.Unless(ReferenceFolder, ""), EvaluatedFolder = Last.Unless(EvaluatedFolder, ""),
                ReferenceAlias = Last.Unless(ReferenceAlias, "Reference"), EvaluatedAlias = Last.Unless(EvaluatedAlias, "Evaluated"),
                ReferenceAlgorithm = Last.Unless(ReferenceAlgorithm, ""), EvaluatedAlgorithm = Last.Unless(EvaluatedAlgorithm, ""),
                Match = Last.Unless(MatchStrategy, DoseMatchStrategy.PlanLabelAndBeamName), GlobalReferenceDose = Last.Unless(Maximum, MaximumKind.CaxMax),
                Criteria = criteria.SequenceEqual(DtaSpec.Defaults) ? null : criteria.Select(LastCriterion.Of).ToArray(),
                ExportPlots = Last.Unless(ExportPlots, DSC.Plots.PlotSelection.All),
            };
        }
        set
        {
            ReferenceFolder = value.ReferenceFolder ?? "";
            EvaluatedFolder = value.EvaluatedFolder ?? "";
            ReferenceAlias = value.ReferenceAlias ?? "Reference";
            EvaluatedAlias = value.EvaluatedAlias ?? "Evaluated";
            ReferenceAlgorithm = value.ReferenceAlgorithm ?? "";
            EvaluatedAlgorithm = value.EvaluatedAlgorithm ?? "";
            MatchStrategy = value.Match is { } m && MatchModes.Window.Any(w => w.Strategy == m) ? m : DoseMatchStrategy.PlanLabelAndBeamName;
            Maximum = value.GlobalReferenceDose ?? MaximumKind.CaxMax;
            ExportPlots = value.ExportPlots ?? DSC.Plots.PlotSelection.All;
            Criteria.Clear();
            foreach (var spec in value.Criteria?.Select(c => c.ToSpec()) ?? DtaSpec.Defaults) Criteria.Add(new CriterionViewModel(spec));
        }
    }

    /// <summary>Puts the last time's folders, criteria, filters and window size back.</summary>
    private void Restore()
    {
        _remembers = true;
        if (_saved is not { StartWhereLeftOff: true } last) return;
        // This tab first: its reference folder is offered to Doses vs scans, whose own then stands.
        if (last.LastDosesVsDoses is { } doses) { LastUsed = doses; if (SettingsLight.State != LightState.Problem) Status = LeftOff; }
        if (last.LastDosesVsScans is { } scans) { Scans.LastUsed = scans; Scans.Status = LeftOff; }
        if (last.LastScansVsScans is { } sets) { ScanSets.LastUsed = sets; ScanSets.Status = LeftOff; }
        if (last.LastWindow is { } window) Window = window;
        Folders.Kept = last.LastFolders;
    }

    internal const string LeftOff = "The folders, criteria and filters are as you left them.";

    /// <summary>Keeps the tabs and the window as they stand for the next start: as a run begins, and as the window closes.</summary>
    public void Remember()
    {
        if (_remembers && StartWhereLeftOff && !MachineSettings.SameAs(_saved)) SaveSettings();
    }

    private void LoadSettings(MachineSettings s)
    {
        _loadingSettings = true;
        try
        {
            Engine = s.Engine;
            Threads = ChoiceFor(s.Threads);
            UseThreads();
            PairsAtOnce = s.PairsAtOnce ?? 0;
            PartialTargetReads = s.PartialTargetReads;
            Readers = s.Readers;
            PairsHeld = s.PairsHeld;
            _device = s.Device;
            AlgorithmNames = s.AlgorithmTokens ?? DSC.Library.Matching.AlgorithmTokens.Default.ToString();
            MachineNames = s.MachineNames ?? "";
            EnergyNames = s.EnergyNames ?? "";
            Theme = s.Theme;
            CompactView = s.CompactView;
            ScansLayout = s.ScansLayout;
            GpuFloat = s.GpuFloat;
            ResultsColumnOrder = s.ResultsColumnOrder;
            ResultsHiddenColumns = s.ResultsHiddenColumns;
            ScanPairsColumnOrder = s.ScanPairsColumnOrder;
            ScanPairsHiddenColumns = s.ScanPairsHiddenColumns;
            ScanSetPairsColumnOrder = s.ScanSetPairsColumnOrder;
            ScanSetPairsHiddenColumns = s.ScanSetPairsHiddenColumns;
            BeamMatch = (BeamMatchSettings.Parse(s.BeamMatch) ?? BeamMatchSettings.Default).Format();
            var chosen = s.MetricChoice();
            foreach (var item in ProfileMetricItems) item.IsChecked = chosen.Shown.Contains(item.Metric);
            IecBanding = chosen.Banding;
            MetricsAboutSessionCentre = chosen.AboutSessionCentre;
            MetricsDetector = s.MetricsDetector;
            ProfileLegend = s.ProfileLegend;
            DepthOffsetChamberPhotonMm = s.DepthOffsetChamberPhotonMm;
            DepthOffsetChamberElectronMm = s.DepthOffsetChamberElectronMm;
            DepthOffsetDiodePhotonMm = s.DepthOffsetDiodePhotonMm;
            DepthOffsetDiodeElectronMm = s.DepthOffsetDiodeElectronMm;
            DSC.Shared.Graphs.ScanRows.Offsets = DepthOffsets;
            StartWhereLeftOff = s.StartWhereLeftOff;
        }
        finally { _loadingSettings = false; }
        ApplyMetrics();
    }

    /// <summary>
    /// Every setting on the Settings tab back to its default, and saved (crcrewso, 2026-11-30); and, since a new start no longer
    /// does it, each tab's names, criteria and filters. The folders stay.
    /// </summary>
    [RelayCommand]
    private void ResetSettings()
    {
        LoadSettings(MachineSettings.Defaults);
        LastUsed = new() { ReferenceFolder = ReferenceFolder, EvaluatedFolder = EvaluatedFolder };
        Scans.LastUsed = new() { DosesFolder = Scans.DosesFolder, ScansFolder = Scans.ScansFolder };
        ScanSets.LastUsed = new() { ReferenceFolder = ScanSets.FolderA, EvaluatedFolder = ScanSets.FolderB };
        _saved = null;   // everything is written, not only what changed
        if (SaveSettings()) Status = "Settings reset to the defaults.";
    }

    private bool SaveSettings()
    {
        if (_loadingSettings || SettingsPath is null) return true;
        var now = MachineSettings;
        try { now.Save(SettingsPath, _saved); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Status = $"Settings not saved: {ex.Message}";
            LogFile.Failed("Saving the settings", ex, SettingsPath);
            SettingsLight = FileLight.Settings(SettingsPath, LightState.Problem, "not saved") with { Hover = $"{SettingsPath}: {ex.Message}" };
            return false;
        }
        _saved = now;
        SettingsLight = FileLight.Settings(SettingsPath, LightState.Loaded, $"saved {DateTime.Now:HH:mm}");
        return true;
    }

    partial void OnEngineChanged(ComparerKind value)
    {
        OnPropertyChanged(nameof(SelectedEngine));
        OnPropertyChanged(nameof(EngineDescription));
        SaveSettings();
    }
    partial void OnAlgorithmNamesChanged(string value) => SaveSettings();
    partial void OnMachineNamesChanged(string value) => SaveSettings();
    partial void OnEnergyNamesChanged(string value) => SaveSettings();
    partial void OnThreadsChanged(ThreadChoice value)
    {
        UseThreads();
        SaveSettings();
    }
    /// <summary>Every loop in every tab, the viewer and the exports takes the choice from here (FX66).</summary>
    private void UseThreads() => CpuTopology.ChosenThreads = Threads.Recommended ? null : Threads.Count;
    partial void OnPairsAtOnceChanged(int value) => SaveSettings();
    partial void OnBeamMatchChanged(string value) => SaveSettings();
    partial void OnPartialTargetReadsChanged(bool value) => SaveSettings();
    partial void OnReadersChanged(int value) => SaveSettings();
    partial void OnPairsHeldChanged(int value) => SaveSettings();
    partial void OnThemeChanged(AppTheme value) => SaveSettings();
    partial void OnCompactViewChanged(bool value) => SaveSettings();
    partial void OnScansLayoutChanged(ScansLayout value) => SaveSettings();
    partial void OnResultsColumnOrderChanged(string[]? value) => SaveSettings();
    partial void OnResultsHiddenColumnsChanged(string[]? value) => SaveSettings();
    partial void OnScanPairsColumnOrderChanged(string[]? value) => SaveSettings();
    partial void OnScanPairsHiddenColumnsChanged(string[]? value) => SaveSettings();
    partial void OnScanSetPairsColumnOrderChanged(string[]? value) => SaveSettings();
    partial void OnScanSetPairsHiddenColumnsChanged(string[]? value) => SaveSettings();
    partial void OnGpuFloatChanged(bool value) => SaveSettings();
    partial void OnIecBandingChanged(DSC.Library.Profiles.IecBanding value)
    {
        OnPropertyChanged(nameof(IecHalfField));
        MetricsChanged();
    }

    private void MetricsChanged()
    {
        if (_loadingSettings) return;
        ApplyMetrics();
        SaveSettings();
    }

    // ---- Comparison settings that can change results, unlike the machine settings. ----

    /// <summary>
    /// Float on the GPU engines, a user's choice (crcrewso, 2026-11-15): some GPUs run double far slower, for example
    /// NVIDIA GeForce RTX 20 and 30 series. Float may differ from the reference on a few points in millions.
    /// </summary>
    [ObservableProperty] private bool _gpuFloat;

    public ComparerSettings ComparerSettings => RunSettings.ComparerOrDefault;
    public RunSettings RunSettings => MachineSettings.ToRun(Maximum, GpuFloat ? GpuPrecision.Float : GpuPrecision.Double);
    [ObservableProperty] private string _status = "Choose two folders of RT Dose and RT Plan files.";
    [ObservableProperty] private string _log = "";
    [ObservableProperty, NotifyCanExecuteChangedFor(nameof(RunCommand), nameof(MatchCommand), nameof(CancelCommand), nameof(ExportCommand), nameof(ClearCommand))]
    private bool _isRunning;
    [ObservableProperty, NotifyCanExecuteChangedFor(nameof(ExportCommand))]
    private ComparisonSession? _session;

    /// <summary>The last run's aliases, for its rows in the viewer while the run still goes on; the boxes may have changed since.</summary>
    private (string Reference, string Evaluated) _sides = ("Reference", "Evaluated");
    [ObservableProperty, NotifyCanExecuteChangedFor(nameof(MoveCriterionUpCommand), nameof(MoveCriterionDownCommand))]
    private CriterionViewModel? _selectedCriterion;

    public ObservableCollection<CriterionViewModel> Criteria { get; } = new();
    public ObservableCollection<ResultRow> Rows { get; } = new();

    /// <summary>The Results table shows only rows a header check flagged; a window applies it as a filter.</summary>
    [ObservableProperty] private bool _onlyFlagged;

    // The Results filters (crcrewso, 2026-12-03): plan and criterion lists, what to show, and words to find. A window
    // filters its table with Keeps, and refreshes it on ResultsFilterChanged.
    public CheckList PlanFilter { get; } = new("plans");
    public CheckList CriterionFilter { get; } = new("criteria");
    public IReadOnlyList<string> ResultShows => DoseRows.Shows;
    [ObservableProperty] private string _resultShow = DoseRows.AllRows;
    [ObservableProperty] private string _resultFind = "";
    /// <summary>"12 of 78 rows listed", as every table says it (UX15 C12).</summary>
    [ObservableProperty] private string _resultsListed = "";
    /// <summary>The colours of the listed rows' flags, and how many rows have each.</summary>
    [ObservableProperty] private IReadOnlyList<RowFlagCount> _resultsFlagKey = Array.Empty<RowFlagCount>();
    public event EventHandler? ResultsFilterChanged;
    private IReadOnlyList<string> _findWords = Array.Empty<string>();

    public bool Keeps(ResultRow row) =>
        DoseRows.Keeps(row, PlanFilter.Checked, CriterionFilter.Checked, ResultShow, _findWords, OnlyFlagged);

    partial void OnOnlyFlaggedChanged(bool value) => RefilterResults();
    partial void OnResultShowChanged(string value) => RefilterResults();
    partial void OnResultFindChanged(string value)
    {
        _findWords = DSC.Shared.Graphs.ScanRows.Words(value);
        RefilterResults();
    }

    private void RefilterResults()
    {
        int shown = Rows.Count(Keeps);
        ResultsListed = Rows.Count == 0 ? "" : HelpText.Listed(shown, Rows.Count, "row");
        ResultsFlagKey = RowFlag.Key(Rows.Where(Keeps).Select(r => r.Flags));
        ResultsFilterChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>The plan and criterion lists from the rows shown, keeping ticks; after a run ends or stops.</summary>
    private void FillResultFilters()
    {
        PlanFilter.SetChoices(DoseRows.Plans(Rows));
        CriterionFilter.SetChoices(DoseRows.Criteria(Rows));
        RefilterResults();
    }
    public ObservableCollection<string> Unmatched { get; } = new();

    /// <summary>
    /// Also list target doses with no source; off by default, so the list is the source doses missing a target
    /// (crcrewso, 2026-12-02). <see cref="UnmatchedNote"/> says how many are left out.
    /// </summary>
    [ObservableProperty] private bool _showUnmatchedEvaluated;
    [ObservableProperty] private string _unmatchedNote = "";
    private DSC.Library.Matching.DoseMatchResult? _lastMatch;

    partial void OnShowUnmatchedEvaluatedChanged(bool value) => FillUnmatched(_lastMatch);

    private void FillUnmatched(DSC.Library.Matching.DoseMatchResult? match)
    {
        _lastMatch = match;
        Unmatched.Clear();
        foreach (var line in UnmatchedList.Lines(match, ShowUnmatchedEvaluated, ReferenceAlias, EvaluatedAlias)) Unmatched.Add(line);
        UnmatchedNote = UnmatchedList.HiddenNote(match, ShowUnmatchedEvaluated, EvaluatedAlias) ?? "";
    }

    /// <summary>One line per plan pair with plan-level differences (grid, heterogeneity correction), from the last run (D46).</summary>
    public ObservableCollection<PlanFindingLine> PlanFindings { get; } = new();

    public DoseMatchStrategy Strategy => MatchStrategy;

    /// <summary>
    /// Pre-fills the window from the command line, or with none, from the last time. Nothing runs here. A window opened with
    /// options starts from the defaults and leaves what is remembered alone, so a script gives the same rows for everyone.
    /// </summary>
    public void Apply(LaunchOptions options)
    {
        if (options == LaunchOptions.None) { Restore(); return; }
        if (options.ReferenceFolder is not null) ReferenceFolder = options.ReferenceFolder;
        if (options.EvaluatedFolder is not null) EvaluatedFolder = options.EvaluatedFolder;
        if (options.ReferenceAlias is not null) ReferenceAlias = options.ReferenceAlias;
        if (options.EvaluatedAlias is not null) EvaluatedAlias = options.EvaluatedAlias;
        if (options.AddGamma) Criteria.Add(new CriterionViewModel(DtaSpec.DefaultGamma));
        if (options.Match is { } match) MatchStrategy = match;
        // For this run only: a script's options don't become the user's saved settings, now or with the next change saved.
        _loadingSettings = true;
        try
        {
            if (options.GpuFloat) GpuFloat = true;
            if (options.BeamMatch is { } beamMatch && BeamMatchSettings.Parse(beamMatch) is { } parsed) BeamMatch = parsed.Format();
        }
        finally { _loadingSettings = false; }
        if (_saved is not null) _saved = _saved with { GpuFloat = GpuFloat, BeamMatch = MachineSettings.BeamMatch };
    }

    /// <summary>
    /// If the command line asked for it, runs the comparison and, when an export folder was given,
    /// writes the spreadsheet there without a picker. Called by the view once its window is open, so
    /// a scripted run exercises the same path a click does.
    /// </summary>
    public async Task AutoRunIfRequestedAsync(LaunchOptions options)
    {
        if (!options.CanAutoRun) return;
        await RunCommand.ExecuteAsync(null);
        if (options.ExportFolder is not null && Session is not null)
        {
            ExportPlots = options.ExportPlots ?? ExportPlots;
            string summary = Session.Summary;
            await ExportToAsync(options.ExportFolder);
            Status = summary + " - " + Status;
        }
    }

    [RelayCommand]
    private async Task BrowseSourceAsync()
    {
        var picked = await Folders.PickAsync(_pickFolder, "Reference folder", "DosesVsDoses.Reference", ReferenceFolder, EvaluatedFolder);
        if (picked is not null) ReferenceFolder = picked;
    }

    [RelayCommand]
    private async Task BrowseTargetAsync()
    {
        var picked = await Folders.PickAsync(_pickFolder, "Evaluated folder", "DosesVsDoses.Evaluated", EvaluatedFolder, ReferenceFolder);
        if (picked is not null) EvaluatedFolder = picked;
    }

    [RelayCommand]
    private void AddCriterion()
    {
        var added = new CriterionViewModel();
        Criteria.Add(added);
        SelectedCriterion = added;   // so its settings open below the list
    }

    [RelayCommand]
    private void RemoveCriterion()
    {
        if (SelectedCriterion is { } c) Criteria.Remove(c);
    }

    // The order of the list is the order of the next run's criteria (crcrewso, 2026-12-09: "criteria reordering").
    [RelayCommand(CanExecute = nameof(CanMoveCriterionUp))]
    private void MoveCriterionUp() => MoveCriterion(-1);

    [RelayCommand(CanExecute = nameof(CanMoveCriterionDown))]
    private void MoveCriterionDown() => MoveCriterion(+1);

    private bool CanMoveCriterionUp() => SelectedCriterion is { } c && Criteria.IndexOf(c) > 0;
    private bool CanMoveCriterionDown() =>
        SelectedCriterion is { } c && Criteria.IndexOf(c) is var i && i >= 0 && i < Criteria.Count - 1;

    private void MoveCriterion(int step)
    {
        if (SelectedCriterion is not { } c) return;
        int from = Criteria.IndexOf(c), to = from + step;
        if (from < 0 || to < 0 || to >= Criteria.Count) return;
        Criteria.Move(from, to);
        SelectedCriterion = c;   // a ListBox can drop the selection on a move
    }

    private bool CanRun() => !IsRunning;

    /// <summary>The folders are looked for as part of the run: busy, and Cancel stops the wait.</summary>
    private void Looking(CancellationTokenSource? cancel)
    {
        _cancel = cancel;
        IsRunning = cancel is not null;
        if (cancel is not null) Status = FolderLook.Said;
    }

    /// <summary>False, with the reason in <see cref="Status"/>, when a folder isn't there or the look was cancelled.</summary>
    private async Task<bool> FoldersFoundAsync(string reference, string evaluated)
    {
        var (done, found) = await FolderLook.Async(() => Directory.Exists(reference) && Directory.Exists(evaluated), Looking);
        if (!done) Status = "Cancelled.";
        else if (!found) Status = "Both folders must exist.";
        return done && found;
    }

    /// <summary>The run as the controls describe it, for a run or a preview.</summary>
    private ComparisonRequest BuildRequest() => new(
        ReferenceFolder, EvaluatedFolder, ReferenceAlias, EvaluatedAlias,
        Criteria.Select(c => c.ToSpec()).ToList(), Strategy,
        DegreeOfParallelism: PairsAtOnce > 0 ? PairsAtOnce : null, Maximum: Maximum, Comparer: ComparerSettings,
        PartialTargetReads: PartialTargetReads, Queue: RunSettings.Queue,
        ReferenceAlgorithm: string.IsNullOrWhiteSpace(ReferenceAlgorithm) ? null : ReferenceAlgorithm,
        EvaluatedAlgorithm: string.IsNullOrWhiteSpace(EvaluatedAlgorithm) ? null : EvaluatedAlgorithm,
        Algorithms: ParsedAlgorithmTokens, BeamMatch: BeamMatchSettings, MachineNames: ParsedMachineNames, EnergyNames: ParsedEnergyNames);

    /// <summary>A run's settings, for the log. The names typed for machines, energies and algorithms can be a site's own, so it says only that there are some.</summary>
    private IEnumerable<string> RunSettingsSaid(ComparisonRequest r)
    {
        static string Own(string typed) => string.IsNullOrWhiteSpace(typed) ? "none" : "the user's own";
        yield return $"Criteria: {string.Join("; ", r.Dtas.Select(d => d.Label))}";
        yield return $"Global reference dose: {DisplayNames.Of(r.Maximum)}; doses matched by {MatchModes.Label(r.Strategy)}; machine names: {Own(MachineNames)}; energy names: {Own(EnergyNames)}";
        yield return $"Engine: {EngineChoice.For(Engine).Label}; threads {Threads}; pairs at once {PairsAtOnce}; readers {Readers}, held {PairsHeld}; "
            + $"evaluated box only: {(PartialTargetReads ? "yes" : "no")}; float on the graphics card: {(GpuFloat ? "yes" : "no")}";
    }

    /// <summary>
    /// Match without comparing (crcrewso, 2026-11-30): the pairs and the rows a run would give, and what doesn't pair,
    /// in the Unmatched tab. The last run's rows are left as they were.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanRun))]
    private async Task MatchAsync()
    {
        var request = BuildRequest();
        if (!await FoldersFoundAsync(request.ReferenceFolder, request.EvaluatedFolder)) return;
        if (request.Dtas.Count == 0) { Status = "Add at least one criterion."; return; }
        IsRunning = true;
        _cancel = new CancellationTokenSource();
        var log = LogFile.Start("Doses vs doses, match only", RunSettingsSaid(request), request.ReferenceFolder, request.EvaluatedFolder);
        try
        {
            var progress = new Progress<string>(line => { Status = line; log.Progress(line); });
            var preview = await Task.Run(() => ComparisonRunner.Preview(request, progress, _cancel.Token), _cancel.Token);
            FillUnmatched(preview.Match);
            Status = preview.Summary;
            log.Say(Status);
        }
        catch (OperationCanceledException) { Status = "Cancelled."; log.Say(Status); }
        catch (Exception ex) { Status = $"Failed: {ex.GetType().Name}: {ex.Message}"; log.Failed("The match", ex); }
        finally
        {
            IsRunning = false;
            _cancel.Dispose();
            _cancel = null;
        }
    }

    [RelayCommand(CanExecute = nameof(CanRun))]
    private async Task RunAsync()
    {
        var request = BuildRequest();
        if (!await FoldersFoundAsync(request.ReferenceFolder, request.EvaluatedFolder)) return;
        if (request.Dtas.Count == 0)
        {
            Status = "Add at least one criterion.";
            return;
        }

        IsRunning = true;
        Rows.Clear();
        FillUnmatched(null);
        PlanFindings.Clear();
        Log = "";
        Session = null;
        Graph.SetSession(null);
        _cancel = new CancellationTokenSource();
        _sides = (request.ReferenceAlias, request.EvaluatedAlias);

        // IProgress<T> marshals back to the thread that created it, so the runner can report from its worker.
        var log = _runLog = LogFile.Start("Doses vs doses", RunSettingsSaid(request), request.ReferenceFolder, request.EvaluatedFolder);
        var progress = new Progress<string>(line => { Log += line + Environment.NewLine; Status = line; log.Progress(line); });
        // Rows as pairs finish (D30), replaced by the final ordered set when the run ends.
        var live = new RowBatcher<ResultRow>(Rows) { Flushed = n => Status = $"Comparing: {n} result row(s) so far" };

        try
        {
            var session = await ComparisonRunner.RunAsync(request, progress, _cancel.Token, live.Progress);
            live.Stop();
            Rows.Clear();
            foreach (var row in session.Rows) Rows.Add(row);
            FillUnmatched(session.Match);
            foreach (var line in session.PlanFindings) PlanFindings.Add(line);
            Session = session;
            Graph.SetSession(session);
            Status = session.Summary;
            log.Errors("row(s) not compared", session.Rows.Select(r => (r.Failure, r.SourcePath, r.TargetPath)));
            log.Say(Status);
        }
        catch (OperationCanceledException)
        {
            live.Stop();
            Status = $"Cancelled. The {Rows.Count} row(s) shown are the pairs finished before it stopped; nothing was exported.";
            Log += Status + Environment.NewLine;
            log.Say(Status);
        }
        catch (Exception ex)
        {
            live.Stop();
            Status = $"Failed: {ex.GetType().Name}: {ex.Message}";
            Log += Status + Environment.NewLine;
            log.Failed("The run", ex);
        }
        finally
        {
            IsRunning = false;
            FillResultFilters();
            _cancel.Dispose();
            _cancel = null;
        }
    }

    private bool CanCancel() => IsRunning;

    [RelayCommand(CanExecute = nameof(CanCancel))]
    private void Cancel() => _cancel?.Cancel();

    /// <summary>The last run's results gone, as the scans tabs' Clear (UX15 C6); the folders and criteria stay.</summary>
    [RelayCommand(CanExecute = nameof(CanRun))]
    private void Clear()
    {
        Rows.Clear();
        FillUnmatched(null);
        PlanFindings.Clear();
        Log = "";
        Session = null;
        Graph.SetSession(null);
        FillResultFilters();
        Status = "Cleared. The folders and criteria stay, ready to run again.";
    }

    private bool CanExport() => Session is not null && !IsRunning;

    [RelayCommand(CanExecute = nameof(CanExport))]
    private async Task ExportAsync()
    {
        if (Session is null) return;
        DosePlots? curves = null;
        if (ExportPlots != DSC.Plots.PlotSelection.None && AskPlots is { } ask)
        {
            _plotChoice.Open(ExportPlots, Graph.Depths);
            curves = await ask(_plotChoice);
            if (curves is null) return;
        }
        var folder = await Folders.PickToSaveAsync(_pickFolder, "Folder for the export's own folder", "DosesVsDoses.Export", ReferenceFolder);
        if (folder is null) return;
        await ExportToAsync(folder, curves);
    }

    /// <summary>Shows the window that asks which plots to draw, and gives the choice, or null when cancelled. Set by the window; without it only depth doses are drawn.</summary>
    public Func<ExportPlotsViewModel, Task<DosePlots?>>? AskPlots { get; set; }
    private readonly ExportPlotsViewModel _plotChoice = new();

    public IReadOnlyList<DSC.Plots.PlotSelection> PlotSelections { get; } = new[] { DSC.Plots.PlotSelection.All, DSC.Plots.PlotSelection.Failing, DSC.Plots.PlotSelection.None };

    /// <summary>Which pairs the export draws plots for (UX34); every one's unless chosen, as 0.x did.</summary>
    [ObservableProperty] private DSC.Plots.PlotSelection _exportPlots = DSC.Plots.PlotSelection.All;

    private async Task ExportToAsync(string folder, DosePlots? curves = null)
    {
        if (Session is not { } session) return;
        var (plots, progress) = (ExportPlots, new Progress<string>(line => { if (IsRunning) Status = line; }));
        IsRunning = true;
        var cancel = _cancel = new CancellationTokenSource();
        string done;
        try
        {
            var result = await Task.Run(() => DoseExport.Write(session, folder, plots, ((IProgress<string>)progress).Report, cancel.Token, curves, _runLog?.Text));
            done = result.ToString();
            _runLog?.Say($"Exported, with {result.Plots} plot(s)");
            foreach (var (reason, count) in result.NotDrawn) _runLog?.Say($"No plot for {count} pair(s): {reason}");
        }
        catch (OperationCanceledException)
        {
            done = ExportFolder.Cancelled;
            _runLog?.Say(done);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            done = $"The results couldn't be written: {ex.Message}";
            _runLog?.Failed("The export", ex);
        }
        finally
        {
            IsRunning = false;
            _cancel = null;
            cancel.Dispose();
        }
        Status = done;
    }
}

/// <summary>One entry of the Threads list: a count, and whether it is the recommended one.</summary>
public sealed record ThreadChoice(int Count, bool Recommended)
{
    public override string ToString() => Recommended ? $"{Count} (recommended)" : Count.ToString(System.Globalization.CultureInfo.InvariantCulture);
}
