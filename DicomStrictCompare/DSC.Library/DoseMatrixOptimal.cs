using EvilDICOM.Core.Helpers;
using EvilDICOM.RT;

namespace DSC.Library
{
    public class DoseMatrixOptimal : IDoseGrid
    {
        public int DimensionX { get; }
        public int DimensionY { get; }
        public int DimensionZ { get; }

        public readonly double[] DoseValues;
        public double Scaling { get; }
        public double X0 { get; }
        public double Y0 { get; }
        public double Z0 { get; }
        public double XMax { get; }
        public double YMax { get; }
        public double ZMax { get; }
        public double XRes { get; }
        public double YRes { get; }
        public double ZRes { get; }
        public DoseValue MaxPointDose { get; }
        public int Length { get; }
        public int Count { get; }

        public DoseMatrixOptimal(EvilDICOM.RT.RTDose doseMatrix)
        {
            if (doseMatrix == null)
                throw new ArgumentNullException(nameof(doseMatrix));
            DimensionX = doseMatrix.DimensionX;
            DimensionY = doseMatrix.DimensionY;
            DimensionZ = doseMatrix.DimensionZ;
            DoseValues = doseMatrix.DoseValues.ToArray();
            Scaling = doseMatrix.Scaling;
            X0 = doseMatrix.X0;
            Y0 = doseMatrix.Y0;
            Z0 = doseMatrix.Z0;
            XMax = doseMatrix.XMax;
            YMax = doseMatrix.YMax;
            ZMax = doseMatrix.ZMax;
            XRes = doseMatrix.XRes;
            YRes = doseMatrix.YRes;
            ZRes = doseMatrix.ZRes;
            Length = DoseValues.Length;
            Count = Length;
            MaxPointDose = doseMatrix.MaxPointDose;
        }

        /// <summary>
        /// Builds a dose grid directly from values, mainly for tests. Values are ordered x fastest, then y,
        /// then z, as in RT Dose. Positions are those of the voxel centres.
        /// </summary>
        public DoseMatrixOptimal(int dimX, int dimY, int dimZ, double x0, double y0, double z0,
            double xRes, double yRes, double zRes, double[] doseValues)
        {
            if (doseValues == null)
                throw new ArgumentNullException(nameof(doseValues));
            if (doseValues.Length != dimX * dimY * dimZ)
                throw new ArgumentException("doseValues length must equal dimX * dimY * dimZ", nameof(doseValues));
            DimensionX = dimX;
            DimensionY = dimY;
            DimensionZ = dimZ;
            DoseValues = (double[])doseValues.Clone();
            Scaling = 1.0;
            X0 = x0;
            Y0 = y0;
            Z0 = z0;
            XRes = xRes;
            YRes = yRes;
            ZRes = zRes;
            XMax = x0 + (dimX - 1) * xRes;
            YMax = y0 + (dimY - 1) * yRes;
            ZMax = z0 + (dimZ - 1) * zRes;
            Length = DoseValues.Length;
            Count = Length;
            int maxIndex = Array.IndexOf(DoseValues, DoseValues.Max());
            int mx = maxIndex % dimX;
            int my = (maxIndex / dimX) % dimY;
            int mz = maxIndex / (dimX * dimY);
            MaxPointDose = new DoseValue(x0 + mx * xRes, y0 + my * yRes, z0 + mz * zRes, DoseValues[maxIndex]);
        }

        /// <summary>
        /// Takes <paramref name="ownedValues"/> without copying it, for <see cref="Results.DICOM.DoseGridReader"/>:
        /// a 1 mm grid is 0.8 GB, and a second copy is what made comparisons run out of memory.
        /// </summary>
        internal DoseMatrixOptimal(int dimX, int dimY, int dimZ, double x0, double y0, double z0,
            double xRes, double yRes, double zRes, double scaling, double[] ownedValues, DoseValue maxPointDose,
            AxisMaxima? axisMaxima = null)
        {
            _axisMaxima = axisMaxima;
            DimensionX = dimX;
            DimensionY = dimY;
            DimensionZ = dimZ;
            DoseValues = ownedValues ?? throw new ArgumentNullException(nameof(ownedValues));
            Scaling = scaling;
            X0 = x0;
            Y0 = y0;
            Z0 = z0;
            XRes = xRes;
            YRes = yRes;
            ZRes = zRes;
            XMax = x0 + (dimX - 1) * xRes;
            YMax = y0 + (dimY - 1) * yRes;
            ZMax = z0 + (dimZ - 1) * zRes;
            Length = DoseValues.Length;
            Count = Length;
            MaxPointDose = maxPointDose;
        }

