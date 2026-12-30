using System.Text.Json;
using System.Text.Json.Serialization;

namespace DSC.Library.Profiles
{
    /// <summary>
    /// One ignored comparison: a scan by its file, number and measurement time, with either a dose's UID or a second scan.
    /// A scan measured again or a dose calculated again doesn't match, so its comparison comes back.
    /// </summary>
    public sealed record IgnoredPair(string Scan, int ScanNumber, DateTime? Measured, string? DoseUid = null,
        string? EvaluatedScan = null, int? EvaluatedScanNumber = null, DateTime? EvaluatedMeasured = null)
    {
        /// <summary>A scan with a dose, on Doses vs scans.</summary>
        public static IgnoredPair Of(ProfilePairRow row, string scansFolder)
        {
            ArgumentNullException.ThrowIfNull(row);
            var dose = row.Dose.Dose;
            return new(ScanHeaderFixes.KeyOf(scansFolder, row.Scan.File), row.Scan.ScanNumber, row.Scan.Profile.Conditions.MeasuredAt,
                string.IsNullOrWhiteSpace(dose.SOPInstanceUID) ? Path.GetFileName(dose.SourcePath) : dose.SOPInstanceUID.Trim());
        }

        /// <summary>A reference scan with an evaluated one, on Scans vs scans.</summary>
        public static IgnoredPair Of(ScanSetPairRow row, string folderA, string folderB)
        {
            ArgumentNullException.ThrowIfNull(row);
            return new(ScanHeaderFixes.KeyOf(folderA, row.A.File), row.A.ScanNumber, row.A.Profile.Conditions.MeasuredAt, null,
                ScanHeaderFixes.KeyOf(folderB, row.B.File), row.B.ScanNumber, row.B.Profile.Conditions.MeasuredAt);
        }

        /// <summary>File names compare without case, as header fixes do.</summary>
        internal IgnoredPair Key => this with { Scan = Scan.ToUpperInvariant(), EvaluatedScan = EvaluatedScan?.ToUpperInvariant() };
    }

    /// <summary>
    /// Comparisons a person chose to leave out because a scan is problematic (UX26, crcrewso 2026-12-21: ignore "should
    /// remove that comparison from the table, and remove it from the output"). Kept in <see cref="DefaultFileName"/> in the
    /// scans folder, the reference's for Scans vs scans. The pairs are still compared: a result splits into those listed
    /// and those ignored, so an export can say what was left out.
    /// </summary>
    public sealed class IgnoredPairs
    {
        public const string DefaultFileName = "dsc-ignored-pairs.json";

        private static readonly JsonSerializerOptions Json = new()
        {
            WriteIndented = true,
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        };

        private readonly Dictionary<IgnoredPair, IgnoredPair> _pairs = new();

        public IReadOnlyCollection<IgnoredPair> Pairs => _pairs.Values;

        public static IgnoredPairs Empty => new();

        public static string DefaultPath(string scansFolder) => Path.Combine(scansFolder, DefaultFileName);

        /// <summary>Reads the file; a missing one is no pairs. Throws on a file that isn't one.</summary>
        public static IgnoredPairs Load(string path)
        {
            var ignored = new IgnoredPairs();
            if (!File.Exists(path)) return ignored;
            var file = JsonSerializer.Deserialize<IgnoredFile>(File.ReadAllText(path), Json) ?? throw new InvalidDataException($"{path} is empty");
            foreach (var p in file.Pairs ?? new List<IgnoredPair>())
            {
                if (string.IsNullOrWhiteSpace(p?.Scan) || (p.DoseUid is null && p.EvaluatedScan is null))
                    throw new InvalidDataException($"{path}: a pair doesn't name a scan and what it was compared with");
                ignored.Add(p);
            }
            return ignored;
        }

        public void Save(string path) => File.WriteAllText(path, JsonSerializer.Serialize(new IgnoredFile(
            "Comparisons left out of the tables and exports of DicomStrictCompare because a scan is problematic. The scan files themselves are unchanged.",
            _pairs.Values.OrderBy(p => p.Scan, StringComparer.OrdinalIgnoreCase).ThenBy(p => p.ScanNumber).ToList()), Json));

        public void Add(IgnoredPair pair)
        {
            ArgumentNullException.ThrowIfNull(pair);
            _pairs[pair.Key] = pair;
        }

        /// <summary>True when the pair was ignored.</summary>
        public bool Remove(IgnoredPair pair)
        {
            ArgumentNullException.ThrowIfNull(pair);
            return _pairs.Remove(pair.Key);
        }

        public bool Contains(IgnoredPair pair)
        {
            ArgumentNullException.ThrowIfNull(pair);
            return _pairs.ContainsKey(pair.Key);
        }

        /// <summary>The result with the ignored pairs moved from its rows to <see cref="ProfileBatchResult.Ignored"/>.</summary>
        public ProfileBatchResult Split(ProfileBatchResult result, string scansFolder)
        {
            ArgumentNullException.ThrowIfNull(result);
            var ignored = result.Rows.ToLookup(r => _pairs.Count > 0 && Contains(IgnoredPair.Of(r, scansFolder)));
            if (!ignored[true].Any()) return result;
            return new ProfileBatchResult
            {
                Rows = ignored[false].ToArray(),
                Ignored = ignored[true].ToArray(),
                Unmatched = result.Unmatched,
                UnreadableScans = result.UnreadableScans,
                UnreadableDoses = result.UnreadableDoses,
                SkippedDoses = result.SkippedDoses,
                PassedOver = result.PassedOver,
                ScanFiles = result.ScanFiles,
                Scans = result.Scans,
                Doses = result.Doses,
                Threads = result.Threads,
                Elapsed = result.Elapsed,
                HeaderFixesPath = result.HeaderFixesPath,
                UnusedFixes = result.UnusedFixes,
            };
        }

        /// <summary>As the other <c>Split</c>. A reference scan's candidates count only the pairs left, so ignoring one of two
        /// repeats leaves the other unambiguous.</summary>
        public ScanSetResult Split(ScanSetResult result, string folderA, string folderB)
        {
            ArgumentNullException.ThrowIfNull(result);
            var ignored = result.Rows.ToLookup(r => _pairs.Count > 0 && Contains(IgnoredPair.Of(r, folderA, folderB)));
            if (!ignored[true].Any()) return result;
            var fewer = ignored[true].GroupBy(r => r.A, ReferenceEqualityComparer.Instance).ToDictionary(g => g.Key!, g => g.Count(), ReferenceEqualityComparer.Instance);
            return new ScanSetResult
            {
                Rows = ignored[false].Select(r => fewer.TryGetValue(r.A, out int n) ? r with { Candidates = r.Candidates - n } : r).ToArray(),
                Ignored = ignored[true].ToArray(),
                UnmatchedA = result.UnmatchedA,
                UnmatchedB = result.UnmatchedB,
                UnreadableA = result.UnreadableA,
                UnreadableB = result.UnreadableB,
                ScansA = result.ScansA,
                ScansB = result.ScansB,
                FilesA = result.FilesA,
                FilesB = result.FilesB,
                Elapsed = result.Elapsed,
                UnusedFixesA = result.UnusedFixesA,
                UnusedFixesB = result.UnusedFixesB,
            };
        }

        /// <summary>"ignored; it had failed": what an unpaired list says of an ignored pair.</summary>
        public static string Said(ProfileComparisonResult? result) => result is null ? "ignored; it wasn't compared"
            : ProfileBatchReport.IsFailing(result) ? "ignored; it had failed" : "ignored; it had passed";

        private sealed record IgnoredFile(string? Comment, List<IgnoredPair>? Pairs);
    }
}
