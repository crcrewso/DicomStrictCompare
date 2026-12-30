using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;
using Avalonia.Styling;
using Avalonia.Themes.Fluent;
using Avalonia.VisualTree;
using DSC.AvaloniaApp.Density;
using DSC.AvaloniaApp.Views;
using DSC.Shared;
using DSC.Shared.ViewModels;

namespace DSC.AvaloniaApp;

public partial class App : Application
{
    /// <summary>
    /// The wheel over a list box just used changed its choice instead of scrolling the page (crane, 2026-12-29: Test and
    /// Reference included). Avalonia does that to a closed box with the focus, so the wheel is caught on its way there.
    /// The arrow keys still change it, and an open list still scrolls.
    /// </summary>
    static App() => InputElement.PointerWheelChangedEvent.AddClassHandler<ComboBox>((box, e) =>
    {
        if (box.IsDropDownOpen || !box.IsKeyboardFocusWithin) return;
        e.Handled = true;
        foreach (var page in box.GetVisualAncestors().OfType<ScrollViewer>())
        {
            double end = page.Extent.Height - page.Viewport.Height, to = Math.Clamp(page.Offset.Y - e.Delta.Y * WheelNotch, 0, Math.Max(0, end));
            if (to == page.Offset.Y) continue;   // at its end: the one around it, as the wheel does elsewhere
            page.Offset = page.Offset.WithY(to);
            return;
        }
    }, RoutingStrategies.Tunnel);

    /// <summary>How far one notch scrolls a page: Avalonia's own distance.</summary>
    private const double WheelNotch = 50;

    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    private void ApplyTheme(AppTheme theme) => RequestedThemeVariant = theme switch
    {
        AppTheme.Light => Avalonia.Styling.ThemeVariant.Light,
        AppTheme.Dark => Avalonia.Styling.ThemeVariant.Dark,
        _ => Avalonia.Styling.ThemeVariant.Default,
    };

    private CompactStyles? _compact;

    /// <summary>The compact or the standard view, in every open window at once.</summary>
    private void ApplyDensity(bool compact)
    {
        Styles.OfType<FluentTheme>().First().DensityStyle = compact ? DensityStyle.Compact : DensityStyle.Normal;
        _compact ??= new CompactStyles();
        if (compact)
        {
            if (!Styles.Contains(_compact)) Styles.Add(_compact);
        }
        else if (Styles.Remove(_compact))
        {
            // Avalonia takes a removed style off logical children only, so a table's cells and headings, inside its
            // template, kept the compact one. Adding a style restyles every control; this one changes nothing.
            var restyle = new Style(x => x.Is<Window>()) { Setters = { new Setter(Control.TagProperty, null) } };
            Styles.Add(restyle);
            Styles.Remove(restyle);
        }
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            // The view owns the view model's lifetime. The folder picker is a platform service, so the
            // view hands the view model a delegate rather than the view model reaching for the window.
            var window = new MainWindow();
            var viewModel = new MainViewModel(window.PickFolderAsync, MachineSettings.DefaultPath, Program.Log) { AskPlots = window.AskPlotsAsync };
            var options = LaunchOptions.FromCommandLine();
            viewModel.Apply(options);
            // The Settings tab's theme and view, now and as they change (crcrewso, 2026-11-30 and 2026-12-24).
            ApplyTheme(viewModel.Theme);
            ApplyDensity(viewModel.ShowsCompact);
            viewModel.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(MainViewModel.Theme)) ApplyTheme(viewModel.Theme);
                if (e.PropertyName == nameof(MainViewModel.ShowsCompact)) ApplyDensity(viewModel.ShowsCompact);
            };
            window.DataContext = viewModel;
            window.StartAt(viewModel.Window);
            window.Opened += async (_, _) =>
            {
                await viewModel.AutoRunIfRequestedAsync(options);
                if (options.ShowGraphs) window.ShowGraphs();
                await viewModel.Graph.ApplyAsync(options);
                if (options.ScanFolder is not null)
                {
                    window.ShowScans();
                    await viewModel.Scans.ApplyAsync(options);
                }
                if (options.ViewerReference is { } source && options.ViewerEvaluated is { } target)
                {
                    window.ShowViewer();
                    await viewModel.Viewer.ShowAsync(source, target);
                }
            };
            desktop.MainWindow = window;
            desktop.Exit += (_, _) => viewModel.Viewer.Dispose();   // deletes the 3D viewer's maps
        }
        base.OnFrameworkInitializationCompleted();
    }
}