        private AxisMaxima? _axisMaxima;

        double IDoseGrid.ValueAt(double x, double y, double z) => Resampling.GridResampler.ValueAt(this, x, y, z);

        /// <summary>
        /// This grid's values times <paramref name="factor"/>, as a new grid that takes over the same array (DM3's MU
        /// scaling, applied as a pair is read). This grid must not be used afterwards; its array now holds the scaled values.
        /// </summary>
        public DoseMatrixOptimal ScaledInPlace(double factor)
        {
            if (!(factor > 0) || !double.IsFinite(factor)) throw new ArgumentOutOfRangeException(nameof(factor));
            for (int i = 0; i < DoseValues.Length; i++) DoseValues[i] *= factor;
            var max = new DoseValue(MaxPointDose.X, MaxPointDose.Y, MaxPointDose.Z, MaxPointDose.Dose * factor);
            return new DoseMatrixOptimal(DimensionX, DimensionY, DimensionZ, X0, Y0, Z0, XRes, YRes, ZRes, Scaling * factor, DoseValues, max);
        }

        /// <summary>These doses with the voxels at another place, sharing the same array (<see cref="Comparing.GridAlignment"/>).</summary>
        internal DoseMatrixOptimal At(double x0, double y0, double z0, double xRes, double yRes, double zRes)
        {
            var max = new DoseValue(x0 + Math.Round((MaxPointDose.X - X0) / XRes) * xRes, y0 + Math.Round((MaxPointDose.Y - Y0) / YRes) * yRes,
                z0 + Math.Round((MaxPointDose.Z - Z0) / ZRes) * zRes, MaxPointDose.Dose);
            return new DoseMatrixOptimal(DimensionX, DimensionY, DimensionZ, x0, y0, z0, xRes, yRes, zRes, Scaling, DoseValues, max, _axisMaxima);
        }

        /// <summary>
        /// The per-axis maxima the threshold box is read from: filled while reading by
        /// <see cref="Results.DICOM.DoseGridReader"/>, otherwise computed once on first use. A grid's values must
        /// not change after it is built; nothing in this solution changes them.
        /// </summary>
        public AxisMaxima AxisMaxima => LazyInitializer.EnsureInitialized(ref _axisMaxima, () => AxisMaxima.Of(this))!;

        public bool IsInBounds(Vector3 pt)
        {
            // `is null` and not `null == pt`: Vector3 overloads ==, and that overload dereferences
            // the null operand, so the guard itself threw NullReferenceException for every valid
            // point. `is null` compiles to a reference comparison and does not call the operator.
            if (pt is null)
                throw new ArgumentNullException(nameof(pt));
            return pt.X >= X0 && pt.X <= XMax && pt.Y >= Y0 && pt.Y <= YMax && pt.Z >= Z0 && pt.Z <= ZMax;
        }

