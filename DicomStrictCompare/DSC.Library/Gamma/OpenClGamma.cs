using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using DSC.Library.Comparing;
using DSC.Library.Resampling;
using Silk.NET.OpenCL;

namespace DSC.Library.Gamma
{
    /// <summary>A gamma for every reference voxel in single precision, NaN where not analyzed, with the comparison's counts.</summary>
    public sealed record GammaMapValues(float[] Gamma, int Analyzed, int Failed, int Rechecked);

    /// <summary>
    /// Gamma on a graphics card, for the 3D viewer (crcrewso, 2026-12-24) and comparison runs: the search of <see cref="GammaShell"/>, the same
    /// shells and steps, in single precision. A point that lands within rounding of gamma 1, or that a sample
    /// on the evaluated grid's very edge would lower, is computed again by <see cref="GammaShell"/> in double, so passes and
    /// failures are the comparison's.
    /// <para>
    /// The doses stay on the card between calls, by the key the caller gives them, up to <see cref="Limit"/> bytes; the
    /// one used longest ago goes first. Work is sent in short pieces, so the card keeps drawing the screen and Windows'
    /// two-second limit on one piece is never near.
    /// </para>
    /// </summary>
    public sealed unsafe class OpenClGamma : IDisposable
    {
        public const long DefaultLimit = 1L << 30;

