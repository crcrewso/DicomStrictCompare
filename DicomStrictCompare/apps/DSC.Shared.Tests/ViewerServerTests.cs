using System.Net;
using DSC.Shared.ViewModels;
using DSC.Shared.Viewer;

namespace DSC.Shared.Tests;

[TestClass]
public class ViewerServerTests
{
    /// <summary>The PDF printed from a pair names its plan, beam, sides and criterion, in characters Windows accepts.</summary>
    [TestMethod]
    public void ThePrintedFileIsNamedForItsPairAndCriterion()
    {
        Assert.AreEqual("STBjaw-06f10x10-E15_V15-vs-E18_V18-Gamma-3pct-2mm-10pct-global",
            ExportFolder.PrintName("STBjaw / 06f10x10", "E15 V15", "E18/V18", new DtaSpec(3, 2, 10, true, true)));
        Assert.AreEqual("RD.a-Strict-0.1pct-0mm-5pct-local", ExportFolder.PrintName("RD.a", null, null, new DtaSpec(0.1, 0, 5, false, false)));
        // Aliases and plan names too: the browser on Windows drops what stands between two "%".
        Assert.AreEqual("Wedge_30pct-06x-Old_-2pct-vs-New-Gamma-3pct-3mm-10pct-global",
            ExportFolder.PrintName("Wedge 30% / 06x", "Old -2%", "New", new DtaSpec(3, 3, 10, true, true)));
    }

    /// <summary>A row opened from the results carries its run's aliases; doses chosen by hand carry none.</summary>
    [TestMethod]
    public async Task ARowsPageCarriesItsRunsAliases()
    {
        string folder = ComparisonRunnerTests.Resources();
        var row = ComparisonRunner.Run(new ComparisonRequest(folder, folder, "E15 V15", "E18", new[] { new DtaSpec(3, 2, 10, true, true) })).Rows.First();
        using var viewer = new ViewerViewModel();
        await viewer.ShowAsync(row, "E15 V15", "E18");
        StringAssert.Contains(Uri.UnescapeDataString(viewer.Url!.Query), "-E15_V15-vs-E18-Gamma-3pct-2mm-10pct-global", viewer.Status);
        await viewer.ShowAsync(row.SourcePath! + "x", row.TargetPath!);   // a missing file: the page says so, without a name
        Assert.IsFalse(viewer.Url!.Query.Contains("name="), viewer.Url.Query);
        await viewer.ShowAsync(row.SourcePath!, row.TargetPath!);
        string chosen = Uri.UnescapeDataString(viewer.Url!.Query);
        Assert.IsTrue(chosen.Contains("name=") && !chosen.Contains("-vs-"), chosen);
    }

    /// <summary>
    /// The page and NiiVue come from inside the assembly (release to-do PK1), so a single-file release needs no Viewer
    /// folder beside it; the maps still come from their folder, and nothing else is served.
    /// </summary>
    [TestMethod]
    public async Task ThePageAndNiiVueAreServedFromTheAssemblyAndTheMapsFromTheirFolder()
    {
        string maps = Path.Combine(Path.GetTempPath(), "dsc-viewer-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(maps);
        try
        {
            File.WriteAllText(Path.Combine(maps, DifferenceViewer.InfoFile), "{}");
            using var server = new ViewerServer(maps);
            using var http = new HttpClient();
            var page = await http.GetAsync(server.Url);
            Assert.AreEqual(HttpStatusCode.OK, page.StatusCode);
            StringAssert.Contains(await page.Content.ReadAsStringAsync(), "<html");
            var niivue = await http.GetAsync(server.Url + "niivue.umd.js");
            Assert.AreEqual(HttpStatusCode.OK, niivue.StatusCode);
            Assert.IsTrue((await niivue.Content.ReadAsByteArrayAsync()).Length > 1_000_000, "the whole of NiiVue");
            Assert.AreEqual(HttpStatusCode.OK, (await http.GetAsync(server.Url + "maps/" + DifferenceViewer.InfoFile)).StatusCode);
            Assert.AreEqual(HttpStatusCode.NotFound, (await http.GetAsync(server.Url + "maps/other.txt")).StatusCode);
            Assert.IsFalse(Directory.Exists(Path.Combine(AppContext.BaseDirectory, "Viewer")), "no Viewer folder beside the program");
        }
        finally { Directory.Delete(maps, true); }
    }
}
