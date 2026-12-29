using CommunityToolkit.Mvvm.ComponentModel;
using DSC.Library.Profiles;

namespace DSC.Shared.ViewModels;

/// <summary>One side in the Reference list of Doses vs scans, named by its alias. The object stays while the name changes, so the choice does too.</summary>
public sealed partial class ReferenceChoice(ProfileReference value) : ObservableObject
{
    public ProfileReference Value { get; } = value;
    [ObservableProperty] private string _name = value.ToString();
}