        private const string Source = """
            // One work item per reference point still searching. Positions are in evaluation cells: a whole cell (int) and
            // the rest (float), so a point far into the grid is as exact as one at its corner.
            #define EDGE 1e-5f

            // The least dose difference anything within radius (mm) of the point can have. Interpolated doses lie between the corners
            // of the cells the ball touches, and change no faster than those corners' steepest differences.
            float nearest(__global const float* e, float dose, float radius, int cx, int cy, int cz, float px, float py, float pz,
                          int ex, int ey, int ez, float4 perCell, float* steepest)
            {
                float4 span = radius / perCell + 2 * EDGE;
                int x0 = clamp(cx + (int)floor(px - span.x), 0, ex - 2), x1 = clamp(cx + (int)floor(px + span.x), 0, ex - 2) + 1;
                int y0 = clamp(cy + (int)floor(py - span.y), 0, ey - 2), y1 = clamp(cy + (int)floor(py + span.y), 0, ey - 2) + 1;
                int z0 = clamp(cz + (int)floor(pz - span.z), 0, ez - 2), z1 = clamp(cz + (int)floor(pz + span.z), 0, ez - 2) + 1;
                long sy = ex, sz = (long)ex * ey;
                float least = INFINITY, greatest = -INFINITY, gx = 0, gy = 0, gz = 0;
                for (int z = z0; z <= z1; z++)
                    for (int y = y0; y <= y1; y++)
                    {
                        __global const float* line = e + y * sy + z * sz;
                        float before = line[x0];
                        for (int x = x0; x <= x1; x++)
                        {
                            float v = line[x];
                            least = fmin(least, v); greatest = fmax(greatest, v);
                            gx = fmax(gx, fabs(v - before)); before = v;
                            if (y < y1) gy = fmax(gy, fabs(line[x + sy] - v));
                            if (z < z1) gz = fmax(gz, fabs(line[x + sz] - v));
                        }
                    }
                float steep = length((float3)(gx / perCell.x, gy / perCell.y, gz / perCell.z));   // dose per mm
                *steepest = steep;
                // The centre itself, when it is inside the grid; outside it only the range counts.
                float away = fmax(0.0f, fmax(least - dose, dose - greatest));
                if (cx >= 0 && cy >= 0 && cz >= 0 && cx < ex - 1 && cy < ey - 1 && cz < ez - 1)
                {
                    __global const float* g = e + cx + cy * sy + cz * sz;
                    float2 near = mix(vload2(0, g), vload2(0, g + sy), py), far = mix(vload2(0, g + sz), vload2(0, g + sz + sy), py);
                    float2 v = mix(near, far, pz);
                    float centre = fabs(mix(v.x, v.y, px) - dose);
                    away = fmax(away, centre - steep * radius * 1.0001f - 4e-7f * greatest);
                }
                return away;
            }

            // One point's shells s0 to s1, for every criterion still open there (a bit each in open). They share the distance, so
            // they look at the same places: the least difference on a shell serves them all. criteria: 1 / the dose criterion
            // (per dose, or per the point's own when y is set), local, and the gamma below which the point is done (0: none).
            // A sample within rounding of the grid's edge may be in or out: it is left out, and a point it would lower is marked in edge.
            __kernel void search(__global const float* r, __global const float* e, __global const int* voxel, __global const int* active,
                                 __global const int* cell, __global const float* rest, __global const float4* offsets,
                                 __global const int* start, __global const float* radius, __global const int* groups, __global const float2* group,
                                 __global const float4* criteria, __global float* best, __global uchar* open, __global uchar* alive,
                                 int first, int count, int s0, int s1, int n, int nx, int ny, int ex, int ey, int ez,
                                 float4 perCell, float reach, float cap, __global uchar* edge)
            {
                int gid = (int)get_global_id(0);
                if (gid >= count) return;
                gid += first;
                int slot = active[gid], a = voxel[slot], ix = a % nx, iy = (a / nx) % ny, iz = a / (nx * ny);
                int cx = cell[ix], cy = cell[nx + iy], cz = cell[nx + ny + iz];
                float4 centre = (float4)(rest[ix], rest[nx + iy], rest[nx + ny + iz], 0);
                float4 low = (float4)(-cx, -cy, -cz, 0), high = (float4)(ex - 1 - cx, ey - 1 - cy, ez - 1 - cz, 0);
                int sy = ex, sz = ex * ey;
                float dose = r[a], b[8], scale[8], most = 0;
                uint left = open[slot], unsure = 0;
                for (int c = 0; c < n; c++)
                {
                    scale[c] = criteria[c].y > 0 ? criteria[c].x / dose : criteria[c].x;
                    b[c] = s0 == 0 ? INFINITY : best[slot * n + c];
                    if (left >> c & 1) most = fmax(most, b[c]);
                }
                int bounded = s0 > 0 && !isinf(most);
                float steep = 0;
                if (bounded)
                {
                    float away = nearest(e, dose, fmin(most, cap) * reach, cx, cy, cz, centre.x, centre.y, centre.z, ex, ey, ez, perCell, &steep), d = radius[s0];
                    for (int c = 0; c < n; c++)
                    {
                        float q = away * scale[c];
                        if (sqrt(q * q + d * d) * 0.99999f >= fmin(b[c], cap)) left &= ~(1u << c);   // no shell to come can lower it
                    }
                }
                for (int s = s0; s < s1 && left; s++)
                {
                    float least = INFINITY, leastAtEdge = INFINITY, d = radius[s], wanted = bounded ? 0 : INFINITY;   // only a difference below this lowers a gamma
                    if (bounded) for (int c = 0; c < n; c++) if (left >> c & 1) wanted = fmax(wanted, sqrt(fmax(0.0f, b[c] * b[c] - d * d)) / scale[c] * 1.00001f);
                    int p = start[s];
                    for (int g = groups[s]; g < groups[s + 1]; g++)
                    {
                        int end = p + (int)group[g].x;
                        for (int lead = 1; p < end; p++, lead = 0)
                        {
                            float4 at = centre + offsets[p];
                            if (any(isless(at.xyz, low.xyz - EDGE)) || any(isgreater(at.xyz, high.xyz + EDGE))) continue;
                            int x = clamp(cx + (int)floor(at.x), 0, ex - 2), y = clamp(cy + (int)floor(at.y), 0, ey - 2), z = clamp(cz + (int)floor(at.z), 0, ez - 2);
                            float tx = clamp(at.x - (float)(x - cx), 0.0f, 1.0f), ty = clamp(at.y - (float)(y - cy), 0.0f, 1.0f), tz = clamp(at.z - (float)(z - cz), 0.0f, 1.0f);
                            __global const float* corner = e + x + y * sy + z * sz;
                            float2 near = mix(vload2(0, corner), vload2(0, corner + sy), ty), far = mix(vload2(0, corner + sz), vload2(0, corner + sz + sy), ty);
                            float2 v = mix(near, far, tz);
                            float dv = mix(v.x, v.y, tx), difference = fabs(dv - dose);
                            if (any(isless(at.xyz, low.xyz + EDGE)) || any(isgreater(at.xyz, high.xyz - EDGE))) leastAtEdge = fmin(leastAtEdge, difference);
                            else least = fmin(least, difference);
                            if (lead && bounded && difference - steep * group[g].y - 1e-6f * (dose + dv) > fmin(wanted, least)) { p = end; break; }
                        }
                    }
                    for (int c = 0; c < n; c++)
                    {
                        if (!(left >> c & 1)) continue;
                        float q = least * scale[c];
                        b[c] = fmin(b[c], sqrt(q * q + d * d));
                        float at = leastAtEdge * scale[c];
                        if (sqrt(at * at + d * d) < (isinf(b[c]) ? b[c] : fmin(b[c], cap))) unsure |= 1u << c;
                        if (b[c] <= d || b[c] < criteria[c].z) left &= ~(1u << c);
                    }
                }
                for (int c = 0; c < n; c++) best[slot * n + c] = b[c];
                open[slot] = (uchar)left;
                edge[slot] |= (uchar)unsure;
                alive[gid] = (uchar)(left != 0);
            }
            """;

        private sealed record Kept(nint Buffer, long Bytes, double Maximum) { public long Used; }

