using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using DSC.Shared;

namespace DSC.AvaloniaApp.Views;

/// <summary>
/// A flagged row's background: one flag's colour, or for several, slanted bands of each that overlap where they meet
/// (crcrewso, 2026-12-30). Rows are recycled, so it is set, or cleared, every time a row is loaded.
/// </summary>
internal static class FlagBands
{
    private const double Band = 110, Overlap = 26, Slant = 0.35;
    private static readonly Dictionary<string, IBrush> Brushes = new();

    public static void Paint(DataGridRow row, IReadOnlyList<RowFlag> flags)
    {
        if (flags.Count == 0) row.ClearValue(DataGridRow.BackgroundProperty);
        else row.Background = For(flags);
    }

    internal static IBrush For(IReadOnlyList<RowFlag> flags)
    {
        string key = string.Join("|", flags.Select(f => f.Color));
        if (Brushes.TryGetValue(key, out var made)) return made;
        var colors = flags.Select(f => Color.Parse(f.Color)).ToArray();
        return Brushes[key] = colors.Length == 1 ? new ImmutableSolidColorBrush(colors[0]) : Bands(colors);
    }

    private static LinearGradientBrush Bands(Color[] colors)
    {
        double length = Band * colors.Length;
        var brush = new LinearGradientBrush
        {
            SpreadMethod = GradientSpreadMethod.Repeat,
            StartPoint = new RelativePoint(0, 0, RelativeUnit.Absolute),
            EndPoint = new RelativePoint(length, length * Slant, RelativeUnit.Absolute),
        };
        for (int i = 0; i < colors.Length; i++)
        {
            double from = i * Band / length, alone = (i * Band + Band - Overlap) / length, to = (i + 1) * Band / length;
            var both = Over(colors[i], colors[(i + 1) % colors.Length]);
            foreach (var (color, at) in new[] { (colors[i], from), (colors[i], alone), (both, alone), (both, to) })
                brush.GradientStops.Add(new GradientStop(color, at));
        }
        return brush;
    }

    /// <summary>One translucent colour laid over another.</summary>
    internal static Color Over(Color top, Color below)
    {
        double a = top.A / 255.0, b = below.A / 255.0, alpha = a + b * (1 - a);
        byte Mix(byte t, byte u) => (byte)Math.Round((t * a + u * b * (1 - a)) / alpha);
        return Color.FromArgb((byte)Math.Round(alpha * 255), Mix(top.R, below.R), Mix(top.G, below.G), Mix(top.B, below.B));
    }
}
