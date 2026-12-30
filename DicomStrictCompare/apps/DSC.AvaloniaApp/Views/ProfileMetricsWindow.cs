using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Data;
using Avalonia.Layout;
using DSC.Shared;
using DSC.Shared.ViewModels;

namespace DSC.AvaloniaApp.Views;

/// <summary>
/// The profile metrics, in a pop-up beside the scans tabs' exports (crcrewso, 2026-12-04), where the Settings tab had
/// them. A tick shows at once in the figures and the next export, and is kept with the settings.
/// </summary>
internal sealed class ProfileMetricsWindow : Window
{
    public ProfileMetricsWindow(MainViewModel vm)
    {
        Title = "Profile metrics";
        Width = 720;
        SizeToContent = SizeToContent.Height;
        CanResize = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        DataContext = vm;

        var boxes = new WrapPanel { Orientation = Orientation.Horizontal };
        foreach (var item in vm.ProfileMetricItems)
            boxes.Children.Add(new CheckBox
            {
                DataContext = item, Content = item.Label, Width = 340, [ToolTip.TipProperty] = item.Tip,
                [!ToggleButton.IsCheckedProperty] = new Binding(nameof(item.IsChecked)),
            });
        var iec = new CheckBox
        {
            Content = HelpText.IecHalfFieldLabel, [ToolTip.TipProperty] = HelpText.IecBanding,
            [!ToggleButton.IsCheckedProperty] = new Binding(nameof(vm.IecHalfField)),
        };
        var centre = new CheckBox
        {
            Content = HelpText.MetricsAboutSessionCentreLabel, [ToolTip.TipProperty] = HelpText.MetricsAboutSessionCentre,
            [!ToggleButton.IsCheckedProperty] = new Binding(nameof(vm.MetricsAboutSessionCentre)),
        };
        var detector = new CheckBox
        {
            Content = HelpText.MetricsDetectorLabel, [ToolTip.TipProperty] = HelpText.MetricsDetector,
            [!ToggleButton.IsCheckedProperty] = new Binding(nameof(vm.MetricsDetector)),
        };
        var close = new Button { Content = "Close", IsDefault = true, IsCancel = true, MinWidth = 80, HorizontalAlignment = HorizontalAlignment.Right };
        close.Click += (_, _) => Close();

        var body = new StackPanel { Margin = new Thickness(16), Spacing = 10 };
        body.Children.Add(new TextBlock { Text = HelpText.ProfileMetricsSection, TextWrapping = Avalonia.Media.TextWrapping.Wrap });
        body.Children.Add(boxes);
        body.Children.Add(iec);
        body.Children.Add(centre);
        body.Children.Add(detector);
        body.Children.Add(close);
        Content = body;
    }
}
