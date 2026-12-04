using System;
using System.Collections.Generic;
using System.Linq;


namespace DSC.Library.Comparing
{
    /// <summary>
    /// crcrewso's original comparison, kept as written: one thread, every sample point. The reference every other
    /// <see cref="DoseComparer"/> is tested against (formerly <c>X86Mathematics</c>).
    /// </summary>
    public class HandWrittenComparer : DoseComparer
    {
        public HandWrittenComparer()
        {

        }

        /// <summary>
        /// Local comparison: the dose-difference criterion is a fraction of the reference dose at each point.
        /// </summary>
        public override SingleComparison CompareLocal(in DoseMatrixOptimal source, in DoseMatrixOptimal target, Dta dta)
        {
            return Compare(source, target, dta, global: false, source.MaxPointDose.Dose, System.Threading.CancellationToken.None);
        }

        /// <summary>
        /// Global comparison: the dose-difference criterion is a fraction of the global reference dose.
        /// </summary>
        public override SingleComparison CompareGlobal(in DoseMatrixOptimal source, in DoseMatrixOptimal target, Dta dta)
        {
            return Compare(source, target, dta, global: true, source.MaxPointDose.Dose, System.Threading.CancellationToken.None);
        }

        /// <inheritdoc />
        public override SingleComparison CompareLocal(in DoseMatrixOptimal source, in DoseMatrixOptimal target, Dta dta, System.Threading.CancellationToken cancellation)
        {
            return Compare(source, target, dta, global: false, source.MaxPointDose.Dose, cancellation);
        }

        /// <inheritdoc />
        public override SingleComparison CompareGlobal(in DoseMatrixOptimal source, in DoseMatrixOptimal target, Dta dta, System.Threading.CancellationToken cancellation)
        {
            return Compare(source, target, dta, global: true, source.MaxPointDose.Dose, cancellation);
        }

        /// <summary>
        /// Compares source and target point by point over the region where both grids overlap, sampled on the
        /// coarser of the two grids.
        ///
        /// A point is evaluated only if the source (reference) dose is at or above dta.Threshold of the source
        /// maximum. The target dose plays no part in that decision, so a target that falls far below the
        /// reference is counted as a failure rather than skipped.
        ///
        /// A point passes the dose test if |target - source| is within the allowed difference:
        /// global: dta.Tolerance x the global reference dose; local: dta.Tolerance x the reference dose at the point.
        ///
        /// If the dose test fails and dta.UseMM is true with dta.Distance > 0, the fast distance-to-agreement
        /// test is applied: the point passes if the target dose lies between the lowest and highest source dose
        /// found dta.Distance mm away along +-x, +-y and +-z. Neighbours outside the compared region are
        /// ignored. This is deliberately not a full spherical search (that belongs to a future gamma function).
        ///
        /// If dta.UseMM is false, the dose test alone decides pass or fail and dta.Distance is ignored. Distances
        /// in voxels are not supported yet.
        /// </summary>
        /// <inheritdoc />
        public override SingleComparison CompareLocal(in DoseMatrixOptimal source, in DoseMatrixOptimal target, Dta dta, double referenceMaximum, System.Threading.CancellationToken cancellation)
        {
            return Compare(source, target, dta, global: false, referenceMaximum, cancellation);
        }

        /// <inheritdoc />
        public override SingleComparison CompareGlobal(in DoseMatrixOptimal source, in DoseMatrixOptimal target, Dta dta, double referenceMaximum, System.Threading.CancellationToken cancellation)
        {
            return Compare(source, target, dta, global: true, referenceMaximum, cancellation);
        }

        // maxSource: the dose the threshold and the global tolerance are fractions of (ReferenceMaximum); the
        // source's volume maximum unless a caller chooses otherwise.
        private static SingleComparison Compare(in DoseMatrixOptimal source, in DoseMatrixOptimal target, Dta dta, bool global, double maxSource, System.Threading.CancellationToken cancellation)
        {
            if (source == null) throw new ArgumentNullException(nameof(source));
            if (target == null) throw new ArgumentNullException(nameof(target));
            if (dta == null) throw new ArgumentNullException(nameof(dta));
            cancellation.ThrowIfCancellationRequested();

            double xMin = Math.Max(source.X0, target.X0);
            double xMax = Math.Min(source.XMax, target.XMax);
            double xRes = Math.Max(source.XRes, target.XRes);
            double yMin = Math.Max(source.Y0, target.Y0);
            double yMax = Math.Min(source.YMax, target.YMax);
            double yRes = Math.Max(source.YRes, target.YRes);
            double zMin = Math.Max(source.Z0, target.Z0);
            double zMax = Math.Min(source.ZMax, target.ZMax);
            double zRes = Math.Max(source.ZRes, target.ZRes);

            if (dta.TrimWidth > 0)
            {
                xMin += dta.TrimWidth * xRes;
                xMax -= dta.TrimWidth * xRes;
                yMin += dta.TrimWidth * yRes;
                yMax -= dta.TrimWidth * yRes;
                zMin += dta.TrimWidth * zRes;
                zMax -= dta.TrimWidth * zRes;
            }

            // Integer step counts, so floating point accumulation cannot drop or add a plane.
            int nx = StepCount(xMin, xMax, xRes);
            int ny = StepCount(yMin, yMax, yRes);
            int nz = StepCount(zMin, zMax, zRes);

            var region = new Region(xMin, xMax, yMin, yMax, zMin, zMax);

            int voxelsRead = 0;
            int compared = 0;
            int failed = 0;
            var neighbouringDoses = new List<double>(6);

            for (int i = 0; i < nx; i++)
            {
                // Once per x plane: about 200 checks over a 2.6 s comparison on the reference grids, so a
                // cancel is honoured within tens of milliseconds at a cost too small to measure.
                cancellation.ThrowIfCancellationRequested();
                double x = xMin + i * xRes;
                for (int j = 0; j < ny; j++)
                {
                    double y = yMin + j * yRes;
                    for (int k = 0; k < nz; k++)
                    {
                        double z = zMin + k * zRes;
                        voxelsRead++;
                        switch (EvaluatePoint(source, target, dta, global, maxSource, region, x, y, z, neighbouringDoses))
                        {
                            case PointResult.Passed: compared++; break;
                            case PointResult.Failed: compared++; failed++; break;
                        }
                    }
                }
            }
            System.Diagnostics.Debug.WriteLine((global ? "Global" : "Local") + " failed: " + failed + " of " + compared);
            return new SingleComparison(dta, voxelsRead, compared, failed);
        }