        private readonly CL _cl = CL.GetApi();
        private readonly nint _device, _context, _queue, _program, _kernel;
        private readonly object _gate = new();
        private readonly long _maxAllocation;
        private readonly Dictionary<string, Kept> _kept = new(StringComparer.Ordinal);
        private readonly List<(nint Buffer, long Bytes)> _spare = new();   // finished with, for the next call: a new buffer costs the driver a wipe
        private readonly Dictionary<nint, long> _size = new();
        private int[] _voxel = [], _active = [];
        private byte[] _open = [], _flags = [], _unsure = [];
        private float[] _piece = [];
        private const int Piece = 1 << 22;   // values converted or read back at a time
        private long _clock;
        private bool _disposed;

        public string DeviceName { get; } = "";

        /// <summary>The most the kept doses may take on the card; never more than a quarter of its memory.</summary>
        public long Limit { get; }

        public long KeptBytes { get { lock (_gate) return _kept.Values.Sum(k => k.Bytes); } }
        public int KeptDoses { get { lock (_gate) return _kept.Count; } }

        /// <summary>Card memory held for reuse: kept doses and spare buffers, together never over <see cref="Limit"/>.</summary>
        public long HeldBytes { get { lock (_gate) return Held; } }
        private long Held => _kept.Values.Sum(k => k.Bytes) + _spare.Sum(b => b.Bytes);

        /// <summary>Keeps the working arrays between calls: for a run of many pairs, not for a window left open.</summary>
        public bool KeepArrays { get; init; }

        /// <summary>Forgets kept doses no later call will ask for; their buffers serve the next ones.</summary>
        public void Drop(params string[] keys)
        {
            lock (_gate) foreach (string key in keys) if (_kept.Remove(key, out var k)) GiveBack(k.Buffer);
        }

        /// <summary>Doses sent to the card so far: a call that finds both of its doses kept adds none.</summary>
        public int Uploads { get; private set; }

        /// <summary>The longest single piece of work so far, in milliseconds.</summary>
        public double LongestPiece { get; private set; }


        /// <summary>The first graphics card OpenCL offers, or null with the reason: the caller then uses the CPU.</summary>
        public static OpenClGamma? TryCreate(out string reason, long limit = DefaultLimit, bool keepArrays = false)
        {
            try { var g = new OpenClGamma(limit) { KeepArrays = keepArrays }; reason = g.DeviceName; return g; }
            catch (Exception ex) { reason = ex is System.IO.FileNotFoundException ? "no OpenCL on this computer" : ex.Message; return null; }
        }

        public OpenClGamma(long limit = DefaultLimit)
        {
            uint count;
            if (_cl.GetPlatformIDs(0, null, &count) != 0 || count == 0) throw new ComparerUnavailableException("No OpenCL platform.");
            var platforms = new nint[count];
            fixed (nint* p = platforms) Check(_cl.GetPlatformIDs(count, p, null), "GetPlatformIDs");
            // As OpenClComparer: the maker's own platform before Microsoft's OpenCLOn12. Windows' software adapter, which
            // that layer offers where there is no card (a virtual machine, Windows Sandbox), is slower than the CPU's own gamma.
            foreach (var platform in platforms.OrderBy(p => PlatformName(p).Contains("OpenCLOn12", StringComparison.OrdinalIgnoreCase) ? 1 : 0))
            {
                uint n;
                if (_cl.GetDeviceIDs(platform, DeviceType.Gpu, 0, null, &n) != 0 || n == 0) continue;
                var devices = new nint[n];
                fixed (nint* d = devices) Check(_cl.GetDeviceIDs(platform, DeviceType.Gpu, n, d, null), "GetDeviceIDs");
                _device = devices.FirstOrDefault(d => !Text(d, DeviceInfo.Name).Contains("Basic Render", StringComparison.OrdinalIgnoreCase));
                if (_device != 0) break;
            }
            if (_device == 0) throw new ComparerUnavailableException("No OpenCL graphics card.");
            DeviceName = Text(_device, (DeviceInfo)0x4038);   // CL_DEVICE_BOARD_NAME_AMD, "AMD Radeon ..." where NAME is "gfx1201"
            if (DeviceName.Length == 0) DeviceName = Text(_device, DeviceInfo.Name);
            ulong largest, memory;
            Check(_cl.GetDeviceInfo(_device, DeviceInfo.MaxMemAllocSize, (nuint)sizeof(ulong), &largest, null), "GetDeviceInfo");
            Check(_cl.GetDeviceInfo(_device, DeviceInfo.GlobalMemSize, (nuint)sizeof(ulong), &memory, null), "GetDeviceInfo");
            _maxAllocation = (long)Math.Min(largest, long.MaxValue / 4);
            Limit = Math.Min(limit, (long)Math.Min(memory / 4, long.MaxValue / 4));

            try
            {
                int err;
                nint dev = _device;
                _context = _cl.CreateContext(null, 1, &dev, null, null, &err); Check(err, "CreateContext");
                _queue = _cl.CreateCommandQueue(_context, _device, CommandQueueProperties.None, &err); Check(err, "CreateCommandQueue");
                _program = _cl.CreateProgramWithSource(_context, 1, new[] { Source }, null, &err); Check(err, "CreateProgramWithSource");
                if (_cl.BuildProgram(_program, 1, &dev, "", null, null) != 0)
                {
                    nuint size;
                    _cl.GetProgramBuildInfo(_program, _device, ProgramBuildInfo.BuildLog, 0, null, &size);
                    var log = new byte[(int)size];
                    fixed (byte* l = log) _cl.GetProgramBuildInfo(_program, _device, ProgramBuildInfo.BuildLog, size, l, null);
                    throw new ComparerUnavailableException($"OpenCL build failed on {DeviceName}: {Encoding.UTF8.GetString(log).Trim('\0', '\n', ' ')}");
                }
                _kernel = _cl.CreateKernel(_program, "search", &err); Check(err, "CreateKernel");
            }
            catch { Release(); throw; }
        }

