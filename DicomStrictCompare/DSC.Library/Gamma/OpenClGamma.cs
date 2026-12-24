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
    /// The 3D viewer's gamma on a graphics card (crcrewso, 2026-12-24): the search of <see cref="GammaShell"/>, the same
    /// shells and steps, in single precision. A point that lands within rounding of gamma 1 is computed again by
    /// <see cref="GammaShell"/> in double, so passes and failures are the comparison's.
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

            __kernel void search(__global const float* r, __global const float* e, __global const int* active,
                                 __global const int* cell, __global const float* rest, __global const float4* offsets,
                                 __global const int* start, __global const float* radius,
                                 __global float* best, __global uchar* alive,
                                 int first, int count, int nx, int ny, int ex, int ey, int ez, int s0, int s1, float perDose, int local_)
            {
                int gid = (int)get_global_id(0);
                if (gid >= count) return;
                gid += first;
                int a = active[gid], ix = a % nx, iy = (a / nx) % ny, iz = a / (nx * ny);
                int cx = cell[ix], cy = cell[nx + iy], cz = cell[nx + ny + iz];
                float4 centre = (float4)(rest[ix], rest[nx + iy], rest[nx + ny + iz], 0);
                float4 low = (float4)(-cx, -cy, -cz, 0) - EDGE, high = (float4)(ex - 1 - cx, ey - 1 - cy, ez - 1 - cz, 0) + EDGE;
                int sy = ex, sz = ex * ey;
                float dose = r[a], scale = local_ ? perDose / dose : perDose;
                float b = s0 == 0 ? INFINITY : best[a];
                int searching = 1;
                for (int s = s0; s < s1 && searching; s++)
                {
                    float least = INFINITY;
                    for (int p = start[s]; p < start[s + 1]; p++)
                    {
                        float4 at = centre + offsets[p];
                        if (any(isless(at, low)) || any(isgreater(at, high))) continue;
                        int x = clamp(cx + (int)floor(at.x), 0, ex - 2), y = clamp(cy + (int)floor(at.y), 0, ey - 2), z = clamp(cz + (int)floor(at.z), 0, ez - 2);
                        float tx = clamp(at.x - (float)(x - cx), 0.0f, 1.0f), ty = clamp(at.y - (float)(y - cy), 0.0f, 1.0f), tz = clamp(at.z - (float)(z - cz), 0.0f, 1.0f);
                        __global const float* g = e + x + y * sy + z * sz;
                        float2 near = mix(vload2(0, g), vload2(0, g + sy), ty), far = mix(vload2(0, g + sz), vload2(0, g + sz + sy), ty);
                        float2 v = mix(near, far, tz);
                        least = fmin(least, fabs(mix(v.x, v.y, tx) - dose));
                    }
                    float q = least * scale, d = radius[s];
                    b = fmin(b, sqrt(q * q + d * d));
                    searching = b > d;
                }
                best[a] = b;
                alive[gid] = (uchar)searching;
            }
            """;

        private sealed record Kept(nint Buffer, long Bytes, float Maximum) { public long Used; }

        private readonly CL _cl = CL.GetApi();
        private readonly nint _device, _context, _queue, _program, _kernel;
        private readonly object _gate = new();
        private readonly long _maxAllocation;
        private readonly Dictionary<string, Kept> _kept = new(StringComparer.Ordinal);
        private long _clock;
        private bool _disposed;

        public string DeviceName { get; } = "";

        /// <summary>The most the kept doses may take on the card; never more than a quarter of its memory.</summary>
        public long Limit { get; }

        public long KeptBytes { get { lock (_gate) return _kept.Values.Sum(k => k.Bytes); } }
        public int KeptDoses { get { lock (_gate) return _kept.Count; } }

        /// <summary>Doses sent to the card so far: a call that finds both of its doses kept adds none.</summary>
        public int Uploads { get; private set; }

        /// <summary>The longest single piece of work so far, in milliseconds.</summary>
        public double LongestPiece { get; private set; }

        /// <summary>The first graphics card OpenCL offers, or null with the reason: the caller then uses the CPU.</summary>
        public static OpenClGamma? TryCreate(out string reason, long limit = DefaultLimit)
        {
            try { var g = new OpenClGamma(limit); reason = g.DeviceName; return g; }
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
            GammaOptions options, CancellationToken cancellation = default)
        {
            options.Validate();
            int n = reference.DoseValues.Length;
            if (evaluation.DimensionX < 2 || evaluation.DimensionY < 2 || evaluation.DimensionZ < 2 || n == 0
                || double.IsPositiveInfinity(options.MaxGamma) || options.RandomSubset is not null || options.ExcludeNanReference
                || Math.Max(n, evaluation.DoseValues.LongLength) * sizeof(float) > _maxAllocation) return null;
            lock (_gate)
            {
                ObjectDisposedException.ThrowIf(_disposed, this);
                var loose = new List<nint>();
                try
                {
                    var r = Volume(reference, referenceKey, evaluationKey, loose);
                    var e = Volume(evaluation, evaluationKey, referenceKey, loose);
                    if (!float.IsFinite(r.Maximum) || !float.IsFinite(e.Maximum)) return null;
                    return Search(reference, r.Buffer, evaluation, e.Buffer, options, loose, cancellation);
                }
                catch (InvalidOperationException) { Forget(); throw; }   // after a failure the card's contents are unknown
                finally { foreach (var b in loose) _cl.ReleaseMemObject(b); }
            }
        }

        private GammaMapValues? Search(DoseMatrixOptimal reference, nint r, DoseMatrixOptimal evaluation, nint e, GammaOptions options,
            List<nint> loose, CancellationToken cancellation)
        {
            double[] dose = reference.DoseValues;
            int n = dose.Length, nx = reference.DimensionX, ny = reference.DimensionY, nz = reference.DimensionZ;
            double normalization = options.GlobalNormalization ?? dose.Max();
            if (!(normalization > 0)) return null;
            double cutoff = options.LowDoseThresholdPercent / 100 * normalization, distance = options.DistanceToAgreementMm;

            // Chosen in double, as GammaShell chooses them.
            var active = new int[n];
            int count = 0;
            for (int i = 0; i < n; i++) if (dose[i] >= cutoff) { if (options.LocalGamma && dose[i] <= 0) return null; active[count++] = i; }
            var gamma = new float[n];
            Array.Fill(gamma, float.NaN);
            if (count == 0) return new GammaMapValues(gamma, 0, 0, 0);
            int[] analyzed = active.AsSpan(0, count).ToArray();

            // The same radii and steps as GammaShell, every shell's points in one list, in evaluation cells.
            double[][] refAxes = Axes(reference), evalAxes = Axes(evaluation);
            var (minimum, farthest) = GammaShell.GridDistanceBounds(refAxes, evalAxes.Select(a => a[0] <= a[^1] ? a : a.Reverse().ToArray()).ToArray());
            var schedule = GammaShell.SearchSchedule(minimum, Math.Min(distance * options.MaxGamma, farthest), distance, options);
            double[] step = { evaluation.XRes, evaluation.YRes, evaluation.ZRes };
            if (step.Any(s => s == 0 || !double.IsFinite(s))) return null;
            var start = new int[schedule.Count + 1];
            var radius = new float[Math.Max(1, schedule.Count)];
            var offsets = new List<float>();
            for (int s = 0; s < schedule.Count; s++)
            {
                double[][] shell = ShellCoordinates.Calculate(schedule[s].Distance, 3, schedule[s].Step);   // z, y, x
                for (int p = 0; p < shell[0].Length; p++)
                {
                    offsets.Add((float)(shell[2][p] / step[0])); offsets.Add((float)(shell[1][p] / step[1])); offsets.Add((float)(shell[0][p] / step[2]));
                    offsets.Add(0);
                }
                start[s + 1] = offsets.Count / 4;
                radius[s] = (float)(schedule[s].Distance / distance);
            }
            if (schedule.Count == 0) return new GammaMapValues(gamma, 0, 0, 0);   // the grids are too far apart to meet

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

            nint cells = Buffer(loose, cell), rests = Buffer(loose, rest), points = Buffer(loose, offsets.ToArray()), starts = Buffer(loose, start), radii = Buffer(loose, radius);
            nint best = Empty(loose, (long)n * sizeof(float), MemFlags.ReadWrite), alive = Empty(loose, count, MemFlags.WriteOnly);
            nint list = Empty(loose, (long)count * sizeof(int), MemFlags.ReadOnly);
            var flags = new byte[count];
            float perDose = (float)(1 / (options.DoseDifferencePercent / 100 * (options.LocalGamma ? 1 : normalization)));
            nint[] buffers = { r, e, list, cells, rests, points, starts, radii, best, alive };
            for (uint a = 0; a < buffers.Length; a++) { nint b = buffers[a]; Check(_cl.SetKernelArg(_kernel, a, (nuint)sizeof(nint), &b), "SetKernelArg"); }
            foreach (var (index, value) in new[] { (12u, nx), (13u, ny), (14u, evaluation.DimensionX), (15u, evaluation.DimensionY), (16u, evaluation.DimensionZ), (20u, options.LocalGamma ? 1 : 0) }) Argument(index, value);
            Check(_cl.SetKernelArg(_kernel, 19, sizeof(float), &perDose), "SetKernelArg");

            // Several shells at a time over the points still searching: points that are done leave the list between stages.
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
                    Argument(10, first); Argument(11, take);
                    nuint global = (nuint)((take + 63) / 64 * 64), group = 64;
                    var clock = Stopwatch.StartNew();
                    Check(_cl.EnqueueNdrangeKernel(_queue, _kernel, 1, null, &global, &group, 0, null, null), "EnqueueNdrangeKernel");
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
            var values = new float[n];
            fixed (float* v = values) Check(_cl.EnqueueReadBuffer(_queue, best, true, 0, (nuint)((long)n * sizeof(float)), v, 0, null, null), "EnqueueReadBuffer");

            // Single precision can move a gamma by a few parts in ten million of the dose over the dose criterion. What lies
            // that near 1 is decided in double.
            float band = (float)Math.Max(1e-4, 4e-6 / (options.DoseDifferencePercent / 100)), cap = (float)options.MaxGamma;
            int found = 0, failed = 0;
            var near = new List<int>();
            foreach (int i in analyzed)
            {
                float g = values[i];
                if (float.IsPositiveInfinity(g)) continue;   // no evaluation point in reach
                if (Math.Abs(g - 1) <= band) { near.Add(i); continue; }
                gamma[i] = Math.Min(g, cap);
                found++;
                if (g > 1) failed++;
            }
            if (near.Count > 0)
            {
                var exact = GammaShell.ComputeAt(GammaGrid.FromDose(reference), GammaGrid.FromDose(evaluation), options, near.ToArray(), cancellation);
                foreach (int i in near) gamma[i] = (float)exact.Gamma[i];
                found += exact.Analyzed;
                failed += exact.Analyzed - exact.Passed;
            }
            return new GammaMapValues(gamma, found, failed, near.Count);
        }

        private static double[][] Axes(DoseMatrixOptimal g) =>
            new[] { GridLines.Nodes(g, GridAxis.Z), GridLines.Nodes(g, GridAxis.Y), GridLines.Nodes(g, GridAxis.X) };

        /// <summary>A dose on the card: the kept one, or sent now and kept when it fits, never dropping <paramref name="other"/>, the pair's other dose.</summary>
        private Kept Volume(DoseMatrixOptimal dose, string? key, string? other, List<nint> loose)
        {
            if (key is not null && _kept.TryGetValue(key, out var kept)) { kept.Used = ++_clock; return kept; }
            double[] from = dose.DoseValues;
            var values = new float[from.Length];
            float maximum = 0;
            var gate = new object();
            Parallel.ForEach(System.Collections.Concurrent.Partitioner.Create(0, from.Length), range =>
            {
                float most = 0;
                for (int i = range.Item1; i < range.Item2; i++)
                {
                    float v = values[i] = (float)from[i];
                    if (!float.IsFinite(v)) most = float.PositiveInfinity; else if (v > most) most = v;
                }
                lock (gate) maximum = Math.Max(maximum, most);
            });
            long bytes = values.LongLength * sizeof(float);
            bool keep = key is not null && bytes <= Limit;
            if (keep) MakeRoom(bytes, other);
            keep &= _kept.Values.Sum(k => k.Bytes) + bytes <= Limit;
            nint buffer;
            try { buffer = Empty(null, bytes, MemFlags.ReadOnly); }
            catch (InvalidOperationException) { MakeRoom(long.MaxValue / 2, other); buffer = Empty(null, bytes, MemFlags.ReadOnly); }   // the card is full: drop the others
            var volume = new Kept(buffer, bytes, maximum) { Used = ++_clock };
            if (keep) _kept[key!] = volume; else loose.Add(buffer);
            Write(buffer, values, values.Length);
            Uploads++;
            return volume;
        }

        private void MakeRoom(long bytes, string? other)
        {
            foreach (var (key, k) in _kept.Where(k => k.Key != other).OrderBy(k => k.Value.Used).ToArray())
            {
                if (_kept.Values.Sum(v => v.Bytes) + bytes <= Limit) return;
                _cl.ReleaseMemObject(k.Buffer);
                _kept.Remove(key);
            }
        }

        private void Forget()
        {
            foreach (var k in _kept.Values) _cl.ReleaseMemObject(k.Buffer);
            _kept.Clear();
        }

        private nint Empty(List<nint>? owner, long bytes, MemFlags use)
        {
            int err;
            nint b = _cl.CreateBuffer(_context, use, (nuint)Math.Max(1, bytes), null, &err);
            Check(err, "CreateBuffer");
            owner?.Add(b);
            return b;
        }

        private nint Buffer<T>(List<nint> owner, T[] data) where T : unmanaged
        {
            nint b = Empty(owner, data.LongLength * sizeof(T), MemFlags.ReadOnly);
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
