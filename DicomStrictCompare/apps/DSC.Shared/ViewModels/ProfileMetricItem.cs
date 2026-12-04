using CommunityToolkit.Mvvm.ComponentModel;
using DSC.Library.Profiles;

namespace DSC.Shared.ViewModels;

/// <summary>A profile metric's tick on the Settings tab.</summary>
public sealed partial class ProfileMetricItem : ObservableObject
{
    public ProfileMetricItem(ProfileMetric metric, string label, string tip)
    {
        (Metric, Label, Tip) = (metric, label, tip);
    }

    public ProfileMetric Metric { get; }
    public string Label { get; }
    public string Tip { get; }
    [ObservableProperty] private bool _isChecked;
}