        /// <summary>
        /// Every reference voxel's gamma, or null for what only <see cref="GammaShell"/> does: a grid with a single plane, no
        /// maximum gamma, a random subset, doses that aren't finite, a local gamma over zero dose, or a grid the card can't hold.
        /// </summary>
        /// <param name="referenceKey">Names the dose for keeping it on the card; the caller changes it when the values change. Null keeps nothing.</param>
        public GammaMapValues? Compute(DoseMatrixOptimal reference, string? referenceKey, DoseMatrixOptimal evaluation, string? evaluationKey,
            GammaOptions options, CancellationToken cancellation = default) =>
            ComputeMany(reference, referenceKey, evaluation, evaluationKey, new[] { options }, true, cancellation)?[0].Values;

        /// <summary>One criterion's counts and largest gamma, and every voxel's gamma when asked for.</summary>
        public sealed record Outcome(int Analyzed, int Failed, int NotReached, int Rechecked, GammaMapValues? Values, double Most = double.NaN, double Normalization = 0, double Cutoff = 0, int Outside = 0);

        /// <summary>Several criteria on one pair; those that share a distance, an interpolation and a cap share a search. Null as for <see cref="Compute"/>.</summary>
        public Outcome[]? ComputeMany(DoseMatrixOptimal reference, string? referenceKey, DoseMatrixOptimal evaluation, string? evaluationKey,
            IReadOnlyList<GammaOptions> options, bool values, CancellationToken cancellation = default)
        {
            foreach (var o in options) o.Validate();
            int n = reference.DoseValues.Length;
            if (evaluation.DimensionX < 2 || evaluation.DimensionY < 2 || evaluation.DimensionZ < 2 || n == 0
                || options.Any(o => double.IsPositiveInfinity(o.MaxGamma) || o.RandomSubset is not null || o.ExcludeNanReference)
                || Math.Max(n, evaluation.DoseValues.LongLength) * sizeof(float) > _maxAllocation) return null;
            var results = new Outcome[options.Count];
            lock (_gate)
            {
                ObjectDisposedException.ThrowIf(_disposed, this);
                foreach (var set in Enumerable.Range(0, options.Count).GroupBy(i => (options[i].DistanceToAgreementMm, options[i].InterpFraction, options[i].MaxGamma)))
                foreach (int[] some in set.Chunk(8))
                {
                    var loose = new List<nint>();
                    try
                    {
                        var r = Volume(reference, referenceKey, evaluationKey, loose);
                        var e = Volume(evaluation, evaluationKey, referenceKey, loose);
                        if (!double.IsFinite(r.Maximum) || !double.IsFinite(e.Maximum)) return null;
                        var found = Search(reference, r, evaluation, e.Buffer, some.Select(i => options[i]).ToArray(), values, loose, cancellation);
                        if (found is null) return null;
                        for (int k = 0; k < some.Length; k++) results[some[k]] = found[k];
                    }
                    catch (InvalidOperationException) { Forget(); throw; }   // after a failure the card's contents are unknown
                    finally
                    {
                        foreach (var b in loose) GiveBack(b);
                        if (!KeepArrays) { _voxel = _active = []; _open = _flags = _unsure = []; _piece = []; }
                    }
                }
            }
            return results;
        }

