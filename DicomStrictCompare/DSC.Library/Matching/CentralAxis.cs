using System;
using System.Buffers;
using System.Linq;
using DSC.Library.Results.DICOM;

namespace DSC.Library.Matching
{
    /// <summary>
    /// Where a beam's central axis enters the dose, for matching by the isocentre's depth (crcrewso, 2026-12-04: "match
    /// based on beam parameters and cax"). Only the voxels along the axis are read.
    /// </summary>
    public static class CentralAxis
    {
        private const double StepMm = 0.5;

        /// <summary>
        /// The isocentre's depth on the central axis, in mm: from where the dose starts, coming from the source, to the
        /// isocentre; negative when the isocentre is above the surface. The surface is the first voxel boundary where the
        /// dose rises above 1% of the axis's maximum, so it is good to about half a voxel. Null when the dose can't be
        /// read, isn't axis-aligned, the patient isn't head first supine (unstated or UNKNOWN is taken as HFS), or the axis holds
        /// no dose.
        /// </summary>
        public static double? IsocentreDepthMm(RTDoseWithPlan dose, RTPlanBeam beam, RTPatientSetup? setup)
        {
            ArgumentNullException.ThrowIfNull(dose);
            ArgumentNullException.ThrowIfNull(beam);
            // A position the plan doesn't state (missing, or "UNKNOWN") is taken as HFS, as BeamFrame does (crcrewso, 2026-11-30).
            if (setup?.PatientPosition is { Length: > 0 } p && !string.Equals(p, "UNKNOWN", StringComparison.OrdinalIgnoreCase) && !setup.IsHeadFirstSupine) return null;
            if (beam.IsocenterPosition is not { Count: 3 } iso || beam.GantryAngle is not { } gantry) return null;
            var orientation = dose.Dose.ImageOrientationPatient;
            if (orientation.Count != 6 || !orientation.Zip(new double[] { 1, 0, 0, 0, 1, 0 }, (a, b) => Math.Abs(a - b) < 1e-3).All(x => x)) return null;

            // From the isocentre toward the source, in DICOM patient axes (x left, y posterior, z superior), HFS: gantry 0
            // is anterior, gantry 90 the patient's left; the couch turns that about the vertical.
            double g = gantry * Math.PI / 180, c = (beam.PatientSupportAngle ?? 0) * Math.PI / 180;
            double ux = Math.Sin(g) * Math.Cos(c), uy = -Math.Cos(g), uz = -Math.Sin(g) * Math.Sin(c);

            double[]? rented = null;
            try
            {
                using var grid = DoseGridReader.Open(dose.Dose.SourcePath, n => rented = ArrayPool<double>.Shared.Rent(n));
                var m = grid.Grid;
                double reach = Math.Sqrt(Sq(m.DimensionX * m.XRes) + Sq(m.DimensionY * m.YRes) + Sq(m.DimensionZ * m.ZRes));
                int samples = (int)Math.Ceiling(2 * reach / StepMm) + 1;
                var doses = new double[samples];
                double max = 0;
                for (int i = 0; i < samples; i++)
                {
                    double s = reach - i * StepMm;
                    double d = At(grid, iso[0] + s * ux, iso[1] + s * uy, iso[2] + s * uz);
                    doses[i] = d;
                    if (d > max) max = d;
                }
                if (max <= 0) return null;
                double threshold = 0.01 * max;
                for (int i = 1; i < samples; i++)
                    if (doses[i] > threshold && doses[i - 1] <= threshold)
                        return Math.Round(reach - (i - 0.5) * StepMm, 1);
                return null;
            }
            catch (Exception ex) when (ex is System.IO.IOException or InvalidOperationException or NotSupportedException or ArgumentException)
            {
                return null;
            }
            finally
            {
                if (rented is not null) ArrayPool<double>.Shared.Return(rented);
            }
        }

        private static double Sq(double v) => v * v;

        /// <summary>The nearest voxel's dose, reading its row if it hasn't been; 0 outside the grid.</summary>
        private static double At(DoseGridReader.PartialDoseGrid grid, double x, double y, double z)
        {
            var m = grid.Grid;
            int ix = (int)Math.Round((x - m.X0) / m.XRes), iy = (int)Math.Round((y - m.Y0) / m.YRes), iz = (int)Math.Round((z - m.Z0) / m.ZRes);
            if (ix < 0 || iy < 0 || iz < 0 || ix >= m.DimensionX || iy >= m.DimensionY || iz >= m.DimensionZ) return 0;
            grid.ReadRows(iz, iz, iy, iy);
            return m.DoseValues[ix + iy * m.DimensionX + iz * m.DimensionX * m.DimensionY];
        }
    }
}
