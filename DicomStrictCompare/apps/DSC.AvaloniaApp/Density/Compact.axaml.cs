using Avalonia.Markup.Xaml;
using Avalonia.Styling;

namespace DSC.AvaloniaApp.Density;

/// <summary>The compact view's styles (Compact.axaml), added to and removed from the app's by <see cref="App"/>.</summary>
public partial class CompactStyles : Styles
{
    public CompactStyles() => AvaloniaXamlLoader.Load(this);
}
