using Avalonia;
using DSC.Shared.Logging;

namespace DSC.AvaloniaApp;

internal static class Program
{
    // Avalonia's entry point is deliberately small: the framework owns the main loop, and the
    // AppBuilder is where platform detection, fonts and logging are configured.
    /// <summary>This launch's log file (FX43).</summary>
    internal static AppLog Log { get; private set; } = AppLog.None;

    [STAThread]
    public static void Main(string[] args)
    {
        // --version prints the build and exits (PK16). A Windows window program has no console of its own, so it borrows
        // the one it was started from.
        if (args.Contains("--version"))
        {
            if (OperatingSystem.IsWindows()) AttachConsole(-1);
            Console.WriteLine(DSC.Library.BuildInfo.VersionText());
            return;
        }
        // The viewer's web view is WebKitGTK on Linux, which embeds only under GTK's X11 backend; Avalonia itself
        // runs on X11 (XWayland under a Wayland session), so GTK must not pick Wayland.
        if (OperatingSystem.IsLinux()) Environment.SetEnvironmentVariable("GDK_BACKEND", "x11");
        var log = Log = AppLog.Open(AppLog.DefaultFolder);
        // The system still ends the program; this leaves the reason behind.
        AppDomain.CurrentDomain.UnhandledException += (_, e) => log.Write($"DSC stopped on an error: {e.ExceptionObject}");
        TaskScheduler.UnobservedTaskException += (_, e) => log.Failed("A background task", e.Exception);
        BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
        // Not a using: Windows would run it after a crash too, and the log would end with "Closed.".
        log.Dispose();
    }

    [System.Runtime.InteropServices.DllImport("kernel32.dll")]
    private static extern bool AttachConsole(int processId);

    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<App>()
        .UsePlatformDetect()
        .WithInterFont()
        .LogToTrace();
}