        private Outcome[]? Search(DoseMatrixOptimal reference, Kept r, DoseMatrixOptimal evaluation, nint e, GammaOptions[] options, bool keepValues,
            List<nint> loose, CancellationToken cancellation)
        {
            double[] dose = reference.DoseValues;
            int n = dose.Length, nx = reference.DimensionX, ny = reference.DimensionY, nz = reference.DimensionZ, many = options.Length;
            var norm = options.Select(o => o.GlobalNormalization ?? r.Maximum).ToArray();
            if (norm.Any(v => !(v > 0))) return null;
            var cutoff = options.Select((o, c) => o.LowDoseThresholdPercent / 100 * norm[c]).ToArray();
            double lowest = cutoff.Min(), distance = options[0].DistanceToAgreementMm, maxGamma = options[0].MaxGamma;
            if (lowest <= 0 && options.Any(o => o.LocalGamma) && dose.Any(v => v == 0)) return null;

            // The points any criterion looks at, chosen in double as GammaShell chooses them, a plane at a time.
            int plane = nx * ny;
            var before = new int[nz + 1];
            Parallel.For(0, nz, Comparing.CpuTopology.Loop(), z => { int k = 0; foreach (double v in dose.AsSpan(z * plane, plane)) if (v >= lowest) k++; before[z + 1] = k; });
            for (int z = 0; z < nz; z++) before[z + 1] += before[z];
            int count = before[nz], analyzed = count;
            var gammas = options.Select(_ => keepValues ? new float[n] : null).ToArray();
            foreach (var g in gammas) if (g is not null) Array.Fill(g, float.NaN);
            Outcome[] None() => gammas.Select(g => new Outcome(0, 0, 0, 0, g is null ? null : new GammaMapValues(g, 0, 0, 0))).ToArray();
            if (count == 0) return None();
            if ((long)count * many * sizeof(float) > _maxAllocation) return null;
            int[] voxel = AtLeast(ref _voxel, count);
            byte[] open = AtLeast(ref _open, count);
            Parallel.For(0, nz, Comparing.CpuTopology.Loop(), z =>
            {
                int k = before[z];
                for (int i = z * plane; i < (z + 1) * plane; i++)
                {
                    if (!(dose[i] >= lowest)) continue;
                    int m = 0;
                    for (int c = 0; c < many; c++) if (dose[i] >= cutoff[c]) m |= 1 << c;
                    voxel[k] = i; open[k++] = (byte)m;
                }
            });

            // Points farther outside the evaluated grid than a search step: the comparison says how many, as GammaShell does.
            double[][] refAxes = Axes(reference), evalAxes = Axes(evaluation);
            var outside = OutsideCounts(refAxes, evalAxes, voxel.AsSpan(0, count), open, many, nx, ny, distance / options[0].InterpFraction);

            // The same radii and steps as GammaShell, every shell's points in one list, in evaluation cells.
            var (minimum, farthest) = GammaShell.GridDistanceBounds(refAxes, evalAxes.Select(a => a[0] <= a[^1] ? a : a.Reverse().ToArray()).ToArray());
            var schedule = GammaShell.SearchSchedule(minimum, Math.Min(distance * maxGamma, farthest), distance, options[0]);
            double[] step = { evaluation.XRes, evaluation.YRes, evaluation.ZRes };
            if (step.Any(s => s == 0 || !double.IsFinite(s))) return null;
            if (schedule.Count == 0) return None();   // the grids are too far apart to meet
            var start = new int[schedule.Count + 1];
            var radius = new float[schedule.Count];
            var offsets = new List<float>();
            var groups = new int[schedule.Count + 1];
            var group = new List<float>();
            for (int s = 0; s < schedule.Count; s++)
            {
                double[][] shell = ShellCoordinates.Calculate(schedule[s].Distance, 3, schedule[s].Step);   // z, y, x
                var (order, parts) = ShellPatches.Of(shell);
                foreach (var (size, across) in parts) { group.Add(size); group.Add((float)(across * 1.0001)); }
                groups[s + 1] = group.Count / 2;
                foreach (int p in order)
                {
                    offsets.Add((float)(shell[2][p] / step[0])); offsets.Add((float)(shell[1][p] / step[1])); offsets.Add((float)(shell[0][p] / step[2]));
                    offsets.Add(0);
                }
                start[s + 1] = offsets.Count / 4;
                radius[s] = (float)(schedule[s].Distance / distance);
            }

            var cell = new int[nx + ny + nz];
            var rest = new float[cell.Length];
            for (int d = 0, at = 0; d < 3; d++)
            {
                double[] axis = refAxes[2 - d], eval = evalAxes[2 - d];
                foreach (double c in axis)
                {
                    double position = (c - eval[0]) / step[d], whole = Math.Floor(position);
                    if (Math.Abs(whole) > 1e8) return null;
                    cell[at] = (int)whole; rest[at++] = (float)(position - whole);
                }
            }

            // Single precision can move a gamma by a few parts in ten million of the dose over the dose criterion. What lies
            // that near 1 is decided in double.
            var band = options.Select(o => (float)Math.Max(1e-4, 4e-6 / (o.DoseDifferencePercent / 100))).ToArray();
            var criteria = new float[many * 4];
            for (int c = 0; c < many; c++)
            {
                criteria[4 * c] = (float)(1 / (options[c].DoseDifferencePercent / 100 * (options[c].LocalGamma ? 1 : norm[c])));
                criteria[4 * c + 1] = options[c].LocalGamma ? 1 : 0;
                criteria[4 * c + 2] = options[c].SkipOncePassed ? 1 + band[c] : 0;   // near 1 it stops too, and is decided in double
            }
            nint best = Empty(loose, (long)count * many * sizeof(float)), alive = Empty(loose, count);
            nint list = Empty(loose, (long)count * sizeof(int)), state = Empty(loose, count), edge = Empty(loose, count);
            byte[] unsure = AtLeast(ref _unsure, count);   // a bit per criterion: a sample on the grid's edge matters there
            Array.Clear(unsure, 0, count);
            nint points = Empty(loose, (long)count * sizeof(int));
            Write(points, voxel, count);
            Write(state, open, count);
            Write(edge, unsure, count);
            nint[] buffers = { r.Buffer, e, points, list, Buffer(loose, cell), Buffer(loose, rest), Buffer(loose, offsets.ToArray()), Buffer(loose, start),
                Buffer(loose, radius), Buffer(loose, groups), Buffer(loose, group.ToArray()), Buffer(loose, criteria), best, state, alive };
            for (uint a = 0; a < buffers.Length; a++) { nint b = buffers[a]; Check(_cl.SetKernelArg(_kernel, a, (nuint)sizeof(nint), &b), "SetKernelArg"); }
            foreach (var (index, value) in new[] { (19u, many), (20u, nx), (21u, ny), (22u, evaluation.DimensionX), (23u, evaluation.DimensionY), (24u, evaluation.DimensionZ) }) Argument(index, value);
            var perCell = stackalloc float[4] { (float)Math.Abs(step[0]), (float)Math.Abs(step[1]), (float)Math.Abs(step[2]), 0 };
            float reach = (float)distance, limit = (float)maxGamma, cap = limit;   // limit: its address is taken, so no lambda can use it
            Check(_cl.SetKernelArg(_kernel, 25, 4 * sizeof(float), perCell), "SetKernelArg");
            Check(_cl.SetKernelArg(_kernel, 26, sizeof(float), &reach), "SetKernelArg");
            Check(_cl.SetKernelArg(_kernel, 27, sizeof(float), &limit), "SetKernelArg");
            Check(_cl.SetKernelArg(_kernel, 28, (nuint)sizeof(nint), &edge), "SetKernelArg");

            // Several shells at a time over the points still searching: points that are done leave the list between stages.
            int[] active = AtLeast(ref _active, count);
            for (int k = 0; k < count; k++) active[k] = k;
            byte[] flags = AtLeast(ref _flags, count);
            for (int s0 = 0; s0 < schedule.Count && count > 0;)
            {
                int s1 = s0 + 1;
                while (s1 < schedule.Count && start[s1] - start[s0] < Math.Max(512, start[s0])) s1++;
                Write(list, active, count);
                Argument(17, s0); Argument(18, s1);
                long each = start[s1] - start[s0], samples = 200_000_000;   // samples per piece, then what takes about 40 ms
                for (int first = 0; first < count;)
                {
                    cancellation.ThrowIfCancellationRequested();
                    int take = (int)Math.Min(count - first, Math.Max(1024, samples / each));
                    Argument(15, first); Argument(16, take);
                    nuint global = (nuint)((take + 63) / 64 * 64), local64 = 64;
                    var clock = Stopwatch.StartNew();
                    Check(_cl.EnqueueNdrangeKernel(_queue, _kernel, 1, null, &global, &local64, 0, null, null), "EnqueueNdrangeKernel");
                    Check(_cl.Finish(_queue), "Finish");
                    double ms = clock.Elapsed.TotalMilliseconds;
                    LongestPiece = Math.Max(LongestPiece, ms);
                    samples = Math.Max(10_000_000, (long)(samples * Math.Clamp(40 / ms, 0.1, 2)));
                    first += take;
                }
                fixed (byte* f = flags) Check(_cl.EnqueueReadBuffer(_queue, alive, true, 0, (nuint)count, f, 0, null, null), "EnqueueReadBuffer");
                int left = 0;
                for (int i = 0; i < count; i++) if (flags[i] != 0) active[left++] = active[i];
                count = left;
                s0 = s1;
            }
            fixed (byte* u = unsure) Check(_cl.EnqueueReadBuffer(_queue, edge, true, 0, (nuint)analyzed, u, 0, null, null), "EnqueueReadBuffer");

            // The values come back a piece at a time, every criterion's together.
            int[] found = new int[many], failed = new int[many], unreached = new int[many];
            var highest = new double[many];
            Array.Fill(highest, double.NaN);
            var near = options.Select(_ => new System.Collections.Concurrent.ConcurrentBag<int>()).ToArray();
            float[] values = AtLeast(ref _piece, Piece);
            var gate = new object();
            for (int first = 0, most = Piece / many; first < analyzed; first += most)
            {
                int from = first, to = Math.Min(analyzed, first + most);
                fixed (float* v = values)
                    Check(_cl.EnqueueReadBuffer(_queue, best, true, (nuint)((long)from * many * sizeof(float)), (nuint)((long)(to - from) * many * sizeof(float)), v, 0, null, null), "EnqueueReadBuffer");
                for (int c = 0; c < many; c++)
                {
                    int col = c;
                    float[]? gamma = gammas[c];
                    Parallel.ForEach(System.Collections.Concurrent.Partitioner.Create(from, to), Comparing.CpuTopology.Loop(), range =>
                    {
                        int f = 0, bad = 0, none = 0;
                        float top = float.NaN;
                        for (int k = range.Item1; k < range.Item2; k++)
                        {
                            if ((open[k] >> col & 1) == 0) continue;
                            float g = values[(k - from) * many + col];
                            if (Math.Abs(g - 1) <= band[col] || (unsure[k] >> col & 1) != 0) { near[col].Add(voxel[k]); continue; }
                            if (float.IsPositiveInfinity(g)) { none++; continue; }   // no evaluation point in reach
                            if (gamma is not null) gamma[voxel[k]] = Math.Min(g, cap);
                            f++;
                            if (!(g <= top)) top = g;
                            if (g > 1) bad++;
                        }
                        Interlocked.Add(ref found[col], f); Interlocked.Add(ref failed[col], bad); Interlocked.Add(ref unreached[col], none);
                        if (f > 0) lock (gate) if (!(top <= highest[col])) highest[col] = Math.Min(top, maxGamma);
                    });
                }
            }

            var outcomes = new Outcome[many];
            for (int c = 0; c < many; c++)
            {
                float[]? gamma = gammas[c];
                int[] close = near[c].ToArray();
                if (close.Length > 0)
                {
                    double[] exact = GammaShell.At(reference, evaluation, options[c] with { GlobalNormalization = norm[c] }, close, cancellation);
                    for (int k = 0; k < close.Length; k++)
                    {
                        if (gamma is not null) gamma[close[k]] = (float)exact[k];
                        if (double.IsNaN(exact[k])) { unreached[c]++; continue; }
                        found[c]++;
                        if (!(exact[k] <= highest[c])) highest[c] = exact[k];
                        if (exact[k] > 1) failed[c]++;
                    }
                }
                outcomes[c] = new Outcome(found[c], failed[c], unreached[c], close.Length, gamma is null ? null : new GammaMapValues(gamma, found[c], failed[c], close.Length), highest[c], norm[c], cutoff[c], outside[c]);
            }
            return outcomes;
        }

