using ScottPlot;
using ScottPlot.Plottables;

namespace DSC.Plots;

/// <summary>
/// A text box that stays inside its plot: the text gets smaller, to <see cref="Smallest"/>, then its first line goes (how the
/// curves are normalized, which the axis title says), then lines from the end. Its lines used to be cut off at the top.
/// </summary>
internal sealed class FittingBox : Annotation
{
    public const float Smallest = 8;

    public override void Render(RenderPack rp)
    {
        var (text, size) = (LabelText, LabelFontSize);
        try
        {
            var lines = text.Split('\n').ToList();
            bool Fits() => LabelStyle.Measure(LabelText, rp.Paint).Height + LabelPixelPadding.Vertical + 2 * Math.Abs(OffsetY) <= rp.DataRect.Height;
            while (!Fits() && LabelFontSize > Smallest) LabelFontSize -= 0.5f;
            for (bool first = true; !Fits() && lines.Count > 1; first = false)
            {
                lines.RemoveAt(first ? 0 : lines.Count - 1);
                LabelText = string.Join("\n", lines);
            }
            base.Render(rp);
        }
        finally { (LabelText, LabelFontSize) = (text, size); }
    }
}
