using Avalonia.Controls;
using Avalonia.Interactivity;
using DSC.Shared.ViewModels;

namespace DSC.AvaloniaApp.Views;

/// <summary>The header-fix form; closes with what the person chose, and stays open on Save while a value can't be used,
/// and on Apply, which saves and recalculates without closing.</summary>
public partial class HeaderFixWindow : Window
{
    public HeaderFixWindow() => InitializeComponent();

    private void OnSave(object? sender, RoutedEventArgs e)
    {
        if (DataContext is HeaderFixViewModel form && form.ToFix() is null) return;   // Problem says why
        Close(HeaderFixOutcome.Save);
    }

    /// <summary>Saves and recalculates, and stays open (crcrewso, 2026-12-21).</summary>
    private async void OnApply(object? sender, RoutedEventArgs e)
    {
        if (DataContext is HeaderFixViewModel form) await form.ApplyAsync();
    }

    private void OnRemove(object? sender, RoutedEventArgs e) => Close(HeaderFixOutcome.Remove);

    private void OnCancel(object? sender, RoutedEventArgs e) => Close(HeaderFixOutcome.Cancel);
}
