using DSC.Library.Comparing;
using DSC.Shared.Graphs;

namespace DSC.Shared;

/// <summary>Words for the enums the windows list, as the tables already say them (UX15 C10: "CaxMax", "DepthDose").</summary>
public static class DisplayNames
{
    public static string Of(MaximumKind kind) => kind switch
    {
        MaximumKind.GlobalMax => "Global maximum",
        MaximumKind.CaxMax => "CAX maximum",
        _ => kind.ToString(),
    };

    public static string Of(CurveKind kind) => kind switch
    {
        CurveKind.DepthDose => "Depth dose",
        CurveKind.Crossplane => "Crossplane",
        CurveKind.Inplane => "Inplane",
        _ => kind.ToString(),
    };

    /// <summary>Any value a window lists: its words when it has some, else its own text.</summary>
    public static string Of(object? value) => value switch
    {
        MaximumKind m => Of(m),
        CurveKind c => Of(c),
        DSC.Library.Matching.DoseMatchStrategy s => ViewModels.MatchModes.Label(s),
        null => "",
        _ => value.ToString() ?? "",
    };
}
