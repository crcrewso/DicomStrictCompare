using DSClibrary.Matching;

namespace DSCprototypes.Shared.ViewModels;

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

    /// <summary>The comparison window's choices, the first being the default.</summary>
    public static IReadOnlyList<MatchMode> Window { get; } = new[] { PlanUidAndBeamName, PlanLabelAndBeamName, Identifier };
}
