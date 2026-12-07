using System;
using System.Collections.Generic;
using System.Linq;
using DSC.Library.Resampling;

namespace DSC.Library.Profiles
{
    /// <summary>
    /// The voxels of a dose that one scan-dose pair can read, kept so the pair can be rescored without the file (crcrewso,
    /// 2026-12-07): its line, a depth band for profiles, and the shared central-axis column (<see cref="AxisBlocks"/>).
    /// Same geometry and trilinear arithmetic as the whole grid, so the same numbers; a read outside what was kept throws.
    /// </summary>
    public sealed class DoseLineReading : IDoseGrid
    {
        /// <summary>A box of the grid's voxels, from (<see cref="I0"/>, <see cref="J0"/>, <see cref="K0"/>), x fastest.</summary>
        public sealed class Block
        {
            internal int I0, J0, K0, NI, NJ, NK;
            internal double[] Values = Array.Empty<double>();
            public int Count => Values.Length;

            internal bool TryGet(int i, int j, int k, out double value)
            {
                int a = i - I0, b = j - J0, c = k - K0;
                if (a < 0 || b < 0 || c < 0 || a >= NI || b >= NJ || c >= NK) { value = 0; return false; }
                value = Values[a + NI * (b + NJ * c)];
                return true;
            }
        }

        /// <summary>The depth band kept either side of a profile's line, in mm: the window's depth-shift search reaches 3 mm.</summary>
        public const double DefaultDepthReachMm = 3;

        private readonly Block[] _blocks;
        private Block? _last;

        private DoseLineReading(IDoseGrid grid, Block[] blocks, double depthReachMm)
        {
            DimensionX = grid.DimensionX; DimensionY = grid.DimensionY; DimensionZ = grid.DimensionZ;
            X0 = grid.X0; Y0 = grid.Y0; Z0 = grid.Z0;
            XMax = grid.XMax; YMax = grid.YMax; ZMax = grid.ZMax;
            XRes = grid.XRes; YRes = grid.YRes; ZRes = grid.ZRes;
            _blocks = blocks;
            DepthReachMm = depthReachMm;
        }

        public int DimensionX { get; }
        public int DimensionY { get; }
        public int DimensionZ { get; }
        public double X0 { get; }
        public double Y0 { get; }
        public double Z0 { get; }
        public double XMax { get; }
        public double YMax { get; }
        public double ZMax { get; }
        public double XRes { get; }
        public double YRes { get; }
        public double ZRes { get; }

        /// <summary>How far in depth a profile's line may move and still be read: a depth-shift search no wider than this.</summary>
        public double DepthReachMm { get; }

        /// <summary>The voxels kept, the shared axis column's included.</summary>
        public int VoxelCount => _blocks.Sum(b => b.Count);

        /// <summary>What a pair on <paramref name="scan"/>'s line needs of <paramref name="grid"/>, with the dose's shared
        /// <paramref name="axis"/> column (<see cref="AxisBlocks"/>).</summary>
        public static DoseLineReading For(DoseMatrixOptimal grid, PhantomFrame frame, ScanKey scan, double depthReachMm, IReadOnlyList<Block> axis)
        {
            ArgumentNullException.ThrowIfNull(grid);
            ArgumentNullException.ThrowIfNull(frame);
            ArgumentNullException.ThrowIfNull(scan);
            ArgumentNullException.ThrowIfNull(axis);
            if (!(depthReachMm >= 0) || !double.IsFinite(depthReachMm)) throw new ArgumentOutOfRangeException(nameof(depthReachMm));
            var anchor = DoseLineSampler.PointFor(frame, scan, 0);
            var one = DoseLineSampler.PointFor(frame, scan, 1);
            var direction = (one.X - anchor.X, one.Y - anchor.Y, one.Z - anchor.Z);
            // A depth dose's own shift is along its line, which is kept whole; a profile moves in depth.
            double reach = scan.CurveType == CurveType.Pdd ? 0 : depthReachMm;
            var voxels = new HashSet<(int, int, int)>();
            Cover(grid, (anchor.X, anchor.Y, anchor.Z), direction, reach, frame, voxels);
            return new DoseLineReading(grid, axis.Concat(Blocks(grid, voxels, direction)).ToArray(), depthReachMm);
        }

