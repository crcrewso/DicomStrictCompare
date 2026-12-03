using System.Net;
using DSC.Shared.Help;

namespace DSC.Shared.Tests;

/// <summary>RD13: the user guide, served from this computer, at the part for the tab shown.</summary>
[TestClass]
public class HelpServerTests
{
    [TestMethod]
    public void EachTabOpensItsOwnPart()
    {
        Assert.AreEqual("getting-started.html#a-first-comparison-of-doses", HelpServer.SectionFor("Doses vs doses", null));
        Assert.AreEqual("getting-started.html#where-two-doses-disagree", HelpServer.SectionFor("Doses vs doses", "3D viewer"));
        Assert.AreEqual("getting-started.html#a-first-comparison-of-doses", HelpServer.SectionFor("Doses vs doses", "Results"),
            "the tab Doses vs doses opens on");
        Assert.AreEqual("results.html", HelpServer.SectionFor("Doses vs doses", "Plans"));
        Assert.AreEqual("getting-started.html#water-tank-scans", HelpServer.SectionFor("Doses vs scans"));
        Assert.AreEqual("getting-started.html#water-tank-scans", HelpServer.SectionFor("Scans vs scans"));
        Assert.AreEqual("getting-started.html#settings", HelpServer.SectionFor("Settings"));
        Assert.AreEqual("index.html", HelpServer.SectionFor(null));
    }

    [TestMethod]
    public async Task TheGuideOrTheWayToAddItIsServedFromThisComputer()
    {
        var server = HelpServer.Shared;
        StringAssert.StartsWith(server.Url, "http://127.0.0.1:");
        using var http = new HttpClient();
        var page = await http.GetAsync(server.Url);
        Assert.AreEqual(HttpStatusCode.OK, page.StatusCode);
        string html = await page.Content.ReadAsStringAsync();
        if (HelpServer.HasGuide)
        {
            StringAssert.Contains(html, "DicomStrictCompare");
            Assert.AreEqual(HttpStatusCode.OK, (await http.GetAsync(server.UrlFor("getting-started.html"))).StatusCode);
            Assert.AreEqual(HttpStatusCode.NotFound, (await http.GetAsync(server.Url + "no-such-page.html")).StatusCode);
        }
        else
        {
            StringAssert.Contains(html, "The user guide isn't in this build");
            Assert.AreEqual(server.Url, server.UrlFor("results.html").AbsoluteUri, "without the guide, every part is that page");
        }
    }
}
