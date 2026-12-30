using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Data;
using Avalonia.Layout;
using Avalonia.Media;
using DSC.Shared;
using DSC.Shared.ViewModels;

namespace DSC.AvaloniaApp.Views;

/// <summary>Asks which plots a Doses vs doses export draws (<see cref="ExportPlotsViewModel"/>); closes with the choice, or null.</summary>
internal sealed class ExportPlotsWindow : Window
{
    public ExportPlotsWindow(ExportPlotsViewModel vm)
    {
        Title = "Plots to export";
        Width = 560;
        SizeToContent = SizeToContent.Height;
        CanResize = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        DataContext = vm;

        CheckBox Box(string property) => new() { [!ToggleButton.IsCheckedProperty] = new Binding(property) };
        var depthDose = Box(nameof(vm.DepthDose));
        depthDose.Content = "Depth dose";
        var graphs = Box(nameof(vm.GraphDepths));
        graphs[!ContentProperty] = new Binding(nameof(vm.GraphDepthsLabel));
        var other = Box(nameof(vm.OtherDepths));
        other.Content = "Inplane and crossplane at other depths";
        var text = new TextBox
        {
            PlaceholderText = "e.g. dmax, 15, 30 mm", MinWidth = 180, [ToolTip.TipProperty] = HelpText.ExportOtherDepths,
            [!TextBox.TextProperty] = new Binding(nameof(vm.OtherText)) { Mode = BindingMode.TwoWay },
        };
        var others = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        others.Children.Add(other);
        others.Children.Add(text);

        var arcs = Box(nameof(vm.Arcs));
        arcs.Content = "Arcs: unwrapped cylinder, and planes through the isocentre";
        arcs[ToolTip.TipProperty] = HelpText.ExportArcs;

        var problem = new TextBlock
        {
            Foreground = new SolidColorBrush(Color.Parse("#C0392B")), TextWrapping = TextWrapping.Wrap,
            [!TextBlock.TextProperty] = new Binding(nameof(vm.Problem)),
            [!IsVisibleProperty] = new Binding(nameof(vm.Problem)) { Converter = Avalonia.Data.Converters.StringConverters.IsNotNullOrEmpty },
        };
        var cancel = new Button { Content = "Cancel", IsCancel = true, MinWidth = 80 };
        var ok = new Button { Content = "Choose folder…", IsDefault = true };
        ok.Classes.Add("accent");
        cancel.Click += (_, _) => Close(null);
        ok.Click += (_, _) => { if (vm.Choice() is { } choice) Close(choice); };
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Right };
        buttons.Children.Add(cancel);
        buttons.Children.Add(ok);

        var body = new StackPanel { Margin = new Thickness(16), Spacing = 10 };
        body.Children.Add(new TextBlock { [!TextBlock.TextProperty] = new Binding(nameof(vm.Intro)) });
        body.Children.Add(depthDose);
        body.Children.Add(graphs);
        body.Children.Add(others);
        body.Children.Add(new TextBlock { Text = HelpText.ExportProfilesNote, FontSize = 11, Opacity = 0.7, TextWrapping = TextWrapping.Wrap });
        body.Children.Add(arcs);
        body.Children.Add(problem);
        body.Children.Add(buttons);
        Content = body;
    }
}
