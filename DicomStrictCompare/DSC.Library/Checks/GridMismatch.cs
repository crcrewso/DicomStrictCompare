using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using DSC.Library.Results.DICOM;

namespace DSC.Library.Checks
{
    /// <summary>How two dose grids differ, worst first. Only <see cref="Resolution"/> at or past
    /// <see cref="GridMismatch.SignificantRatio"/> is significant; the rest are described, not flagged.</summary>
    public enum GridMismatchLevel
    {
        None,
        /// <summary>Same spacing, voxel centres coincide; origin or size differ.</summary>
        Extent,
        /// <summary>Same spacing, but the voxel centres are offset (or the orientations differ).</summary>
        Misaligned,
        /// <summary>The spacing differs on at least one axis.</summary>
        Resolution,
    }

    /// <summary>
    /// The two grids of a pair compared from their headers (spacing, origin, size, orientation), in mm. A pair is
    /// compared on the coarser grid, so a large spacing ratio changes what its numbers mean (crcrewso, 2026-11-29:
    /// ratio 1.5 is significant; extent differences get text only).
    /// </summary>
    public sealed record GridMismatch(GridMismatchLevel Level, double SpacingRatio, string Description)
    {
        /// <summary>Each grid's own part of the difference, for hover text; <see cref="Detail"/> where it is one statement.</summary>
        public string? Reference { get; init; }
        public string? Evaluated { get; init; }
        public string? Detail { get; init; }

        /// <summary>The worst-axis spacing ratio, coarser over finer, at which a pair is flagged.</summary>
        public const double SignificantRatio = 1.5;

        public const double ToleranceMm = 1e-3;

        public static GridMismatch Same { get; } = new(GridMismatchLevel.None, 1, "same");

        public bool Significant => Level == GridMismatchLevel.Resolution && SpacingRatio >= SignificantRatio - 1e-9;

        public static GridMismatch Of(RTDoseResult source, RTDoseResult target)
        {
            if (source is null) throw new ArgumentNullException(nameof(source));
            if (target is null) throw new ArgumentNullException(nameof(target));
            return Of(GridGeometry.Of(source), GridGeometry.Of(target));
        }

        public static GridMismatch Of(GridGeometry s, GridGeometry t)
        {
            if (s is null) throw new ArgumentNullException(nameof(s));
            if (t is null) throw new ArgumentNullException(nameof(t));
            if (s.Spacing.Any(v => v is null) || t.Spacing.Any(v => v is null))
                return new GridMismatch(GridMismatchLevel.None, 1, "spacing not stated");

            double ratio = 1;
            for (int a = 0; a < 3; a++)
            {
                double x = s.Spacing[a]!.Value, y = t.Spacing[a]!.Value;
                if (x > 0 && y > 0) ratio = Math.Max(ratio, Math.Max(x, y) / Math.Min(x, y));
            }
            if (Enumerable.Range(0, 3).Any(a => Math.Abs(s.Spacing[a]!.Value - t.Spacing[a]!.Value) > ToleranceMm))
            {
                string text = $"{s.SpacingText} vs {t.SpacingText} ({Num(ratio, "0.##")}x), compared on the coarser grid";
                return new GridMismatch(GridMismatchLevel.Resolution, ratio, text) { Reference = s.SpacingText, Evaluated = t.SpacingText };
            }

            if (!s.SameOrientation(t))
                return new GridMismatch(GridMismatchLevel.Misaligned, 1, $"both {s.SpacingText}, orientation differs") { Detail = $"Both are {s.SpacingText}, but the axes point in different directions." };

            var offsets = new List<string>();
            var extents = new List<string>();
            List<string> here = new(), there = new();
            for (int a = 0; a < 3; a++)
            {
                double spacing = s.Spacing[a]!.Value;
                double d = t.Origin[a] - s.Origin[a];
                double off = spacing > 0 ? d - Math.Round(d / spacing) * spacing : d;
                double tolerance = Math.Max(ToleranceMm, Comparing.GridAlignment.Limit * spacing);   // less than this, the comparison ignores
                if (Math.Abs(off) > tolerance) offsets.Add($"{Axis[a]} {Num(off, "0.###")} mm");
                if (Math.Abs(d) > tolerance || s.Count[a] != t.Count[a])
                {
                    string from = $"{Num(s.Origin[a], "0.##")} to {Num(s.End(a), "0.##")}", to = $"{Num(t.Origin[a], "0.##")} to {Num(t.End(a), "0.##")}";
                    extents.Add($"{Axis[a]} {from} vs {to} mm");
                    here.Add($"{Axis[a]} {from}");
                    there.Add($"{Axis[a]} {to}");
                }
            }
            if (offsets.Count > 0)
                return new GridMismatch(GridMismatchLevel.Misaligned, 1, $"both {s.SpacingText}, voxel centres offset by {string.Join(", ", offsets)}")
                    { Detail = $"Both are {s.SpacingText}. The evaluated dose's points sit {string.Join(", ", offsets)} from the reference's." };
            if (extents.Count > 0)
                return new GridMismatch(GridMismatchLevel.Extent, 1, $"both {s.SpacingText}, extent {string.Join(", ", extents)}")
                    { Reference = string.Join(", ", here) + " mm", Evaluated = string.Join(", ", there) + " mm" };
            return Same;
        }

        private static readonly string[] Axis = { "x", "y", "z" };

        internal static string Num(double v, string format) => v.ToString(format, CultureInfo.InvariantCulture);
    }

    /// <summary>A dose grid's geometry from its header, in mm: x along columns, y along rows, z along frames.</summary>
    public sealed record GridGeometry(double?[] Spacing, double[] Origin, int[] Count, double[] Orientation)
    {
        public static GridGeometry Of(RTDoseResult dose)
        {
            if (dose is null) throw new ArgumentNullException(nameof(dose));
            var d = DoseDescription.Of(dose);
            var ipp = dose.ImagePositionPatient;
            var frames = dose.GridFrameOffsetVector;
            double x0 = ipp.Count > 0 ? ipp[0] : 0, y0 = ipp.Count > 1 ? ipp[1] : 0, z = ipp.Count > 2 ? ipp[2] : 0;
            // Relative offsets start at 0 (what Eclipse writes); an absolute vector starts at the first frame's z.
            if (frames.Count > 0 && Math.Abs(frames[0]) > GridMismatch.ToleranceMm && Math.Abs(frames[0] - z) > GridMismatch.ToleranceMm)
                z += frames[0];
            var iop = dose.ImageOrientationPatient;
            return new GridGeometry(
                new[] { d.ColumnSpacingMm, d.RowSpacingMm, d.FrameSpacingMm },
                new[] { x0, y0, z },
                new[] { (int)(dose.Columns ?? 0), (int)(dose.Rows ?? 0), dose.NumberOfFrames ?? Math.Max(1, frames.Count) },
                iop.Count == 6 ? iop.ToArray() : new double[] { 1, 0, 0, 0, 1, 0 });
        }

        public double End(int axis) => Origin[axis] + (Count[axis] - 1) * (Spacing[axis] ?? 0);

        public bool SameOrientation(GridGeometry other) =>
            Orientation.Zip(other.Orientation, (a, b) => Math.Abs(a - b) <= 1e-4).All(x => x);

        /// <summary>"1 x 1 x 3 mm", in x, y and z order.</summary>
        public string SpacingText =>
            string.Join(" x ", Spacing.Select(v => v is { } s ? GridMismatch.Num(s, "0.###") : "?")) + " mm";
    }
}
