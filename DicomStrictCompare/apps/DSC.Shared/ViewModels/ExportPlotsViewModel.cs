using CommunityToolkit.Mvvm.ComponentModel;
using DSC.Library.Profiles;

namespace DSC.Shared.ViewModels;

/// <summary>
/// What the Doses vs doses export asks before it draws (crcrewso, 2026-12-29): the depth dose, profiles at the Graphs tab's
/// depths, profiles at others, or any of them together. The answers are kept until the window closes.
/// </summary>
public sealed partial class ExportPlotsViewModel : ObservableObject
{
    [ObservableProperty] private string _intro = "";
    [ObservableProperty] private bool _depthDose = true;
    [ObservableProperty] private bool _graphDepths;
    [ObservableProperty] private string _graphDepthsLabel = "";
    [ObservableProperty] private bool _otherDepths;
    [ObservableProperty] private string _otherText = "";
    [ObservableProperty] private bool _arcs = true;
    /// <summary>Why the choice can't be used yet, or empty.</summary>
    [ObservableProperty] private string _problem = "";

    private DepthSettings _graphs = DepthSettings.Default;

    /// <summary>Typing a depth ticks its box, and clears what was wrong with the last.</summary>
    partial void OnOtherTextChanged(string value) => (OtherDepths, Problem) = (!string.IsNullOrWhiteSpace(value), "");

    /// <summary>Ready to be shown: which pairs are drawn, and the Graphs tab's depths as they are now.</summary>
    public void Open(DSC.Plots.PlotSelection pairs, DepthSettings graphs)
    {
        _graphs = graphs;
        Intro = pairs == DSC.Plots.PlotSelection.Failing ? "Draw, for each pair with a failed point:" : "Draw, for each pair:";
        GraphDepthsLabel = $"Inplane and crossplane at the Graphs tab's depths ({graphs})";
        Problem = "";
    }

    /// <summary>The curves chosen, or null with <see cref="Problem"/> set.</summary>
    public DosePlots? Choice()
    {
        Problem = "";
        DepthSettings? other = null;
        if (OtherDepths)
            try { other = DepthSettings.Parse(OtherText); }
            catch (Exception ex) when (ex is FormatException or ArgumentException) { Problem = "Other depths: " + ex.Message; return null; }
        if (!DepthDose && !GraphDepths && !Arcs && other is null) { Problem = "Choose at least one. For no plots, set Plots to None beside Export results."; return null; }
        var sets = new[] { GraphDepths ? _graphs : null, other }.OfType<DepthSettings>().ToArray();
        return new DosePlots(DepthDose, sets.Length == 0 ? null : new DepthSettings(sets.SelectMany(s => s.DepthsMm), sets.Any(s => s.IncludeDmax)), Arcs);
    }
}
