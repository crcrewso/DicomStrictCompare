using DSC.Library.Matching;

namespace DSC.Shared;

/// <summary>
/// What a window can be told on its command line, so a run is repeatable from a script and
/// can be checked by its exported CSV rather than by watching the window:
/// <code>--reference DIR --evaluated DIR [--reference-alias A] [--evaluated-alias B] [--export DIR] [--export-plots all|failing|none] [--run] [--show-graphs]
/// [--scans DIR] [--doses DIR] [--scans-alias A] [--doses-alias B] [--exclude REGEX] [--curve DepthDose|Crossplane|Inplane|Cylinder|Planes] [--depth "dmax"|"50 mm"|"100 mm"|"200 mm"|"All depths"]</code>
/// Unknown arguments are ignored rather than fatal; a GUI should still open. <c>--show-graphs</c>
/// switches to the Graphs tab once a scripted run has finished, so a capture shows a curve;
/// <c>--scans</c> opens the Doses vs scans tab with that scans folder, and runs it when there is a doses folder too
/// (<c>--doses</c>, else <c>--reference</c>, which that tab offers as its doses folder), leaving out the scan folders that
/// <c>--exclude</c> matches, as DSC.Profiles' <c>--exclude</c> does; <c>--curve</c> and
/// <c>--depth</c> pick the dose-versus-dose curve, so each of crcrewso's five plots can be captured;
/// <c>--gamma</c> adds a 3%/3 mm gamma criterion to the default three, so a scripted run exercises
/// the gamma path too.
/// <c>--viewer SOURCE TARGET</c> opens that pair in the difference viewer; <c>--gpu-float</c> ticks GPU float.
/// <c>--match uid|label|patient</c> picks how doses pair (plan UID, plan label, or patient and plan label, each with
/// the beam name); two systems give the same plans different UIDs, so their folders pair only by label.
/// </summary>
public sealed record LaunchOptions(
    string? ReferenceFolder,
    string? EvaluatedFolder,
    string? ReferenceAlias,
    string? EvaluatedAlias,
    string? ExportFolder,
    bool AutoRun,
    bool ShowGraphs = false,
    string? ScanFolder = null,
    string? Curve = null,
    string? Depth = null,
    bool AddGamma = false,
    string? DosesFolder = null,
    string? ExcludeFolders = null,
    string? ViewerReference = null,
    string? ViewerEvaluated = null,
    bool GpuFloat = false,
    DoseMatchStrategy? Match = null,
    string? BeamMatch = null,
    DSC.Plots.PlotSelection? ExportPlots = null,
    string? DosesAlias = null,
    string? ScansAlias = null)
{
    public static LaunchOptions None { get; } = new(null, null, null, null, null, false);

    /// <summary>Both folders given and --run present: the window runs on open, then exports if asked.</summary>
    public bool CanAutoRun => AutoRun && ReferenceFolder is not null && EvaluatedFolder is not null;

    public static LaunchOptions FromCommandLine() => Parse(Environment.GetCommandLineArgs().Skip(1));

    public static LaunchOptions Parse(IEnumerable<string> args)
    {
        string? source = null, target = null, referenceAlias = null, evaluatedAlias = null, export = null, scans = null, curve = null, depth = null, doses = null, exclude = null, viewerSource = null, viewerTarget = null;
        bool run = false, showGraphs = false, gamma = false, gpuFloat = false;
        DoseMatchStrategy? match = null;
        string? beamMatch = null;
        DSC.Plots.PlotSelection? exportPlots = null;
        string? dosesAlias = null, scansAlias = null;
        var list = args.ToList();
        for (int i = 0; i < list.Count; i++)
        {
            string a = list[i];
            string? Next() => i + 1 < list.Count ? list[++i] : null;
            switch (a.ToLowerInvariant())
            {
                case "--reference": source = Next(); break;
                case "--evaluated": target = Next(); break;
                case "--reference-alias": referenceAlias = Next(); break;
                case "--evaluated-alias": evaluatedAlias = Next(); break;
                case "--export": export = Next(); break;
                case "--export-plots": exportPlots = Enum.TryParse<DSC.Plots.PlotSelection>(Next(), ignoreCase: true, out var chosen) ? chosen : null; break;
                case "--run": run = true; break;
                case "--show-graphs": showGraphs = true; break;
                case "--scans": scans = Next(); break;
                case "--doses": doses = Next(); break;
                case "--doses-alias": dosesAlias = Next(); break;
                case "--scans-alias": scansAlias = Next(); break;
                case "--exclude": exclude = Next(); break;
                case "--curve": curve = Next(); break;
                case "--depth": depth = Next(); break;
                case "--gamma": gamma = true; break;
                case "--viewer": viewerSource = Next(); viewerTarget = Next(); break;
                case "--gpu-float": gpuFloat = true; break;
                case "--beam-match": beamMatch = Next(); match ??= DoseMatchStrategy.BeamParameters; break;
                case "--match":
                    match = Next()?.ToLowerInvariant() switch
                    {
                        "uid" => DoseMatchStrategy.PlanUidAndBeamName,
                        "label" => DoseMatchStrategy.PlanLabelAndBeamName,
                        "patient" => DoseMatchStrategy.Identifier,
                        "params" => DoseMatchStrategy.BeamParameters,
                        _ => null,
                    };
                    break;
            }
        }
        return new LaunchOptions(source, target, referenceAlias, evaluatedAlias, export, run, showGraphs, scans, curve, depth, gamma, doses, exclude,
            viewerSource, viewerTarget, gpuFloat, match, beamMatch, exportPlots, dosesAlias, scansAlias);
    }
}
