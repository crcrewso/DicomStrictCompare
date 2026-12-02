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
    }
}
