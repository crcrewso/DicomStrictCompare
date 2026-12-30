using Avalonia.Data.Converters;
using DSC.Shared;

namespace DSC.AvaloniaApp.Views;

/// <summary>An enum in a dropdown as words (<see cref="DisplayNames"/>): "CAX maximum (arcs: isocentre)", not "CaxMax".</summary>
public static class DisplayNameConverter
{
    public static FuncValueConverter<object?, string> Instance { get; } = new(DisplayNames.Of);
}
