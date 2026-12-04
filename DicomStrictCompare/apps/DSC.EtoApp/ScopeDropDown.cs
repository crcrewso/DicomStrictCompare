using Eto.Forms;
using DSC.Shared;

namespace DSC.EtoApp;

/// <summary>Global or local as one choice, the same on every tab (RD16, L8): "Normalization dose (global)", "Each point (local)".</summary>
internal sealed class ScopeDropDown : DropDown
{
    public ScopeDropDown(string tip, bool global)
    {
        foreach (var s in DisplayNames.ScopeChoices) Items.Add(s);
        ToolTip = tip;
        IsGlobal = global;
    }

    public bool IsGlobal
    {
        get => SelectedIndex != 1;
        set => SelectedIndex = value ? 0 : 1;
    }
}
