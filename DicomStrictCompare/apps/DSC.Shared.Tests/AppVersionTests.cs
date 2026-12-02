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
}
