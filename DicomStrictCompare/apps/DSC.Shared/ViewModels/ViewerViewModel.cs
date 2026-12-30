using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DSC.Library.Comparing;
using DSC.Shared.Logging;
using DSC.Shared.Viewer;

namespace DSC.Shared.ViewModels;

/// <summary>
/// The difference viewer's state for a window that binds (Avalonia): two RT Dose files, a criterion as the comparison
/// takes it (tolerance, distance, threshold, gamma or the strict test, global or local, and the Max setting), and the
/// address of the page showing their maps (<see cref="DifferenceViewer"/>, <see cref="ViewerServer"/>).
/// </summary>
public sealed partial class ViewerViewModel : ObservableObject, IDisposable
{
    [ObservableProperty] private string _sourcePath = "";
    /// <summary>Why the window's browser isn't showing the maps, when it can't; kept apart from Status, which each pair
    /// rewrites (RL10: the summary hid the failure, release to-do FX7). Null when the browser works.</summary>
    [ObservableProperty] private string? _browserProblem;
    [ObservableProperty] private string _targetPath = "";
    [ObservableProperty] private string _doseText = "3";
    [ObservableProperty] private string _distanceText = "2";
    [ObservableProperty] private string _thresholdText = "10";
    [ObservableProperty] private bool _gamma = true;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(Scope))] private bool _global = true;
    public string Scope { get => DisplayNames.Scope(Global); set => Global = value != DisplayNames.Local; }
    public IReadOnlyList<string> ScopeChoices => DisplayNames.ScopeChoices;
    [ObservableProperty] private MaximumKind _maximum = MaximumKind.CaxMax;

    /// <summary>The choices for the Max box, as on the Doses vs doses tab.</summary>
    public IReadOnlyList<MaximumKind> MaximumChoices { get; } = Enum.GetValues<MaximumKind>();
    [ObservableProperty] private string _status = "Choose two doses of the same field.";
    [ObservableProperty] private Uri? _url;
    [ObservableProperty] [NotifyCanExecuteChangedFor(nameof(ComputeCommand))] private bool _isBusy;

    private ViewerServer? _server;
    private readonly ViewerMemory _memory = new();
    private CancellationTokenSource? _run;

    /// <summary>A row's DM3 MU scale for the evaluated dose; 1 once either dose is chosen by hand.</summary>
    private double _targetScale = 1;
    /// <summary>A row's two aliases, for the printed file's name; none once either dose is chosen by hand.</summary>
    private (string Reference, string Evaluated)? _sides;
    partial void OnSourcePathChanged(string value) => (_targetScale, _sides) = (1, null);
    partial void OnTargetPathChanged(string value) => (_targetScale, _sides) = (1, null);

    /// <summary>Fills in a pair and computes it with the current criterion: for a command line.</summary>
    public Task ShowAsync(string source, string target)
    {
        SourcePath = source;
        TargetPath = target;
        return ComputeAsync();
    }

    /// <summary>A result row's pair with every parameter the comparison used, so the maps count what the row counted.</summary>
    public Task ShowAsync(ResultRow row, string reference, string evaluated)
    {
        SourcePath = row.SourcePath ?? "";
        TargetPath = row.TargetPath ?? "";
        var c = row.Criterion;
        DoseText = Say(c.DoseDifferencePercent);
        DistanceText = Say(c.DistanceMm);
        ThresholdText = Say(c.ThresholdPercent);
        Gamma = c.Gamma;
        Global = c.Global;
        // The Max asked for: a CAX request that fell back to the volume maximum says so in its note, and falls back
        // the same way here, with the same reason.
        if (row.Maximum is { } m) Maximum = m.Note.StartsWith("CAX not used", StringComparison.Ordinal) ? MaximumKind.CaxMax : m.Used;
        _targetScale = row.DoseScale;
        _sides = (reference, evaluated);
        return ComputeAsync();
    }

    /// <summary>Where maps that can't be made are logged.</summary>
    public AppLog LogFile { get; init; } = AppLog.None;

    [RelayCommand(CanExecute = nameof(CanCompute))]
    private async Task ComputeAsync()
    {
        // The strict test takes a distance of 0: the dose difference alone (DtaSpec, Dta.UseMM).
        if (!TryNumber(DoseText, out double dose) || !TryNumber(DistanceText, out double distance, zeroAllowed: !Gamma)
            || !TryNumber(ThresholdText, out double cutoff, zeroAllowed: true))
        { ShowMessage(Status); return; }
        if (!File.Exists(SourcePath) || !File.Exists(TargetPath)) { Status = "Both doses must be existing files."; ShowMessage(Status); return; }
        _run?.Cancel();
        var run = _run = new CancellationTokenSource();
        var progress = new Progress<string>(line => Status = line);
        IsBusy = true;
        ShowMessage($"Computing {Path.GetFileName(SourcePath)} vs {Path.GetFileName(TargetPath)}…");
        try
        {
            string source = SourcePath, target = TargetPath;
            var spec = new DtaSpec(dose, distance, cutoff, Global, Gamma);
            var criterion = spec.ToCriterion();
            var (maximum, scale, sides) = (Maximum, _targetScale, _sides);
            var maps = await Task.Run(() => DifferenceViewer.Prepare(source, target, criterion, maximum, _memory.NewFolder(), progress, run.Token, scale, _memory));
            if (_server is null) _server = new ViewerServer(maps.Folder); else _server.Show(maps.Folder);
            // A new address each time, so the page reloads with the new maps.
            Url = new Uri(_server.Url + "?t=" + Ticks() + "&name="
                + Uri.EscapeDataString(ExportFolder.PrintName(maps.Title, sides?.Reference, sides?.Evaluated, spec)));
            double pass = maps.Evaluated > 0 ? 100.0 * (maps.Evaluated - maps.Failed) / maps.Evaluated : double.NaN;
            Status = string.Create(CultureInfo.InvariantCulture,
                $"{maps.Title}: {pass:0.0}% pass ({maps.Failed:N0} of {maps.Evaluated:N0} fail), {maps.Criterion}. Frame: {maps.FrameNote}.{(maps.GammaBy.Length > 0 ? $" Gamma by {maps.GammaBy}." : "")}");
        }
        catch (OperationCanceledException) { Status = "Cancelled."; ShowMessage(Status); }
        catch (Exception ex)
        {
            Status = "Couldn't compute the maps: " + ex.Message;
            ShowMessage(Status);
            LogFile.Failed("3D viewer: the maps", ex, SourcePath, TargetPath);
        }
        finally { IsBusy = false; }
    }

    /// <summary>The page with a line of text instead of maps, so a previous pair never stays on screen (crcrewso, 2026-11-30).</summary>
    private void ShowMessage(string text)
    {
        if (_server is not null) Url = new Uri(_server.Url + "?t=" + Ticks() + "&message=" + Uri.EscapeDataString(text));
    }

    private static string Ticks() => DateTime.UtcNow.Ticks.ToString(CultureInfo.InvariantCulture);

    private bool CanCompute() => !IsBusy;

    /// <summary>Invariant culture, and a bad entry is flagged rather than read as 0.</summary>
    private bool TryNumber(string text, out double value, bool zeroAllowed = false)
    {
        bool ok = double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value) && (value > 0 || zeroAllowed && value == 0);
        if (!ok) Status = $"\"{text}\" isn't a {(zeroAllowed ? "number of 0 or more" : "positive number")} (use a point for decimals).";
        return ok;
    }

    private static string Say(double v) => v.ToString("R", CultureInfo.InvariantCulture);

    /// <summary>When DSC closes: stops the page's server and deletes this session's maps.</summary>
    public void Dispose()
    {
        _run?.Cancel();
        _server?.Dispose();
        _memory.Dispose();
    }
}
