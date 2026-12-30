using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using DSC.Library.Units;

namespace DSC.Library.Profiles
{
    /// <summary>
    /// A person's correction to a scan's header: the values that replace the file's, the rest left as the file has them
    /// (null). Wedge angle 0 means open. Kept beside the scans, never written into the scan file (crcrewso, 2026-11-17:
    /// "fix the metadata per profile").
    /// </summary>
    /// <param name="File">The scan file, relative to the scans folder, with forward slashes.</param>
    /// <param name="Scan">The scan's number within the file, or null for every scan in it.</param>
    /// <param name="Note">Why: "wedged, measured with the 17 June EDWs' order". Shown with every row the fix touches.</param>
    /// <param name="Changed">When the fix was made or last changed, UTC.</param>
    /// <param name="Curve">A profile's direction when the header has it wrong: inplane, crossplane or diagonal
    /// (crcrewso, 2026-11-30). A depth dose keeps its own.</param>
    /// <param name="MirrorInplane">The scan was taken with the tank's inplane axis the other way round (a tank turned, or
    /// its software set up as if it were): inplane positions and offsets change sign (crcrewso, 2026-12-01).</param>
    /// <param name="MirrorCrossplane">The same for the crossplane axis.</param>
    /// <param name="SsdMm">The source to water-surface distance (crcrewso, 2026-12-29, as are the depth and field centre).</param>
    /// <param name="DepthMm">A profile's depth; a depth dose has none.</param>
    /// <param name="FieldCentreInplaneMm">The field's centre from the axis, at the isocentre, on the tank's axis as the
    /// file has it: a mirror turns it. -75 for a 30 cm field with one half blocked.</param>
    /// <param name="FieldCentreCrossplaneMm">The same for the crossplane axis.</param>
    /// <param name="Suffix">Which of a merged file's scans of one number, "b" for scan 1b (<see cref="ScanRef.Suffix"/>).</param>
    public sealed record ScanHeaderFix(
        string File,
        int? Scan = null,
        double? Energy = null,
        bool? Fff = null,
        double? FieldInplaneMm = null,
        double? FieldCrossplaneMm = null,
        double? WedgeAngle = null,
        string? WedgeDirection = null,
        string? Note = null,
        DateTime? Changed = null,
        CurveType? Curve = null,
        bool? MirrorInplane = null,
        bool? MirrorCrossplane = null,
        double? SsdMm = null,
        double? DepthMm = null,
        double? FieldCentreInplaneMm = null,
        double? FieldCentreCrossplaneMm = null,
        string? Suffix = null)
    {
        /// <summary>"3", "1b", or null for every scan in the file.</summary>
        [JsonIgnore] public string? Number => Scan is { } n ? n.ToString(CultureInfo.InvariantCulture) + Suffix : null;

        /// <summary>What it sets, in a line: "energy 10, field 200 x 200 mm, wedge 15 OUT".</summary>
        public string Describe()
        {
            var ci = CultureInfo.InvariantCulture;
            var parts = new List<string>();
            if (Energy is { } e) parts.Add($"energy {e.ToString("0.##", ci)}");
            if (Fff is { } f) parts.Add(f ? "FFF" : "flattened");
            if (FieldInplaneMm is { } i && FieldCrossplaneMm is { } c) parts.Add($"field {c.ToString("0.#", ci)} x {i.ToString("0.#", ci)} mm (crossplane x inplane)");
            else
            {
                if (FieldCrossplaneMm is { } c2) parts.Add($"field crossplane {c2.ToString("0.#", ci)} mm");
                if (FieldInplaneMm is { } i2) parts.Add($"field inplane {i2.ToString("0.#", ci)} mm");
            }
            if (FieldCentreCrossplaneMm is { } cc) parts.Add($"field centre crossplane {cc.ToString("0.##", ci)} mm");
            if (FieldCentreInplaneMm is { } ic) parts.Add($"field centre inplane {ic.ToString("0.##", ci)} mm");
            if (SsdMm is { } ssd) parts.Add($"SSD {ssd.ToString("0.##", ci)} mm");
            if (DepthMm is { } depth) parts.Add($"depth {depth.ToString("0.##", ci)} mm");
            if (WedgeAngle is { } w) parts.Add(w > 0 ? $"wedge {w.ToString("0.#", ci)} {WedgeDirection}".TrimEnd() : "open (no wedge)");
            if (Curve is { } curve) parts.Add(CurveWords(curve));
            if (MirrorInplane == true) parts.Add("mirrored inplane");
            if (MirrorCrossplane == true) parts.Add("mirrored crossplane");
            return parts.Count == 0 ? "nothing" : string.Join(", ", parts);
        }

        /// <summary>"inplane profile", "crossplane profile", "diagonal profile", "depth dose".</summary>
        public static string CurveWords(CurveType curve) => curve switch
        {
            CurveType.Pdd => "depth dose",
            CurveType.Inplane => "inplane profile",
            CurveType.Crossplane => "crossplane profile",
            CurveType.PositiveDiagonal or CurveType.NegativeDiagonal => "diagonal profile",
            _ => "curve not stated",
        };

        /// <summary>Why the fix can't be used, or null: a field or energy that isn't positive, a wedge direction other than IN or OUT.</summary>
        public string? Refusal()
        {
            if (string.IsNullOrWhiteSpace(File)) return "no scan file";
            if (Scan is <= 0) return "a scan number counts from 1";
            if (Energy is { } e && !(e > 0)) return "the energy must be above 0";
            if (FieldInplaneMm is { } i && !(i > 0)) return "the inplane field must be above 0 mm";
            if (FieldCrossplaneMm is { } c && !(c > 0)) return "the crossplane field must be above 0 mm";
            if (SsdMm is { } ssd && !(ssd > 0 && double.IsFinite(ssd))) return "the SSD must be above 0 mm";
            if (DepthMm is { } depth && !(depth >= 0 && double.IsFinite(depth))) return "the depth must be 0 mm or more";
            if (FieldCentreInplaneMm is { } ic && !double.IsFinite(ic)) return "the inplane field centre must be a number";
            if (FieldCentreCrossplaneMm is { } cc && !double.IsFinite(cc)) return "the crossplane field centre must be a number";
            if (WedgeAngle is { } w && !(w >= 0 && w <= 90)) return "the wedge angle must be 0 (open) to 90 degrees";
            if (WedgeAngle is > 0 && WedgeDirection is not ("IN" or "OUT" or null)) return "the wedge direction must be IN or OUT";
            if (Curve is not (null or CurveType.Inplane or CurveType.Crossplane or CurveType.PositiveDiagonal or CurveType.NegativeDiagonal))
                return "a profile's curve can be set to inplane, crossplane or diagonal only";
            return null;
        }
    }

    /// <summary>
    /// The header fixes for a folder of scans, read from and written to one JSON file (by default
    /// <see cref="DefaultFileName"/> in the scans folder, so the fixes travel with the scans). A fix for one scan wins over
    /// one for its whole file. <see cref="Apply"/> gives the scan as if its file had said the fixed values: pairing and
    /// <see cref="ScanHeaderCheck"/> then see them, so a right fix clears the check's flag.
    /// </summary>
    public sealed class ScanHeaderFixes
    {
        public const string DefaultFileName = "dsc-header-fixes.json";

        private static readonly JsonSerializerOptions Json = new()
        {
            WriteIndented = true,
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
            Converters = { new JsonStringEnumConverter() },
        };

        private readonly List<ScanHeaderFix> _fixes = new();

        public IReadOnlyList<ScanHeaderFix> Fixes => _fixes;

        /// <summary>The file these were read from or last saved to; null for fixes made only in memory.</summary>
        public string? SourcePath { get; private set; }

        public static ScanHeaderFixes Empty => new();

        /// <summary>The scans folder's default fixes file.</summary>
        public static string DefaultPath(string scansFolder) => Path.Combine(scansFolder, DefaultFileName);

        /// <summary>A scan file's key: its path relative to the scans folder, with forward slashes.</summary>
        public static string KeyOf(string scansFolder, string scanFile) => Path.GetRelativePath(scansFolder, scanFile).Replace('\\', '/');

        /// <summary>Reads a fixes file; a missing file is no fixes. Throws on a file that isn't one, or holds a fix that can't be used.</summary>
        public static ScanHeaderFixes Load(string path)
        {
            var fixes = new ScanHeaderFixes { SourcePath = path };
            if (!File.Exists(path)) return fixes;
            var file = JsonSerializer.Deserialize<FixesFile>(File.ReadAllText(path), Json)
                ?? throw new InvalidDataException($"{path} is empty");
            foreach (var f in file.Fixes ?? new List<ScanHeaderFix>())
            {
                if (f.Refusal() is { } why) throw new InvalidDataException($"{path}: the fix for {f.File} can't be used: {why}");
                fixes._fixes.Add(f with { File = f.File.Replace('\\', '/') });
            }
            return fixes;
        }

        public void Save(string path)
        {
            var file = new FixesFile(
                "Header fixes for the water-tank scans in this folder, made in DicomStrictCompare. Each replaces the named values of "
                + "a scan's header (scan null: every scan in the file); the scan files themselves are unchanged.",
                _fixes.OrderBy(f => f.File, StringComparer.OrdinalIgnoreCase).ThenBy(f => f.Number ?? "", NaturalOrder.Comparer).ToList());
            File.WriteAllText(path, JsonSerializer.Serialize(file, Json));
            SourcePath = path;
        }

        /// <summary>Adds a fix, replacing any for the same file and scan.</summary>
        public void Set(ScanHeaderFix fix)
        {
            if (fix is null) throw new ArgumentNullException(nameof(fix));
            if (fix.Refusal() is { } why) throw new ArgumentException(why, nameof(fix));
            fix = fix with { File = fix.File.Replace('\\', '/') };
            Remove(fix.File, fix.Scan, fix.Suffix);
            if (!string.IsNullOrEmpty(fix.Suffix)) Remove(fix.File, fix.Scan);   // from before the suffixes: it names no one scan
            _fixes.Add(fix);
        }

        /// <summary>Removes the fix for exactly this file and scan number (null: the whole-file fix); true when there was one.</summary>
        public bool Remove(string file, int? scan, string? suffix = null) =>
            _fixes.RemoveAll(f => string.Equals(f.File, file.Replace('\\', '/'), StringComparison.OrdinalIgnoreCase)
                && f.Scan == scan && (f.Suffix ?? "") == (suffix ?? "")) > 0;

        /// <summary>The fix for a scan: its own if there is one, else its file's, else null.</summary>
        public ScanHeaderFix? For(string file, int scan, string? suffix = null)
        {
            file = file.Replace('\\', '/');
            var mine = _fixes.Where(f => string.Equals(f.File, file, StringComparison.OrdinalIgnoreCase)).ToList();
            return mine.FirstOrDefault(f => f.Scan == scan && (f.Suffix ?? "") == (suffix ?? "")) ?? mine.FirstOrDefault(f => f.Scan is null);
        }

        /// <summary>
        /// The fixes that name no scan of <paramref name="scans"/>, and why: the file isn't under the folder, or it has no such
        /// scan. A file that is there and gave no scans (excluded, unreadable) isn't one; it is reported as that.
        /// </summary>
        public IReadOnlyList<(string Fix, string Reason)> Unused(string scansFolder, IEnumerable<ScanRef> scans)
        {
            if (scans is null) throw new ArgumentNullException(nameof(scans));
            var read = scans.ToLookup(s => KeyOf(scansFolder, s.File), s => s, StringComparer.OrdinalIgnoreCase);
            var unused = new List<(string, string)>();
            foreach (var f in _fixes)
            {
                string name = f.File + (f.Number is { } n ? $" scan {n}" : "");
                if (!read.Contains(f.File))
                {
                    if (!File.Exists(Path.Combine(scansFolder, f.File))) unused.Add((name, "the file isn't in the scans folder"));
                }
                else if (f.Number is { } number && read[f.File].All(s => s.Number != number))
                {
                    var same = read[f.File].Where(s => s.ScanNumber == f.Scan).ToArray();
                    unused.Add((name, same.Length > 1 && string.IsNullOrEmpty(f.Suffix)
                        ? $"the file has {same.Length} scans of that number, now {same[0].Number} to {same[^1].Number}: fix the one it was for"
                        : $"no scan {number} could be read from the file"));
                }
            }
            return unused;
        }

        /// <summary>
        /// The scan as if its header had said the fix's values: the beam's energy, filter, field, SSD and wedge, a profile's
        /// direction and depth, and the raw header keys they come from (ENERGY, FILTER, FIELD_INPLANE, FIELD_CROSSPLANE, SSD,
        /// COLL_OFFSET_, WEDGE_ANGLE, WEDGE, SCAN_CURVETYPE, SCAN_DEPTH), so every reader sees the same. A mirror turns a
        /// profile's positions along a mirrored axis and negates that axis's offsets (COLL_OFFSET_, SCAN_OFFAXIS_), a fixed
        /// field centre's too. Everything else is the file's; a depth dose keeps its curve type and has no depth.
        /// </summary>
        public static Profile Apply(Profile scan, ScanHeaderFix fix)
        {
            if (scan is null) throw new ArgumentNullException(nameof(scan));
            if (fix is null) throw new ArgumentNullException(nameof(fix));
            var ci = CultureInfo.InvariantCulture;
            var b = scan.Beam;
            var headers = new Dictionary<string, string>(scan.Conditions.RawHeaders, StringComparer.Ordinal);
            if (fix.Energy is { } e) headers["ENERGY"] = e.ToString("0.00", ci);
            if (fix.Fff is { } fff) headers["FILTER"] = fff ? "FFF" : "FF";   // PTW's two values
            if (fix.FieldInplaneMm is { } i) headers["FIELD_INPLANE"] = i.ToString("0.00", ci);
            if (fix.FieldCrossplaneMm is { } c) headers["FIELD_CROSSPLANE"] = c.ToString("0.00", ci);
            if (fix.SsdMm is { } ssd) headers["SSD"] = ssd.ToString("0.00", ci);
            if (fix.FieldCentreInplaneMm is { } ic) headers["COLL_OFFSET_INPLANE"] = ic.ToString("0.00", ci);
            if (fix.FieldCentreCrossplaneMm is { } cc) headers["COLL_OFFSET_CROSSPLANE"] = cc.ToString("0.00", ci);
            double? wedge = b.WedgeAngleDegrees;
            if (fix.WedgeAngle is { } w)
            {
                wedge = w;
                headers["WEDGE_ANGLE"] = w.ToString("0.00", ci);
                if (w > 0) headers["WEDGE"] = $"{w.ToString("0.#", ci)} {fix.WedgeDirection?.ToLowerInvariant()}".TrimEnd();
                else headers.Remove("WEDGE");
            }
            var beam = new BeamKey(b.Modality, fix.Energy ?? b.Energy, fix.Fff ?? b.IsFff,
                fix.FieldInplaneMm is { } fi ? Distance.FromMillimetres(fi) : b.FieldInplane,
                fix.FieldCrossplaneMm is { } fc ? Distance.FromMillimetres(fc) : b.FieldCrossplane,
                fix.SsdMm is { } s ? Distance.FromMillimetres(s) : b.Ssd, b.GantryAngleDegrees, b.CollimatorAngleDegrees, wedge);
            var key = scan.Scan;
            if (fix.DepthMm is { } depth && key.CurveType != CurveType.Pdd)
            {
                key = new ScanKey(key.CurveType, Distance.FromMillimetres(depth), key.OffAxisInplane, key.OffAxisCrossplane, key.ScanAngleDegrees);
                headers["SCAN_DEPTH"] = depth.ToString("0.00", ci);
            }
            var points = scan.Points;
            bool mirrorIn = fix.MirrorInplane == true, mirrorCross = fix.MirrorCrossplane == true;
            if (mirrorIn || mirrorCross)
            {
                // The line's own positions turn when its axis does; the offsets along a turned axis change sign.
                // A diagonal mirrored on one axis is the other diagonal; on inplane, its positions turn too (MP6).
                bool diagonal = key.CurveType is CurveType.PositiveDiagonal or CurveType.NegativeDiagonal;
                if ((key.CurveType == CurveType.Inplane && mirrorIn) || (key.CurveType == CurveType.Crossplane && mirrorCross)
                    || (diagonal && mirrorIn))
                    points = points.Select(p => p with { Position = Distance.FromMillimetres(-p.Position.Millimetres) }).ToArray();
                var curveNow = diagonal && mirrorIn != mirrorCross
                    ? (key.CurveType == CurveType.PositiveDiagonal ? CurveType.NegativeDiagonal : CurveType.PositiveDiagonal)
                    : key.CurveType;
                static Distance? Turn(Distance? d) => d is { } v ? Distance.FromMillimetres(-v.Millimetres) : null;
                key = new ScanKey(curveNow, key.Depth, mirrorIn ? Turn(key.OffAxisInplane) : key.OffAxisInplane,
                    mirrorCross ? Turn(key.OffAxisCrossplane) : key.OffAxisCrossplane, key.ScanAngleDegrees);
                void Negate(string header)
                {
                    if (headers.TryGetValue(header, out string? text)
                        && double.TryParse(text, NumberStyles.Float, ci, out double v) && v != 0)
                        headers[header] = (-v).ToString("0.00", ci);
                }
                if (mirrorIn) { Negate("COLL_OFFSET_INPLANE"); Negate("SCAN_OFFAXIS_INPLANE"); }
                if (mirrorCross) { Negate("COLL_OFFSET_CROSSPLANE"); Negate("SCAN_OFFAXIS_CROSSPLANE"); }
            }
            if (fix.Curve is { } curve && key.CurveType != CurveType.Pdd)
            {
                key = new ScanKey(curve, key.Depth, key.OffAxisInplane, key.OffAxisCrossplane, key.ScanAngleDegrees);
                headers["SCAN_CURVETYPE"] = curve switch
                {
                    CurveType.Inplane => "INPLANE_PROFILE",
                    CurveType.Crossplane => "CROSSPLANE_PROFILE",
                    _ => "DIAGONAL_PROFILE",   // what a diagonal scan's own file says
                };
            }
            return new Profile(beam, key, points, scan.Conditions with { RawHeaders = headers }, scan.Source,
                scan.Normalization, scan.Correction, scan.CorrectionDescription, scan.ValueScale);
        }

        /// <summary>A scan with its fix applied, remembering the file's own beam and headers, and its curve when the fix
        /// changed its direction or depth.</summary>
        public static ScanRef Fixed(string file, string relative, int scanNumber, Profile profile, ScanHeaderFix fix)
        {
            var applied = Apply(profile, fix);
            return new ScanRef(file, relative, scanNumber, applied)
            {
                HeaderFix = fix,
                OriginalBeam = profile.Beam,
                OriginalScan = applied.Scan.CurveType != profile.Scan.CurveType || applied.Scan.Depth != profile.Scan.Depth ? profile.Scan : null,
                OriginalHeaders = profile.Conditions.RawHeaders,
            };
        }

        private sealed record FixesFile(string? Comment, List<ScanHeaderFix>? Fixes);
    }
}
