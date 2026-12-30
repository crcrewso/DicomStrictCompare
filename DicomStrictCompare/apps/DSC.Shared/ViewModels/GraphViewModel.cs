using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using DSC.Library;
using DSC.Library.Profiles;
using DSC.Shared.Graphs;
using DSC.Shared.Logging;

namespace DSC.Shared.ViewModels;

/// <summary>One of the fixed depths a dose-to-dose profile is drawn at, or all of them on one plot.</summary>
public sealed record DepthChoice(string Label, double? Mm, bool All = false)
{
    public override string ToString() => Label;
}

/// <summary>
/// The Graphs tab's state for the Avalonia window: the matched pairs of the last run, drawn source over target
/// (depth dose, or a crossplane or inplane profile at dmax, 5, 10 or 20 cm - crcrewso, 2026-11-09). Grids load off the
/// UI thread when a beam is chosen and the last pair is kept. Knows nothing about the plotting control: the view watches
/// <see cref="Curve"/> and draws it. Water-tank scans have their own tab since 2026-11-17
/// (<see cref="ScanComparisonViewModel"/>).
/// </summary>
public sealed partial class GraphViewModel : ObservableObject
{
    private readonly Func<string, DoseMatrixOptimal> _loader;
    private IReadOnlyList<BeamDescriptor> _all = Array.Empty<BeamDescriptor>();
    private LoadedPair? _loaded;
    private BeamDescriptor? _loadedBeam;
    private int _loadSequence;

    public GraphViewModel(Func<string, DoseMatrixOptimal> loader)
    {
        _loader = loader;
        RebuildDepthChoices();
    }

    /// <summary>How the curves are read out of the grids (<see cref="BeamLines"/>), or the pictures.</summary>
    public string ConventionNote => IsPicture(Kind) ? SectionFigure.ConventionNote : BeamLines.ConventionNote;
    private static bool IsPicture(CurveKind kind) => kind is CurveKind.Cylinder or CurveKind.Planes;

    public IReadOnlyList<CurveKind> Kinds { get; } = new[] { CurveKind.DepthDose, CurveKind.Crossplane, CurveKind.Inplane, CurveKind.Cylinder, CurveKind.Planes };
    /// <summary>
    /// Dmax first when it is on, so it is the default (crcrewso, 2026-11-09), then each depth, then all of
    /// them on one plot. Built from <see cref="DepthsText"/>, because depths are a setting (F7, 2026-11-14).
    /// </summary>
    public ObservableCollection<DepthChoice> DepthChoices { get; } = new();

    /// <summary>The depths offered, as typed: "dmax, 50, 100, 200 mm" by default.</summary>
    [ObservableProperty] private string _depthsText = DepthSettings.Default.ToString();

    private IReadOnlyList<(string Label, double? Mm)> _depthList = BeamLines.FixedDepths;

    /// <summary>The depths in use: the last text that could be read.</summary>
    public DepthSettings Depths { get; private set; } = DepthSettings.Default;

    partial void OnDepthsTextChanged(string value) => RebuildDepthChoices();

    private void RebuildDepthChoices()
    {
        DepthSettings settings;
        try { settings = DepthSettings.Parse(DepthsText); }
        catch (FormatException ex) { Status = ex.Message; return; }

        var list = _depthList = BeamLines.DepthList(settings);
        Depths = settings;

        string? previous = Depth?.Label;
        DepthChoices.Clear();
        foreach (var d in list) DepthChoices.Add(new DepthChoice(d.Label, d.Mm));
        DepthChoices.Add(new DepthChoice("All depths", null, All: true));
        Depth = DepthChoices.FirstOrDefault(c => c.Label == previous) ?? DepthChoices[0];
        Redraw();
    }

    /// <summary>The curves to draw: one, or one per depth for "All depths". Null for nothing.</summary>
    [ObservableProperty] private IReadOnlyList<ProfileCurve>? _curves;

