using System;

namespace DSC.Library.Comparing
{
    /// <summary>
    /// Two grids whose voxels lie a tiny fraction of a voxel apart are taken as aligned (FX48). crcrewso, 2026-12-29: a
    /// discrepancy that small is a rounding, not something for the user to resolve; the limit is as high as it can be
    /// without a real shift passing for one.
    /// </summary>
    public static class GridAlignment
    {
        /// <summary>The limit, as a fraction of the finer grid's voxel spacing on each axis.</summary>
        public const double Limit = 0.001;

        /// <summary>
        /// <paramref name="evaluated"/> moved onto <paramref name="reference"/>'s voxels on each axis where every one of its
        /// voxels is within <see cref="Limit"/> of them; itself when nothing moves. The doses are shared, not copied.
        /// </summary>
        public static DoseMatrixOptimal Align(DoseMatrixOptimal reference, DoseMatrixOptimal evaluated)
        {
            ArgumentNullException.ThrowIfNull(reference);
            ArgumentNullException.ThrowIfNull(evaluated);
            var x = Axis(reference.X0, reference.XRes, evaluated.X0, evaluated.XRes, evaluated.DimensionX);
            var y = Axis(reference.Y0, reference.YRes, evaluated.Y0, evaluated.YRes, evaluated.DimensionY);
            var z = Axis(reference.Z0, reference.ZRes, evaluated.Z0, evaluated.ZRes, evaluated.DimensionZ);
            return x == (evaluated.X0, evaluated.XRes) && y == (evaluated.Y0, evaluated.YRes) && z == (evaluated.Z0, evaluated.ZRes)
                ? evaluated
                : evaluated.At(x.Origin, y.Origin, z.Origin, x.Spacing, y.Spacing, z.Spacing);
        }

        /// <summary>The evaluated axis' first voxel and spacing, on the reference's voxels when they are that close.</summary>
        internal static (double Origin, double Spacing) Axis(double reference, double referenceSpacing, double evaluated, double evaluatedSpacing, int count)
        {
            if (!(referenceSpacing > 0) || !(evaluatedSpacing > 0)) return (evaluated, evaluatedSpacing);
            // One spacing a whole number of the other, as 3 mm is of 1 mm; else the evaluated keeps its own.
            double times = evaluatedSpacing >= referenceSpacing
                ? Math.Round(evaluatedSpacing / referenceSpacing) : 1 / Math.Round(referenceSpacing / evaluatedSpacing);
            foreach (double spacing in new[] { referenceSpacing * times, evaluatedSpacing })
            {
                double fine = Math.Min(referenceSpacing, spacing), within = Limit * fine;
                double origin = reference + Math.Round((evaluated - reference) / fine) * fine;
                double last = evaluated + (count - 1) * evaluatedSpacing;
                // The first and last voxels are the farthest off, as the difference grows evenly between them.
                if (Math.Abs(evaluated - origin) < within && Math.Abs(last - (origin + (count - 1) * spacing)) < within) return (origin, spacing);
            }
            return (evaluated, evaluatedSpacing);
        }
    }
}
