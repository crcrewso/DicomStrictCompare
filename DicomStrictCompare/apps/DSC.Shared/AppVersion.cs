namespace DSC.Shared;

/// <summary>The release's version for the windows: <see cref="DSC.Library.BuildInfo"/>, and the windows' titles.</summary>
public static class AppVersion
{
    /// <summary>"2.0.0", without the build's commit.</summary>
    public static string Version => DSC.Library.BuildInfo.Version;

    /// <summary>The commit the build was made from, or null when it wasn't stamped.</summary>
    public static string? Commit => DSC.Library.BuildInfo.Commit;

    /// <summary>"DicomStrictCompare 2.0.0, build 1927dde": the Settings tab's About, the guide's footer and --version (PK16).</summary>
    public static string About => DSC.Library.BuildInfo.Line();

    /// <summary>The whole commit, for About's hover text, or a note that the build wasn't stamped.</summary>
    public static string AboutDetail => Commit is { } c ? $"Built from commit {c}." : "This build has no commit stamped.";

    /// <summary>A window's title: "DicomStrictCompare 2.0.0", with the window's name after it when there is one.</summary>
    public static string Title(string? window = null) =>
        $"DicomStrictCompare {Version}" + (window is null ? "" : $" ({window})");
}