    /// <summary>The pictures to draw instead of curves, for <see cref="CurveKind.Cylinder"/> and <see cref="CurveKind.Planes"/>. Null for none.</summary>
    [ObservableProperty] private SectionFigure? _sections;
    private ComparisonSession? _session;
    private static bool HasDepth(CurveKind kind) => kind is CurveKind.Crossplane or CurveKind.Inplane;

    /// <summary>The first curve, for callers that want a single one.</summary>
    public ProfileCurve? Curve => Curves is { Count: > 0 } c ? c[0] : null;

    partial void OnCurvesChanged(IReadOnlyList<ProfileCurve>? value) => OnPropertyChanged(nameof(Curve));
    [ObservableProperty] private string _status = "Run a comparison, then choose a beam.";
    [ObservableProperty] private bool _isLoading;

    public ObservableCollection<string> Energies { get; } = new();
    public ObservableCollection<string> FieldSizes { get; } = new();
    public ObservableCollection<BeamDescriptor> Beams { get; } = new();
    [ObservableProperty] private string? _selectedEnergy;
    [ObservableProperty] private string? _selectedFieldSize;
    [ObservableProperty] private BeamDescriptor? _selectedBeam;
    [ObservableProperty] private CurveKind _kind = CurveKind.DepthDose;
    [ObservableProperty] private DepthChoice? _depth;
    [ObservableProperty] private string _depthText = "";
    [ObservableProperty] private bool _depthEnabled;
    [ObservableProperty] private bool _hasBeams;

    /// <summary>Applies the command line's graph choices, the curve and depth. Called by the view after any scripted run.</summary>
    public Task ApplyAsync(LaunchOptions options)
    {
        if (options.Curve is { } c && Enum.TryParse<CurveKind>(c, ignoreCase: true, out var kind)) Kind = kind;
        // "All depths" and "50 mm" contain a space, which a launcher may split; the first word is enough.
        if (options.Depth is { } d && DepthChoices.FirstOrDefault(x => x.Label.StartsWith(d.Trim(), StringComparison.OrdinalIgnoreCase)) is { } choice) Depth = choice;
        return Task.CompletedTask;
    }

    /// <summary>Rebuilds the filters from a finished run, or empties them for null.</summary>
    public void SetSession(ComparisonSession? session)
    {
        int hiddenElectrons = 0;
        (_all, hiddenElectrons) = session is null
            ? (Array.Empty<BeamDescriptor>(), 0)
            : PairCatalog.ForGraphs(session.Match.Pairs);
        _session = session;
        _loaded = null;
        Curves = null;
        Sections = null;

        Energies.Clear();
        FieldSizes.Clear();
        Energies.Add(PairCatalog.AnyEnergy);
        foreach (var e in PairCatalog.Energies(_all)) Energies.Add(e);
        FieldSizes.Add(PairCatalog.AnyFieldSize);
        foreach (var f in PairCatalog.FieldSizes(_all)) FieldSizes.Add(f);

        SelectedEnergy = Energies[0];
        SelectedFieldSize = FieldSizes[0];
        HasBeams = _all.Count > 0;
        string hidden = hiddenElectrons > 0 ? $" {hiddenElectrons} electron beam(s) not shown." : "";
        string kinds = hiddenElectrons > 0 ? "photon " : "";
        Status = _all.Count == 0
            ? (session is null ? "Run a comparison, then choose a beam." : $"No {kinds}beams among the matched pairs." + hidden)
            : $"{_all.Count} {kinds}pair(s); {Energies.Count - 1} energies, {FieldSizes.Count - 1} field sizes. Choose a beam.{hidden}";
        Refilter();
    }

    partial void OnSelectedEnergyChanged(string? value) => Refilter();
    partial void OnSelectedFieldSizeChanged(string? value) => Refilter();

    private void Refilter()
    {
        var keep = PairCatalog.Filter(_all, SelectedEnergy, SelectedFieldSize);
        var previous = SelectedBeam;
        Beams.Clear();
        foreach (var b in keep) Beams.Add(b);
        SelectedBeam = keep.FirstOrDefault(b => ReferenceEquals(b.Pair, previous?.Pair)) ?? keep.FirstOrDefault();
    }