        /// <summary>The central-axis column across the whole grid, with the 3 × 3 block around it
        /// (<see cref="ProfileComparison.CentralAxisBlock"/>): what a session's depth shift and its dmax dose read.</summary>
        public static IReadOnlyList<Block> AxisBlocks(DoseMatrixOptimal grid, PhantomFrame frame)
        {
            ArgumentNullException.ThrowIfNull(grid);
            ArgumentNullException.ThrowIfNull(frame);
            var axisKey = new ScanKey(CurveType.Pdd);
            var anchor = DoseLineSampler.PointFor(frame, axisKey, 0);
            var one = DoseLineSampler.PointFor(frame, axisKey, 1);
            var down = (one.X - anchor.X, one.Y - anchor.Y, one.Z - anchor.Z);
            var cross = frame.Geometry.DirectionFor(CurveType.Crossplane);
            var inplane = frame.Geometry.DirectionFor(CurveType.Inplane);
            double sx = Math.Abs(grid.XRes), sz = Math.Abs(grid.ZRes);
            var voxels = new HashSet<(int, int, int)>();
            foreach (double i in new[] { -sz, 0, sz })
                foreach (double c in new[] { -sx, 0, sx })
                    Cover(grid, (anchor.X + cross.X * c + inplane.X * i, anchor.Y + cross.Y * c + inplane.Y * i, anchor.Z + cross.Z * c + inplane.Z * i),
                        down, 0, frame, voxels);
            return Blocks(grid, voxels, down);
        }

        public double ValueAt(double x, double y, double z)
        {
            // GridResampler.Trilinear's arithmetic, step for step, so the value is the whole grid's to the last bit.
            GridResampler.Locate((x - X0) / XRes, DimensionX, out int i0, out int i1, out double tx);
            GridResampler.Locate((y - Y0) / YRes, DimensionY, out int j0, out int j1, out double ty);
            GridResampler.Locate((z - Z0) / ZRes, DimensionZ, out int k0, out int k1, out double tz);

            double c00 = GridResampler.Lerp(V(i0, j0, k0, x, y, z), V(i1, j0, k0, x, y, z), tx);
            double c10 = GridResampler.Lerp(V(i0, j1, k0, x, y, z), V(i1, j1, k0, x, y, z), tx);
            double c01 = GridResampler.Lerp(V(i0, j0, k1, x, y, z), V(i1, j0, k1, x, y, z), tx);
            double c11 = GridResampler.Lerp(V(i0, j1, k1, x, y, z), V(i1, j1, k1, x, y, z), tx);

            double c0 = GridResampler.Lerp(c00, c10, ty);
            double c1 = GridResampler.Lerp(c01, c11, ty);
            return GridResampler.Lerp(c0, c1, tz);
        }

        private double V(int i, int j, int k, double x, double y, double z)
        {
            if (_last is { } last && last.TryGet(i, j, k, out double v)) return v;
            foreach (var b in _blocks)
                if (b.TryGet(i, j, k, out v)) { _last = b; return v; }
            throw new InvalidOperationException(FormattableString.Invariant(
                $"the dose was read at ({x:0.0}, {y:0.0}, {z:0.0}) mm, outside the voxels kept for this pair; run again"));
        }