        private static int[] OutsideCounts(double[][] reference, double[][] evaluation, ReadOnlySpan<int> voxel, byte[] open, int many, int nx, int ny, double allowed)
        {
            var off = new double[3][];   // squared, along each axis
            for (int d = 0; d < 3; d++)
            {
                double low = evaluation[d].Min(), high = evaluation[d].Max();
                off[d] = reference[d].Select(c => c - Math.Clamp(c, low, high)).Select(o => o * o).ToArray();
            }
            var counts = new int[many];
            if (off.All(a => a.All(o => o == 0))) return counts;
            for (int k = 0; k < voxel.Length; k++)
            {
                int i = voxel[k];
                if (!(Math.Sqrt(off[0][i / (nx * ny)] + off[1][i / nx % ny] + off[2][i % nx]) > allowed)) continue;
                for (int c = 0; c < many; c++) counts[c] += open[k] >> c & 1;
            }
            return counts;
        }

        private static double[][] Axes(DoseMatrixOptimal g) =>
            new[] { GridLines.Nodes(g, GridAxis.Z), GridLines.Nodes(g, GridAxis.Y), GridLines.Nodes(g, GridAxis.X) };

        /// <summary>A dose on the card: the kept one, or sent now and kept when it fits, never dropping <paramref name="other"/>, the pair's other dose.</summary>
        private Kept Volume(DoseMatrixOptimal dose, string? key, string? other, List<nint> loose)
        {
            if (key is not null && _kept.TryGetValue(key, out var kept)) { kept.Used = ++_clock; return kept; }
            double[] from = dose.DoseValues;
            long bytes = from.LongLength * sizeof(float);
            bool keep = key is not null && bytes <= Limit;
            if (keep) MakeRoom(bytes, other);
            nint buffer;
            try { buffer = Empty(null, bytes, exact: keep); }
            catch (InvalidOperationException) { MakeRoom(long.MaxValue / 2, other); buffer = Empty(null, bytes, exact: keep); }   // the card is full: drop the others
            keep &= Held + _size[buffer] <= Limit;
            double maximum = 0;
            try
            {
                float[] values = AtLeast(ref _piece, Piece);
                var gate = new object();
                for (int first = 0; first < from.Length; first += Piece)
                {
                    int at = first, many = Math.Min(Piece, from.Length - first);
                    Parallel.ForEach(System.Collections.Concurrent.Partitioner.Create(0, many), Comparing.CpuTopology.Loop(), range =>
                    {
                        double most = 0;
                        for (int i = range.Item1; i < range.Item2; i++)
                        {
                            double d = from[at + i];
                            float v = values[i] = (float)d;
                            if (!float.IsFinite(v)) most = double.PositiveInfinity; else if (d > most) most = d;
                        }
                        lock (gate) maximum = Math.Max(maximum, most);
                    });
                    fixed (float* v = values) Check(_cl.EnqueueWriteBuffer(_queue, buffer, true, (nuint)((long)at * sizeof(float)), (nuint)((long)many * sizeof(float)), v, 0, null, null), "EnqueueWriteBuffer");
                }
            }
            catch { loose.Add(buffer); throw; }
            var volume = new Kept(buffer, _size[buffer], maximum) { Used = ++_clock };
            if (keep) _kept[key!] = volume; else loose.Add(buffer);
            Uploads++;
            return volume;
        }

