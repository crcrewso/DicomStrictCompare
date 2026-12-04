using System.Runtime.InteropServices;
using Eto.Drawing;
using Eto.Forms;
using SkiaSharp;

namespace DSC.EtoApp;

/// <summary>
/// ScottPlot's Eto control, drawn in the byte order the platform's Eto bitmap holds (FX18). ScottPlot.Eto 5.1 renders
/// with Skia's default, BGRA, and copies the bytes into an Eto bitmap that GTK holds as RGBA (a Gdk pixbuf), so every
/// plot had red and blue swapped on Linux (the UX15 review). WPF keeps BGRA, as before; to be checked (RL64).
/// </summary>
internal sealed class PlatformEtoPlot : ScottPlot.Eto.EtoPlot
{
    protected override void OnPaint(PaintEventArgs args)
    {
        int width = (int)Bounds.Width, height = (int)Bounds.Height;
        if (width <= 0 || height <= 0) return;
        var order = Eto.Platform.Instance.IsGtk ? SKColorType.Rgba8888 : SKColorType.Bgra8888;
        var info = new SKImageInfo(width, height, order, SKAlphaType.Premul);
        using var surface = SKSurface.Create(info);
        if (surface is null) return;
        Multiplot.Render(surface.Canvas, new ScottPlot.PixelRect(0, width, height, 0));
        using var image = surface.Snapshot();
        using var raster = image.ToRasterImage();
        var pixels = raster.PeekPixels();
        using var bitmap = new Bitmap(width, height, PixelFormat.Format32bppRgba);
        using (var data = bitmap.Lock())
        {
            // Row by row: Skia's and Eto's strides can differ.
            int row = width * 4;
            var span = pixels.GetPixelSpan();
            var buffer = new byte[row];
            for (int y = 0; y < height; y++)
            {
                span.Slice(y * pixels.RowBytes, row).CopyTo(buffer);
                Marshal.Copy(buffer, 0, data.Data + y * data.ScanWidth, row);
            }
        }
        args.Graphics.DrawImage(bitmap, 0, 0);
    }
}
