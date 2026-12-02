using System.Reflection;

namespace DSC.Shared;

/// <summary>
/// The release's version as the build stamped it (Directory.Build.props): "2.0.0", or "2.0.0-beta.1", with the commit
/// kept apart for exports (release to-do PK7).
/// </summary>
public static class AppVersion
{
    private static readonly string Informational =
        typeof(AppVersion).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "";

    /// <summary>"2.0.0", without the build's commit.</summary>
    public static string Version => Informational.Split('+')[0] is { Length: > 0 } v ? v : "unknown";

    /// <summary>The commit the build was made from, or null when it wasn't stamped.</summary>
    public static string? Commit => Informational.Split('+') is [_, var c, ..] && c.Length > 0 ? c : null;

    /// <summary>A window's title: "DicomStrictCompare 2.0.0", with the window's name after it when there is one.</summary>
    public static string Title(string? window = null) =>
        $"DicomStrictCompare {Version}" + (window is null ? "" : $" ({window})");
}
