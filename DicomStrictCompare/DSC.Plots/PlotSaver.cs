using DSC.Library.Comparing;
using ScottPlot;
using SkiaSharp;

namespace DSC.Plots;

/// <summary>
/// How every export draws and saves its plots (crcrewso, 2026-12-30: "why do we have three different plotting pipelines?"):
/// one loop, on the threads the user chose, and one way to write an image.
/// </summary>
public static class PlotSaver
{
    /// <summary>A progress line comes this often, and at the end.</summary>
    public const int SayEvery = 25;

    /// <summary>
    /// The threads the user chose, or one per physical core, and fewer when <paramref name="bytesEach"/>, what one plot keeps in memory, times the cores wouldn't
    /// fit in half the free memory.
    /// </summary>
    public static int Threads(long bytesEach = 0, long? freeBytes = null) =>
        bytesEach <= 0 ? CpuTopology.Threads
            : (int)Math.Clamp((freeBytes ?? FreeMemory.Bytes()) / 2 / bytesEach, 1, CpuTopology.Threads);

    /// <summary>
    /// Runs <paramref name="save"/> for each job, several at once, so it must be safe to. A job that throws goes to
    /// <paramref name="failed"/> and costs only itself. Cancelling lets the plots being drawn finish, then throws.
    /// <paramref name="failed"/> and <paramref name="say"/> are called one at a time.
    /// </summary>
    public static void Run<T>(IReadOnlyList<T> jobs, Action<T> save, Action<T, Exception> failed, Action<string>? say = null,
        CancellationToken cancellation = default, int? threads = null)
    {
        ArgumentNullException.ThrowIfNull(jobs);
        ArgumentNullException.ThrowIfNull(save);
        ArgumentNullException.ThrowIfNull(failed);
        var turn = new object();
        int done = 0;
        var options = new ParallelOptions { MaxDegreeOfParallelism = threads is > 0 ? threads.Value : Threads(), CancellationToken = cancellation };
        Parallel.For(0, jobs.Count, options, i =>
        {
            cancellation.ThrowIfCancellationRequested();   // before each plot: the loop hands them out in runs
            Exception? problem = null;
            try { save(jobs[i]); }
            catch (Exception ex) when (ex is not OperationCanceledException) { problem = ex; }
            lock (turn)
            {
                if (problem is not null) failed(jobs[i], problem);
                if (++done % SayEvery == 0 || done == jobs.Count) say?.Invoke($"Drawing plots: {done} of {jobs.Count}");
            }
        });
    }

    /// <summary>
    /// How many plots are drawn at once. On Windows SkiaSharp lets one thread at a time through for text, and more only get in each other's way:
    /// 1,050 plots took 25 s with 16 and 9 s with two (crane, 2026-12-31). Linux has no such limit. Compressing and writing always use every thread.
    /// </summary>
    private static readonly SemaphoreSlim Drawing = new(OperatingSystem.IsWindows() ? 2 : int.MaxValue);

    /// <summary>
    /// Draws an image and saves it; the format is the extension's, .png or .svg. ScottPlot's own PNGs try every filter at
    /// level 6: 27 ms for a 1200 x 900 figure, where one filter at level 3 takes 6 ms for the same pixels, 6% larger (2026-12-30).
    /// </summary>
    public static void Save(string path, int width, int height, Action<SKCanvas, PixelRect> render)
    {
        ArgumentNullException.ThrowIfNull(render);
        if (width < 100 || height < 100) throw new ArgumentOutOfRangeException(nameof(width), "a plot needs at least 100 x 100 pixels");
        var all = new PixelRect(0, width, height, 0);
        switch (Path.GetExtension(path).ToLowerInvariant())
        {
            case ".png":
                using (var surface = SKSurface.Create(new SKImageInfo(width, height, SKColorType.Rgba8888, SKAlphaType.Premul)))
                {
                    Draw(surface.Canvas);
                    using var pixels = surface.PeekPixels();
                    using var png = pixels.Encode(new SKPngEncoderOptions(SKPngEncoderFilterFlags.Up, 3))
                        ?? throw new IOException("the image couldn't be encoded");
                    using var file = File.Create(path);
                    png.SaveTo(file);
                }
                break;
            case ".svg":
                using (var stream = File.Create(path))
                using (var canvas = SKSvgCanvas.Create(new SKRect(0, 0, width, height), stream))
                    Draw(canvas);
                break;
            default:
                throw new ArgumentException($"'{Path.GetExtension(path)}' isn't a plot format: use .png or .svg", nameof(path));
        }

        void Draw(SKCanvas canvas)
        {
            Drawing.Wait();
            try { render(canvas, all); }
            finally { Drawing.Release(); }
        }
    }
}
