using DSC.Library.Comparing;
using DSC.Library.Matching;
using DSC.Library.Profiles;
using DSC.Plots;

namespace DSC.Shared;

// What the tabs and the window were left at, for the next start (crcrewso, 2026-12-29: "I'll try remember them for now and see
// what I think"). A null is the tab's own starting value, so a later default reaches users who never changed it.

/// <summary>One criterion of the Doses vs doses list.</summary>
public sealed record LastCriterion(double DosePercent = 2, double DistanceMm = 2, double ThresholdPercent = 10, bool Global = true,
    bool Gamma = false, BeamsCompared AppliesTo = BeamsCompared.Both)
{
    public static LastCriterion Of(DtaSpec s) => new(s.DoseDifferencePercent, s.DistanceMm, s.ThresholdPercent, s.Global, s.Gamma, s.AppliesTo);
    public DtaSpec ToSpec() => new(DosePercent, DistanceMm, ThresholdPercent, Global, Gamma, AppliesTo);
}

/// <summary>The Doses vs doses tab.</summary>
public sealed record LastDoses
{
    public string? ReferenceFolder { get; init; }
    public string? EvaluatedFolder { get; init; }
    public string? ReferenceAlias { get; init; }
    public string? EvaluatedAlias { get; init; }
    public string? ReferenceAlgorithm { get; init; }
    public string? EvaluatedAlgorithm { get; init; }
    public DoseMatchStrategy? Match { get; init; }
    public MaximumKind? GlobalReferenceDose { get; init; }
    public LastCriterion[]? Criteria { get; init; }
    public PlotSelection? ExportPlots { get; init; }
}

/// <summary>What the two scans tabs share.</summary>
public abstract record LastScansTab
{
    public string? ExcludeFolders { get; init; }
    public bool? NewestOnly { get; init; }
    public double? DosePercent { get; init; }
    public double? DistanceMm { get; init; }
    public ProfileTest? Test { get; init; }
    public bool? Local { get; init; }
    public double? ThresholdPercent { get; init; }
    public bool? DepthShift { get; init; }
    public double? PassRatePercent { get; init; }
    public string? PlotFormat { get; init; }
    public PlotSelection? ExportPlots { get; init; }
}

/// <summary>The Doses vs scans tab.</summary>
public sealed record LastDosesVsScans : LastScansTab
{
    public string? DosesFolder { get; init; }
    public string? ScansFolder { get; init; }
    public string? DosesAlias { get; init; }
    public string? ScansAlias { get; init; }
    public string? PlanFilter { get; init; }
    public ProfileReference? Reference { get; init; }
    public bool? ScaleBySession { get; init; }
}

/// <summary>The Scans vs scans tab.</summary>
public sealed record LastScansVsScans : LastScansTab
{
    public string? ReferenceFolder { get; init; }
    public string? EvaluatedFolder { get; init; }
    public string? ReferenceAlias { get; init; }
    public string? EvaluatedAlias { get; init; }
}

/// <summary>The window's size when it isn't maximized, and whether it was.</summary>
public sealed record LastWindow(double Width = LastWindow.StartWidth, double Height = LastWindow.StartHeight, bool Maximized = false)
{
    public const double StartWidth = 1280, StartHeight = 820;

    /// <summary>The size to open at on a screen with this much room, which may be another one than last time.</summary>
    public (double Width, double Height) Within(double roomWidth, double roomHeight) => (Math.Min(Width, roomWidth), Math.Min(Height, roomHeight));

    /// <summary>
    /// Along one direction, where a window goes so all of it, its frame and title bar too, is on the screen (FX46). One
    /// that is too long is cut to fit, and one that can't be cut that far keeps its top left corner in sight.
    /// </summary>
    public static (int At, int Length) Inside(int at, int length, int screenAt, int screenLength)
    {
        length = Math.Min(length, screenLength);
        return (Math.Clamp(at, screenAt, screenAt + screenLength - length), length);
    }
}

internal static class Last
{
    /// <summary>A value to keep: null while it is still the starting one.</summary>
    public static T? Unless<T>(T now, T start) where T : struct => EqualityComparer<T>.Default.Equals(now, start) ? null : now;
    public static string? Unless(string now, string start) => now == start ? null : now;
    /// <summary>A section to keep: null when nothing in it differs from the start.</summary>
    public static T? Unless<T>(T now) where T : class, new() => EqualityComparer<T>.Default.Equals(now, new T()) ? null : now;
}
