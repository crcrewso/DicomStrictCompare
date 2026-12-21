using DSC.Shared;

namespace DSC.Shared.Tests;

[TestClass]
public class AppVersionTests
{
    [TestMethod]
    public void TheTitleCarriesTheReleaseVersionAndTheCommitIsKeptApart()
    {
        // Directory.Build.props stamps 2.0.0 (crcrewso, 2026-12-01: "let's call it 2.0"); a pre-release adds a suffix.
        StringAssert.StartsWith(AppVersion.Version, "2.0.0");
        Assert.IsFalse(AppVersion.Version.Contains('+'), "the commit isn't part of the version shown");
        Assert.AreEqual($"DicomStrictCompare {AppVersion.Version}", AppVersion.Title());
        Assert.AreEqual($"DicomStrictCompare {AppVersion.Version} (Eto)", AppVersion.Title("Eto"));
    }

    /// <summary>PK16 (crcrewso, 2026-12-21: "DSC Build number should show in about, help, and --version").</summary>
    [TestMethod]
    public void AboutHelpAndVersionShowTheBuild()
    {
        string line = DSC.Library.BuildInfo.Line();
        StringAssert.StartsWith(line, $"DicomStrictCompare {AppVersion.Version}, build ");
        Assert.AreEqual(line, AppVersion.About);
        if (AppVersion.Commit is { } commit)
        {
            Assert.AreEqual(commit[..7], DSC.Library.BuildInfo.Build, "the build number is the commit's first 7 characters");
            StringAssert.EndsWith(line, commit[..7]);
            StringAssert.Contains(DSC.Library.BuildInfo.VersionText("DSC.Profiles"), $"DSC.Profiles {AppVersion.Version}, build {commit[..7]}");
            StringAssert.EndsWith(DSC.Library.BuildInfo.VersionText(), "commit " + commit);
        }
        else StringAssert.EndsWith(line, "build not stamped");

        string page = System.Text.Encoding.UTF8.GetString(DSC.Shared.Help.HelpServer.WithBuildLine(
            System.Text.Encoding.UTF8.GetBytes("<html><body><p>Guide</p></body></html>")));
        StringAssert.Contains(page, System.Net.WebUtility.HtmlEncode(line) + "</p></body>", "the Help page's footer, inside the body");
    }
}