        /// <summary>
        /// Compares source and target only at the given points (mm, DICOM patient coordinates), with exactly
        /// the same rules as the whole-grid comparison. Use it to compare like for like with another
        /// system's point set (for example the points a Sun Nuclear analysis evaluated), or along a line.
        ///
        /// Points outside the region where both grids overlap are counted in TotalCount but not evaluated.
        /// DTA neighbours are limited to the same overlap region. TrimWidth is not applied: the point list
        /// defines what is compared.
        /// </summary>
        public static SingleComparison CompareAtPoints(in DoseMatrixOptimal source, in DoseMatrixOptimal target, Dta dta,
            IEnumerable<(double X, double Y, double Z)> points)
        {
            if (source == null) throw new ArgumentNullException(nameof(source));
            if (target == null) throw new ArgumentNullException(nameof(target));
            if (dta == null) throw new ArgumentNullException(nameof(dta));
            if (points == null) throw new ArgumentNullException(nameof(points));

            var region = new Region(
                Math.Max(source.X0, target.X0), Math.Min(source.XMax, target.XMax),
                Math.Max(source.Y0, target.Y0), Math.Min(source.YMax, target.YMax),
                Math.Max(source.Z0, target.Z0), Math.Min(source.ZMax, target.ZMax));

            int count = 0, compared = 0, failed = 0;
            var neighbouringDoses = new List<double>(6);
            foreach (var (x, y, z) in points)
            {
                count++;
                if (!region.Contains(x, y, z)) { continue; }
                switch (EvaluatePoint(source, target, dta, dta.Global, source.MaxPointDose.Dose, region, x, y, z, neighbouringDoses))
                {
                    case PointResult.Passed: compared++; break;
                    case PointResult.Failed: compared++; failed++; break;
                }
            }
            return new SingleComparison(dta, count, compared, failed);
        }

        private enum PointResult { BelowThreshold, Passed, Failed }

        private readonly struct Region
        {
            public readonly double XMin, XMax, YMin, YMax, ZMin, ZMax;
            public Region(double xMin, double xMax, double yMin, double yMax, double zMin, double zMax)
            {
                XMin = xMin; XMax = xMax; YMin = yMin; YMax = yMax; ZMin = zMin; ZMax = zMax;
            }
            public bool Contains(double x, double y, double z) =>
                x >= XMin && x <= XMax && y >= YMin && y <= YMax && z >= ZMin && z <= ZMax;
        }

        /// <summary>
        /// The comparison rules for one point (see Compare). neighbouringDoses is scratch space, reused to avoid
        /// allocating per point.
        /// </summary>
        private static PointResult EvaluatePoint(DoseMatrixOptimal source, DoseMatrixOptimal target, Dta dta, bool global, double maxSource,
            in Region region, double x, double y, double z, List<double> neighbouringDoses)
        {
            double sourcei = source.GetPointDose(x, y, z).Dose;
            if (sourcei < maxSource * dta.Threshold) { return PointResult.BelowThreshold; }

            double targeti = target.GetPointDose(x, y, z).Dose;
            double allowed = global ? maxSource * dta.Tolerance : dta.Tolerance * sourcei;
            if (Math.Abs(targeti - sourcei) <= allowed) { return PointResult.Passed; }

            if (!(dta.UseMM && dta.Distance > 0)) { return PointResult.Failed; }

            neighbouringDoses.Clear();
            double d = dta.Distance;
            if (x - d >= region.XMin) { neighbouringDoses.Add(source.GetPointDose(x - d, y, z).Dose); }
            if (x + d <= region.XMax) { neighbouringDoses.Add(source.GetPointDose(x + d, y, z).Dose); }
            if (y - d >= region.YMin) { neighbouringDoses.Add(source.GetPointDose(x, y - d, z).Dose); }
            if (y + d <= region.YMax) { neighbouringDoses.Add(source.GetPointDose(x, y + d, z).Dose); }
            if (z - d >= region.ZMin) { neighbouringDoses.Add(source.GetPointDose(x, y, z - d).Dose); }
            if (z + d <= region.ZMax) { neighbouringDoses.Add(source.GetPointDose(x, y, z + d).Dose); }

            if (neighbouringDoses.Count == 0 || targeti < neighbouringDoses.Min() || targeti > neighbouringDoses.Max())
            {
                return PointResult.Failed;
            }
            return PointResult.Passed;
        }

        /// <summary>
        /// Number of sample positions from min to max inclusive, at the given spacing.
        /// </summary>
        private static int StepCount(double min, double max, double res)
        {
            if (max < min || res <= 0) { return 0; }
            return (int)Math.Floor((max - min) / res + 1e-6) + 1;
        }
    }

}
