using DSC.Library.Comparing;
using DSC.Shared.Graphs;

namespace DSC.Shared;

/// <summary>Words for the enums the windows list, as the tables already say them (UX15 C10: "CaxMax", "DepthDose").</summary>
public static class DisplayNames
{
    public static string Of(MaximumKind kind) => kind switch
    {
        MaximumKind.GlobalMax => "Volume maximum",
        MaximumKind.CaxMax => "CAX maximum (arcs: isocentre)",
        _ => kind.ToString(),
    };

    public static string Of(BeamsCompared beams) => beams switch
    {
        BeamsCompared.Both => "Photons and electrons",
        BeamsCompared.Photon => "Photons",
        BeamsCompared.Electron => "Electrons",
        _ => beams.ToString(),
    };

    public static string Of(CurveKind kind) => kind switch
    {
        CurveKind.DepthDose => "Depth dose",
        CurveKind.Crossplane => "Crossplane",
        CurveKind.Inplane => "Inplane",
        CurveKind.Cylinder => "Unwrapped cylinder",
        CurveKind.Planes => "Planes",
        _ => kind.ToString(),
    };

    /// <summary>What a dose difference is a percentage of, the same choice on every tab (RD16, L8; crcrewso 2026-12-04: "Global reference dose").</summary>
    public const string Global = "Global reference dose";
    public const string Local = "Each point (local)";
    public static IReadOnlyList<string> ScopeChoices { get; } = new[] { Global, Local };
    public static string Scope(bool global) => global ? Global : Local;

    /// <summary>Any value a window lists: its words when it has some, else its own text.</summary>
    public static string Of(object? value) => value switch
    {
        MaximumKind m => Of(m),
        BeamsCompared b => Of(b),
        CurveKind c => Of(c),
        DSC.Library.Matching.DoseMatchStrategy s => ViewModels.MatchModes.Label(s),
        null => "",
        _ => value.ToString() ?? "",
    };
}