    partial void OnSelectedBeamChanged(BeamDescriptor? value) => _ = LoadPairAsync(value);

    partial void OnKindChanged(CurveKind value)
    {
        DepthEnabled = HasDepth(value) && _loaded is not null;
        OnPropertyChanged(nameof(ConventionNote));
        Redraw();
    }

    partial void OnDepthChanged(DepthChoice? value) => Redraw();

    /// <summary>Where a pair that can't be loaded is logged.</summary>
    public AppLog LogFile { get; init; } = AppLog.None;

    private async Task LoadPairAsync(BeamDescriptor? beam)
    {
        int sequence = ++_loadSequence;
        if (beam is null)
        {
            _loaded = null;
            Curves = null;
            Sections = null;
            return;
        }

        IsLoading = true;
        Status = $"Loading {beam.Label}";
        try
        {
            var loaded = await Task.Run(() => BeamLines.Load(beam.Pair, _loader));
            if (sequence != _loadSequence) return;   // the user moved on while this pair was loading

            (_loaded, _loadedBeam) = (loaded, beam);
            DepthEnabled = HasDepth(Kind);
            Redraw();
        }
        catch (Exception ex)
        {
            if (sequence == _loadSequence)
            {
                _loaded = null;
                Curves = null;
                Sections = null;
                Status = $"Could not load the pair: {ex.GetType().Name}: {ex.Message}";
                LogFile.Failed("Graphs: loading a pair", ex, beam.Pair.Source.Dose.SourcePath, beam.Pair.Target.Dose.SourcePath);
            }
        }
        finally
        {
            if (sequence == _loadSequence) IsLoading = false;
        }
    }

    /// <summary>The pair drawn, for the line under the plot; where depth is from, only for a curve.</summary>
    private string LoadedStatus(LoadedPair loaded)
    {
        string status = $"{_loadedBeam?.Energy}, {_loadedBeam?.FieldSize}; {loaded.Source.DimensionX}x{loaded.Source.DimensionY}x{loaded.Source.DimensionZ} "
            + $"@ {loaded.Source.XRes:0.##} mm vs {loaded.Target.DimensionX}x{loaded.Target.DimensionY}x{loaded.Target.DimensionZ} @ {loaded.Target.XRes:0.##} mm";
        return IsPicture(Kind) ? status : $"{status}; {loaded.FrameNote}; dmax on the reference axis {BeamLines.DepthOfMaximum(loaded):0.#} mm";
    }

    private void Redraw()
    {
        if (_loaded is null) { (Curves, Sections) = (null, null); return; }
        Status = LoadedStatus(_loaded);
        if (IsPicture(Kind))
        {
            var pair = _loaded.Pair;
            var rows = _session?.Rows.Where(r => r.SourcePath == pair.Source.Dose.SourcePath && r.TargetPath == pair.Target.Dose.SourcePath).ToArray() ?? Array.Empty<ResultRow>();
            (var figure, string? refusal) = SectionFigure.For(pair, _loaded.Source, _loaded.Target, SectionScale.From(rows), Kind == CurveKind.Cylinder,
                $"{pair.Source.Plan?.RTPlanLabel ?? "no plan"} / {pair.Source.Beam?.BeamName}");
            DepthText = "";
            Curves = null;
            Sections = figure;
            if (refusal is not null) Status = $"No {DisplayNames.Of(Kind).ToLowerInvariant()}: {refusal}";
            return;
        }
        Sections = null;
        double depth = Depth?.Mm ?? BeamLines.DepthOfMaximum(_loaded);
        DepthText = Kind == CurveKind.DepthDose ? "" : Depth is { All: true } ? DepthsText : (Depth?.Mm is null ? $"dmax = {depth:0.#} mm" : $"{depth:0.#} mm");
        Curves = Depth is { All: true } && Kind != CurveKind.DepthDose ? BeamLines.ProfilesAtAllDepths(_loaded, Kind, _depthList) : new[] { BeamLines.ProfileAt(_loaded, Kind, depth) };
    }
}