        private static T[] AtLeast<T>(ref T[] kept, int length) => kept.Length >= length ? kept : kept = GC.AllocateUninitializedArray<T>(length);

        // Spare buffers go first, then the kept doses used longest ago.
        private void MakeRoom(long bytes, string? other)
        {
            if (_spare.Any(b => b.Bytes == bytes)) return;   // Volume takes that one
            while (_spare.Count > 0 && Held + bytes > Limit) { Release(_spare[0].Buffer); _spare.RemoveAt(0); }
            foreach (var (key, k) in _kept.Where(k => k.Key != other).OrderBy(k => k.Value.Used).ToArray())
            {
                if (Held + bytes <= Limit) return;
                Release(k.Buffer);
                _kept.Remove(key);
            }
        }

        private void Forget()
        {
            foreach (var k in _kept.Values) Release(k.Buffer);
            foreach (var b in _spare) Release(b.Buffer);
            _kept.Clear();
            _spare.Clear();
        }

        private void Release(nint buffer) { _size.Remove(buffer); _cl.ReleaseMemObject(buffer); }

        private void GiveBack(nint buffer)
        {
            long bytes = _size[buffer];
            if (Held + bytes <= Limit) _spare.Add((buffer, bytes)); else Release(buffer);
        }

        // A spare buffer near the size, or of exactly it for a dose that may be kept, else a new one.
        private nint Empty(List<nint>? owner, long bytes, bool exact = false)
        {
            bytes = Math.Max(1, bytes);
            nint b = 0;
            int best = -1;
            for (int i = 0; i < _spare.Count; i++) if (_spare[i].Bytes >= bytes && _spare[i].Bytes <= (exact ? bytes : 2 * bytes + 65536) && (best < 0 || _spare[i].Bytes < _spare[best].Bytes)) best = i;
            if (best >= 0) { b = _spare[best].Buffer; _spare.RemoveAt(best); }
            else
            {
                int err;
                b = _cl.CreateBuffer(_context, MemFlags.ReadWrite, (nuint)bytes, null, &err);
                if (err != 0 && _spare.Count > 0)   // the card is full: without the spare ones
                {
                    foreach (var spare in _spare) Release(spare.Buffer);
                    _spare.Clear();
                    b = _cl.CreateBuffer(_context, MemFlags.ReadWrite, (nuint)bytes, null, &err);
                }
                Check(err, "CreateBuffer");
                _size[b] = bytes;
            }
            owner?.Add(b);
            return b;
        }