        public DoseValue GetPointDose(double x, double y, double z)
        {
            //From method at http://en.wikipedia.org/wiki/Trilinear_interpolation
            //A point a rounding past the last voxel is the last voxel's: there is no next one to interpolate with (FX45).
            int xSteps = (int)((x - X0) / XRes);
            bool interpX = (x - X0) / XRes % 1 != 0.0 && xSteps != DimensionX - 1; // Interpolate X?
            double lowX = X0 + xSteps * XRes;
            double highX = X0 + (xSteps + 1) * XRes;
            int ySteps = (int)((y - Y0) / YRes);
            bool interpY = (y - Y0) / YRes % 1 != 0 && ySteps != DimensionY - 1; // Interpolate Y?
            double lowY = Y0 + ySteps * YRes;
            double highY = Y0 + (ySteps + 1) * YRes;
            int zSteps = (int)((z - Z0) / ZRes);
            bool interpZ = (z - Z0) / ZRes % 1 != 0 && zSteps != DimensionZ - 1; // Interpolate Z?
            double lowZ = Z0 + zSteps * ZRes;
            double highZ = Z0 + (zSteps + 1) * ZRes;

            double xd = interpX ? (x - lowX) / (highX - lowX) : 0;
            double yd = interpY ? (y - lowY) / (highY - lowY) : 0;
            double zd = interpZ ? (z - lowZ) / (highZ - lowZ) : 0;

            double c00 = interpX
                ? GetDiscretePointDose(xSteps, ySteps, zSteps) * (1 - xd) +
                  GetDiscretePointDose(xSteps + 1, ySteps, zSteps) * xd
                : GetDiscretePointDose(xSteps, ySteps, zSteps);
            double c10 = interpY
                ? interpX
                    ? GetDiscretePointDose(xSteps, ySteps + 1, zSteps) * (1 - xd) +
                      GetDiscretePointDose(xSteps + 1, ySteps + 1, zSteps) * xd
                    : GetDiscretePointDose(xSteps, ySteps + 1, zSteps)
                : 0;
            double c01 = interpZ
                ? interpX
                    ? GetDiscretePointDose(xSteps, ySteps, zSteps + 1) * (1 - xd) +
                      GetDiscretePointDose(xSteps + 1, ySteps, zSteps + 1) * xd
                    : GetDiscretePointDose(xSteps, ySteps, zSteps + 1)
                : 0;
            double c11 = interpY && interpZ
                ? interpX
                    ? GetDiscretePointDose(xSteps, ySteps + 1, zSteps + 1) * (1 - xd) +
                      GetDiscretePointDose(xSteps + 1, ySteps + 1, zSteps + 1) * xd
                    : GetDiscretePointDose(xSteps, ySteps + 1, zSteps + 1)
                : 0;

            double c0 = interpY ? c00 * (1 - yd) + c10 * yd : c00;
            double c1 = interpY ? c01 * (1 - yd) + c11 * yd : c01;

            double c = interpZ ? c0 * (1 - zd) + c1 * zd : c0;
            return new DoseValue(x, y, z, c);

            double GetDiscretePointDose(int xStepsGDPD, int yStepsGDPD, int zStepsGDPD)
            {
                return DoseValues[LatticeXYZToIndexLocal(xStepsGDPD, yStepsGDPD, zStepsGDPD, DimensionX, DimensionY)];
            }

            int LatticeXYZToIndexLocal(int xLTI, int yLTI, int zLTI, int dimXLTI, int dimYLTI)
            {
                return xLTI + yLTI * dimXLTI + zLTI * dimXLTI * dimYLTI;
            }

        }

        public DoseValue GetPointDose(Vector3 pt)
        {
            if (pt is null)   // see IsInBounds: Vector3's == overload throws on a null operand
                throw new ArgumentNullException(nameof(pt));
            return GetPointDose(pt.X, pt.Y, pt.Z);
        }



        /// <summary>
        /// Converts X,Y,Z coordinates in a 3D pixel lattice to a 1D index
        /// </summary>
        /// <param name="x">the x coordinate of the pixel</param>
        /// <param name="y">the y coordinate of the pixel</param>
        /// <param name="z">the z coordinate of the pixel</param>
        /// <param name="dimX">the width of the lattice in the X direction</param>
        /// <param name="dimY">the height of the lattice in the Y direction</param>
        /// <returns>the index of the pixel in the 3D lattice</returns>
        public static int LatticeXYZToIndex(int x, int y, int z, int dimX, int dimY)
        {
            return x + y * dimX + z * dimX * dimY;
        }

        public bool CompareDimensions(in DoseMatrixOptimal y)
        {
            if (y == null && this == null)
                return true;
            if (y == null)
                return false;
            if (DoseValues.Length != y.DoseValues.Length)
                return false;
            if (Scaling != y.Scaling)
                return false;
            if (DimensionX != y.DimensionX)
                return false;
            if (DimensionY != y.DimensionY)
                return false;
            if (DimensionZ != y.DimensionZ)
                return false;
            if (X0 != y.X0 || Y0 != y.Y0 || Z0 != y.Z0)
                return false;
            if (XMax != y.XMax || YMax != y.YMax || ZMax != y.ZMax)
                return false;
            if (XRes != y.XRes || YRes != y.YRes || ZRes != y.ZRes)
                return false;
            return true;
        }
    }
}
