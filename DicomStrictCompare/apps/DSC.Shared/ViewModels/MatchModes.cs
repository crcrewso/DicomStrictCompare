using DSC.Library.Matching;

namespace DSC.Shared.ViewModels;

/// <summary>A pairing strategy as the front ends name it.</summary>
public sealed record MatchMode(DoseMatchStrategy Strategy, string Label)
{
    public override string ToString() => Label;
}

/// <summary>
/// The pairing choices the front ends offer (crcrewso, 2026-11-16): plan UID and beam name in place of plan UID and
/// beam number, plan label and beam name, and patient, plan label and beam name.
/// </summary>
public static class MatchModes
{
    public static MatchMode PlanUidAndBeamName { get; } = new(DoseMatchStrategy.PlanUidAndBeamName, "plan UID and beam name");
    public static MatchMode PlanLabelAndBeamName { get; } = new(DoseMatchStrategy.PlanLabelAndBeamName, "plan label and beam name");
    public static MatchMode Identifier { get; } = new(DoseMatchStrategy.Identifier, "patient, plan label and beam name");
    /// <summary>A preview (crcrewso, 2026-12-03; "preview" since 2026-12-06): what the beam delivers, whatever it's called.</summary>
    public static MatchMode BeamParameters { get; } = new(DoseMatchStrategy.BeamParameters, "beam parameters (preview)");

    /// <summary>A strategy in words, as its radio button says it.</summary>
    public static string Label(DoseMatchStrategy strategy) => All.FirstOrDefault(m => m.Strategy == strategy)?.Label ?? strategy.ToString();

    /// <summary>Every mode, the hidden ones too.</summary>
    public static IReadOnlyList<MatchMode> All { get; } = new[] { PlanUidAndBeamName, PlanLabelAndBeamName, Identifier, BeamParameters };

    /// <summary>
    /// The windows' choices, the first being the default. Plan UID is hidden (crcrewso, 2026-12-03: "hide the match by uid
    /// option in both GUIs"); <c>--match uid</c> still selects it.
    /// </summary>
    public static IReadOnlyList<MatchMode> Window { get; } = new[] { PlanLabelAndBeamName, Identifier, BeamParameters };
}