        /// <summary>
        /// Every voxel a trilinear read on the line anchor + t × direction can touch, t across the whole grid, moved up to
        /// <paramref name="reach"/> mm either way in depth; then a voxel more each way, for a line through a cell's corner.
        /// </summary>
        private static void Cover(DoseMatrixOptimal grid, (double X, double Y, double Z) anchor, (double X, double Y, double Z) direction,
            double reach, PhantomFrame frame, HashSet<(int, int, int)> voxels)
        {
            double res = Math.Min(Math.Abs(grid.XRes), Math.Min(Math.Abs(grid.YRes), Math.Abs(grid.ZRes)));
            double h = res / 4;
            if (!Span(grid, anchor, direction, res, out double t0, out double t1)) return;
            var down = frame.Geometry.DirectionFor(CurveType.Pdd);
            int depthSteps = reach > 0 ? (int)Math.Ceiling(reach / h) : 0;
            var touched = new HashSet<(int, int, int)>();
            for (int d = -depthSteps; d <= depthSteps; d++)
            {
                double s = depthSteps == 0 ? 0 : reach * d / depthSteps;
                for (double t = t0; t <= t1 + 1e-9; t += h)
                {
                    double x = anchor.X + direction.X * t + down.X * s, y = anchor.Y + direction.Y * t + down.Y * s, z = anchor.Z + direction.Z * t + down.Z * s;
                    if (!GridLines.Contains(grid, x, y, z)) continue;
                    GridResampler.Locate((x - grid.X0) / grid.XRes, grid.DimensionX, out int i0, out int i1, out _);
                    GridResampler.Locate((y - grid.Y0) / grid.YRes, grid.DimensionY, out int j0, out int j1, out _);
                    GridResampler.Locate((z - grid.Z0) / grid.ZRes, grid.DimensionZ, out int k0, out int k1, out _);
                    foreach (int i in new[] { i0, i1 })
                        foreach (int j in new[] { j0, j1 })
                            foreach (int k in new[] { k0, k1 })
                                touched.Add((i, j, k));
                }
            }
            foreach (var (i, j, k) in touched)
                for (int a = Math.Max(0, i - 1); a <= Math.Min(grid.DimensionX - 1, i + 1); a++)
                    for (int b = Math.Max(0, j - 1); b <= Math.Min(grid.DimensionY - 1, j + 1); b++)
                        for (int c = Math.Max(0, k - 1); c <= Math.Min(grid.DimensionZ - 1, k + 1); c++)
                            voxels.Add((a, b, c));
        }

        /// <summary>The t over which the line is inside the grid, a voxel's length to spare each end; false if it misses.</summary>
        private static bool Span(DoseMatrixOptimal g, (double X, double Y, double Z) a, (double X, double Y, double Z) d, double res,
            out double t0, out double t1)
        {
            t0 = double.NegativeInfinity;
            t1 = double.PositiveInfinity;
            foreach (var (p, v, lo, hi) in new[] { (a.X, d.X, g.X0, g.XMax), (a.Y, d.Y, g.Y0, g.YMax), (a.Z, d.Z, g.Z0, g.ZMax) })
            {
                double min = Math.Min(lo, hi) - res, max = Math.Max(lo, hi) + res;
                if (Math.Abs(v) < 1e-12)
                {
                    if (p < min || p > max) return false;
                    continue;
                }
                double ta = (min - p) / v, tb = (max - p) / v;
                t0 = Math.Max(t0, Math.Min(ta, tb));
                t1 = Math.Min(t1, Math.Max(ta, tb));
            }
            return t0 <= t1;
        }

        /// <summary>The voxels as boxes, cut every 8 voxels along the axis the line runs most along, so a diagonal's
        /// boxes stay small.</summary>
        private static Block[] Blocks(DoseMatrixOptimal grid, HashSet<(int I, int J, int K)> voxels, (double X, double Y, double Z) direction)
        {
            const int chunk = 8;
            double ax = Math.Abs(direction.X), ay = Math.Abs(direction.Y), az = Math.Abs(direction.Z);
            Func<(int I, int J, int K), int> along = ax >= Math.Max(ay, az) - 1e-9 ? v => v.I : ay >= az ? v => v.J : v => v.K;
            int dx = grid.DimensionX, dxy = grid.DimensionX * grid.DimensionY;
            var blocks = new List<Block>();
            foreach (var g in voxels.GroupBy(v => along(v) / chunk).OrderBy(g => g.Key))
            {
                int i0 = g.Min(v => v.I), j0 = g.Min(v => v.J), k0 = g.Min(v => v.K);
                var b = new Block { I0 = i0, J0 = j0, K0 = k0, NI = g.Max(v => v.I) - i0 + 1, NJ = g.Max(v => v.J) - j0 + 1, NK = g.Max(v => v.K) - k0 + 1 };
                b.Values = new double[b.NI * b.NJ * b.NK];
                for (int c = 0; c < b.NK; c++)
                    for (int bb = 0; bb < b.NJ; bb++)
                        for (int a = 0; a < b.NI; a++)
                            b.Values[a + b.NI * (bb + b.NJ * c)] = grid.DoseValues[(i0 + a) + (j0 + bb) * dx + (k0 + c) * dxy];
                blocks.Add(b);
            }
            return blocks.ToArray();
        }
    }
}
