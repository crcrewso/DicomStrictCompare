using System;
using System.Reflection;

namespace DSC.Library
{
    /// <summary>
    /// The version the build stamped (Directory.Build.props): "2.0.0" or "2.0.0-beta.1", plus the commit. Exports write
    /// <see cref="Full"/>, so a report can say which build made it (release to-do PK7).
    /// </summary>
    public static class BuildInfo
    {
        private static readonly string Informational =
            typeof(BuildInfo).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "";

        /// <summary>"2.0.0", without the commit.</summary>
        public static string Version => Informational.Split('+')[0] is { Length: > 0 } v ? v : "unknown";

        /// <summary>The commit the build was made from, or null when it wasn't stamped.</summary>
        public static string? Commit => Informational.Split('+') is [_, var c, ..] && c.Length > 0 ? c : null;

        /// <summary>"2.0.0+&lt;commit&gt;", or the version alone when no commit was stamped.</summary>
        public static string Full => Commit is { } c ? $"{Version}+{c}" : Version;

        /// <summary>The build number: the commit's first 7 characters, as GitHub shows it, or null when none was stamped.</summary>
        public static string? Build => Commit is { } c ? c[..Math.Min(7, c.Length)] : null;

        /// <summary>
        /// "DicomStrictCompare 2.0.0, build 1927dde", as About, Help and <c>--version</c> show it (crcrewso, 2026-12-21:
        /// "DSC Build number should show in about, help, and --version"; PK16).
        /// </summary>
        public static string Line(string tool = "DicomStrictCompare") =>
            $"{tool} {Version}, build {Build ?? "not stamped"}";

        /// <summary><see cref="Line"/>, then the whole commit on a second line when there is one: what <c>--version</c> prints.</summary>
        public static string VersionText(string tool = "DicomStrictCompare") =>
            Commit is { } c ? $"{Line(tool)}{Environment.NewLine}commit {c}" : Line(tool);
    }
}
