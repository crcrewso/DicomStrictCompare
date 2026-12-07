namespace DSC.Library
{
    /// <summary>
    /// A dose grid as the scan comparisons read it: its geometry and a trilinear value anywhere inside. A whole RT Dose
    /// (<see cref="DoseMatrixOptimal"/>), or the voxels one scan-dose pair needs (<see cref="Profiles.DoseLineReading"/>).
    /// </summary>
    public interface IDoseGrid
    {
        int DimensionX { get; }
        int DimensionY { get; }
        int DimensionZ { get; }
        double X0 { get; }
        double Y0 { get; }
        double Z0 { get; }
        double XMax { get; }
        double YMax { get; }
        double ZMax { get; }
        double XRes { get; }
        double YRes { get; }
        double ZRes { get; }

        /// <summary>The trilinear value at a point, as <see cref="Resampling.GridResampler.ValueAt"/> reads it.</summary>
        double ValueAt(double x, double y, double z);
    }
}
