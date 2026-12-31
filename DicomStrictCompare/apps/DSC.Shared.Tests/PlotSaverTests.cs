using DSC.Library.Comparing;
using DSC.Plots;
using ScottPlot;
using SkiaSharp;

namespace DSC.Shared.Tests;

/// <summary>The one loop and the one image writer every export uses (FX60).</summary>
[TestClass]
public class PlotSaverTests
{
    private static Plot Figure()
    {
        var plot = new Plot();
        plot.Add.Scatter(new double[] { 1, 2, 3, 4 }, new double[] { 1, 4, 9, 16 }).LegendText = "a curve";
        plot.Title("A figure");
        plot.ShowLegend(Edge.Bottom);
        return plot;
    }

    /// <summary>The faster PNG is the same picture ScottPlot saves, pixel for pixel.</summary>
    [TestMethod]
    public void AFasterPngHasTheSamePixels()
    {
        string root = Directory.CreateTempSubdirectory("dsc-png-").FullName;
        try
        {
            string own = Path.Combine(root, "own.png"), ours = Path.Combine(root, "ours.png");
            using (var plot = Figure()) plot.SavePng(own, 600, 400);
            using (var plot = Figure()) PlotSaver.Save(ours, 600, 400, plot.Render);
            using SKBitmap a = SKBitmap.Decode(own), b = SKBitmap.Decode(ours);
            Assert.AreEqual((600, 400), (b.Width, b.Height));
            CollectionAssert.AreEqual(a.Pixels, b.Pixels);
            Assert.IsTrue(a.Pixels.Distinct().Count() > 10, "a figure, not a blank image");
            using (var plot = Figure())
                Assert.ThrowsExactly<ArgumentException>(() => PlotSaver.Save(Path.Combine(root, "x.gif"), 600, 400, plot.Render));
        }
        finally { Directory.Delete(root, true); }
    }

    /// <summary>On Windows two plots are drawn at once, however many threads: more is slower there (FX71).</summary>
    [TestMethod]
    public void WindowsDrawsTwoAtATime()
    {
        string root = Directory.CreateTempSubdirectory("dsc-png-").FullName;
        try
        {
            int now = 0, most = 0;
            var turn = new object();
            PlotSaver.Run(Enumerable.Range(0, 40).ToArray(), i => PlotSaver.Save(Path.Combine(root, $"{i}.png"), 200, 200, (_, _) =>
            {
                lock (turn) most = Math.Max(most, ++now);
                Thread.Sleep(5);
                lock (turn) now--;
            }), (i, ex) => Assert.Fail($"{i}: {ex.Message}"), threads: 8);
            Assert.AreEqual(40, Directory.GetFiles(root).Length);
            if (OperatingSystem.IsWindows()) Assert.AreEqual(2, most);
        }
        finally { Directory.Delete(root, true); }
    }

    /// <summary>Every job runs once, a failure costs only itself, and the progress counts up to the end.</summary>
    [TestMethod]
    public void AFailedPlotCostsOnlyItself()
    {
        var saved = new System.Collections.Concurrent.ConcurrentBag<int>();
        var (failed, said) = (new List<(int, string)>(), new List<string>());
        PlotSaver.Run(Enumerable.Range(0, 60).ToArray(), i => { if (i % 20 == 7) throw new IOException("no room"); saved.Add(i); },
            (i, ex) => failed.Add((i, ex.Message)), said.Add);
        CollectionAssert.AreEqual(Enumerable.Range(0, 60).Where(i => i % 20 != 7).ToArray(), saved.Order().ToArray());
        CollectionAssert.AreEquivalent(new[] { (7, "no room"), (27, "no room"), (47, "no room") }, failed);
        CollectionAssert.AreEqual(new[] { "Drawing plots: 25 of 60", "Drawing plots: 50 of 60", "Drawing plots: 60 of 60" }, said);
    }

    [TestMethod]
    public void CancellingStopsBeforeTheRest()
    {
        using var cancel = new CancellationTokenSource();
        int saved = 0;
        Assert.ThrowsExactly<OperationCanceledException>(() => PlotSaver.Run(new int[1000],
            _ => { Thread.Sleep(1); if (Interlocked.Increment(ref saved) == 5) cancel.Cancel(); }, (_, ex) => Assert.Fail(ex.Message), null, cancel.Token, 2));
        Assert.IsTrue(saved < 20, $"{saved} saved after cancelling at 5");
    }

    /// <summary>Doses held for each plot limit how many are drawn at once; scans hold next to nothing.</summary>
    [TestMethod]
    public void ThreadsFitInHalfTheFreeMemory()
    {
        const long gb = 1L << 30;
        Assert.AreEqual(CpuTopology.Threads, PlotSaver.Threads());
        Assert.AreEqual(Math.Min(2, CpuTopology.Threads), PlotSaver.Threads(gb, 4 * gb));
        Assert.AreEqual(1, PlotSaver.Threads(8 * gb, 4 * gb), "one at a time rather than none");
        Assert.AreEqual(CpuTopology.Threads, PlotSaver.Threads(1, 64 * gb));
    }
}
