using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using DSCproto.AvaloniaApp.Views;
using DSCprototypes.Shared;
using DSCprototypes.Shared.ViewModels;

namespace DSCproto.AvaloniaApp;

public partial class App : Application
{
    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    private void ApplyTheme(AppTheme theme) => RequestedThemeVariant = theme switch
    {
        AppTheme.Light => Avalonia.Styling.ThemeVariant.Light,
        AppTheme.Dark => Avalonia.Styling.ThemeVariant.Dark,
        _ => Avalonia.Styling.ThemeVariant.Default,
    };

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            // The view owns the view model's lifetime. The folder picker is a platform service, so the
            // view hands the view model a delegate rather than the view model reaching for the window.
            var window = new MainWindow();
            var viewModel = new MainViewModel(window.PickFolderAsync, MachineSettings.DefaultPath);
            var options = LaunchOptions.FromCommandLine();
            viewModel.Apply(options);
            // The Settings tab's theme, now and as it changes (crcrewso, 2026-11-30).
            ApplyTheme(viewModel.Theme);
            viewModel.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(MainViewModel.Theme)) ApplyTheme(viewModel.Theme); };
            window.DataContext = viewModel;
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
                if (options.ViewerSource is { } source && options.ViewerTarget is { } target)
                {
                    window.ShowViewer();
                    await viewModel.Viewer.ShowAsync(source, target);
                }
            };
            desktop.MainWindow = window;
        }
        base.OnFrameworkInitializationCompleted();
    }
}
