using System.Net;
using DSC.Shared.Viewer;

namespace DSC.Shared.Tests;

[TestClass]
public class ViewerServerTests
{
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
