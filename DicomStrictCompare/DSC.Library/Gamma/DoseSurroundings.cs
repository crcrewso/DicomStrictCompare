using System;

namespace DSC.Library.Gamma
{
    /// <summary>
    /// What the evaluated dose can do within a distance of a point, from the grid values alone: interpolated doses lie
    /// between the corners of the cells they are in, and change no faster than the steepest difference along those cells' edges.
    /// </summary>
    internal sealed class DoseSurroundings
    {
        private readonly double[] _first = new double[3], _step = new double[3], _v;
        private readonly int[] _n = new int[3];

        /// <param name="axes">z, y, x: ascending and evenly spaced, at least two values each.</param>
        internal DoseSurroundings(double[][] axes, double[] values)
        {
            _v = values;
            for (int d = 0; d < 3; d++) (_first[d], _step[d], _n[d]) = (axes[d][0], axes[d][1] - axes[d][0], axes[d].Length);
        }

        /// <summary>The least difference from <paramref name="dose"/> anywhere within <paramref name="radius"/>, and the steepest change per mm.</summary>
        internal (double Least, double Steepest) Around(ReadOnlySpan<double> centre, double radius, double dose)
        {
            Span<int> lo = stackalloc int[3], hi = stackalloc int[3];
            for (int d = 0; d < 3; d++)
            {
                double at = (centre[d] - _first[d]) / _step[d], reach = radius / _step[d] + 1e-6;
                lo[d] = (int)Math.Clamp(Math.Floor(at - reach), 0, _n[d] - 2);
                hi[d] = (int)Math.Clamp(Math.Floor(at + reach), 0, _n[d] - 2) + 1;
            }
            int sy = _n[2], sz = _n[1] * _n[2];
            double least = double.PositiveInfinity, greatest = double.NegativeInfinity, gx = 0, gy = 0, gz = 0;
            for (int z = lo[0]; z <= hi[0]; z++)
                for (int y = lo[1]; y <= hi[1]; y++)
                {
                    int row = z * sz + y * sy;
                    double before = _v[row + lo[2]];
                    for (int i = row + lo[2]; i <= row + hi[2]; i++)
                    {
                        double v = _v[i];
                        if (v < least) least = v;
                        if (v > greatest) greatest = v;
                        double x = Math.Abs(v - before); before = v;
                        if (x > gx) gx = x;
                        if (y < hi[1]) { double c = Math.Abs(_v[i + sy] - v); if (c > gy) gy = c; }
                        if (z < hi[0]) { double c = Math.Abs(_v[i + sz] - v); if (c > gz) gz = c; }
                    }
                }
            gx /= _step[2]; gy /= _step[1]; gz /= _step[0];
            return (Math.Max(0, Math.Max(least - dose, dose - greatest)), Math.Sqrt(gx * gx + gy * gy + gz * gz) * (1 + 1e-9));
        }
    }
}