        private nint Buffer<T>(List<nint> owner, T[] data) where T : unmanaged
        {
            nint b = Empty(owner, data.LongLength * sizeof(T));
            Write(b, data, data.Length);
            return b;
        }

        private void Write<T>(nint buffer, T[] data, int count) where T : unmanaged
        {
            fixed (T* d = data) Check(_cl.EnqueueWriteBuffer(_queue, buffer, true, 0, (nuint)((long)count * sizeof(T)), d, 0, null, null), "EnqueueWriteBuffer");
        }

        private void Argument(uint index, int value) => Check(_cl.SetKernelArg(_kernel, index, sizeof(int), &value), "SetKernelArg");

        private string Text(nint device, DeviceInfo what)
        {
            nuint size;
            if (_cl.GetDeviceInfo(device, what, 0, null, &size) != 0 || size == 0) return "";
            var text = new byte[(int)size];
            fixed (byte* t = text) _cl.GetDeviceInfo(device, what, size, t, null);
            return Encoding.UTF8.GetString(text).TrimEnd('\0');
        }

        private string PlatformName(nint platform)
        {
            nuint size;
            _cl.GetPlatformInfo(platform, PlatformInfo.Name, 0, null, &size);
            var text = new byte[(int)size];
            fixed (byte* t = text) _cl.GetPlatformInfo(platform, PlatformInfo.Name, size, t, null);
            return Encoding.UTF8.GetString(text).TrimEnd('\0');
        }

        private static void Check(int err, string what)
        {
            if (err != 0) throw new InvalidOperationException($"OpenCL {what} failed: {err}");
        }

        public void Dispose()
        {
            lock (_gate)
            {
                if (_disposed) return;
                _disposed = true;
                Forget();
                Release();
            }
        }

        private void Release()
        {
            if (_kernel != 0) _cl.ReleaseKernel(_kernel);
            if (_program != 0) _cl.ReleaseProgram(_program);
            if (_queue != 0) _cl.ReleaseCommandQueue(_queue);
            if (_context != 0) _cl.ReleaseContext(_context);
            _cl.Dispose();
        }
    }
}
