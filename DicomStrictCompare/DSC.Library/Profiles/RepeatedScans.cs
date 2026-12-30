namespace DSC.Library.Profiles
{
    /// <summary>A scan the same folder holds a newer measurement of, or a second copy of.</summary>
    /// <param name="Newer">The newest measurement of the same curve; for a copy, the one kept.</param>
    /// <param name="IsCopy">The same measurement, point for point, rather than an older one.</param>
    public sealed record RepeatedScan(ScanRef Newer, bool IsCopy)
    {
        /// <summary>"outdated" or "copy", as the tables and exports say it.</summary>
        public string Word => IsCopy ? "copy" : "outdated";

        /// <summary>"measured again 2019-08-11 09:30, 2019/PDDs.mcc scan 3; the newer scan is shorter, 65 mm against 150 mm".</summary>
        public string Say(ScanRef older, string folder)
        {
            ArgumentNullException.ThrowIfNull(older);
            string newer = $"{Path.GetRelativePath(folder, Newer.File)} scan {Newer.Number}";
            if (IsCopy) return $"the same measurement as {newer}";
            double was = Length(older), now = Length(Newer);
            return FormattableString.Invariant($"measured again {Newer.Profile.Conditions.MeasuredAt:yyyy-MM-dd HH:mm}, {newer}")
                + (now < 0.9 * was ? FormattableString.Invariant($"; the newer scan is shorter, {now:0} mm against {was:0} mm") : "");
        }

        private static double Length(ScanRef s)
        {
            var points = s.Profile.Points;
            return points.Count == 0 ? 0 : points.Max(p => p.Position.Millimetres) - points.Min(p => p.Position.Millimetres);
        }
    }

    /// <summary>
    /// The scans of a folder that were measured again later (crcrewso, 2026-12-30: "when it appears that the same scan has been
    /// repeated multiple times in the same dataset, then the newest file is used ... or at least the outdated ones are
    /// flagged"). The same scan is the same linac, detector, beam, field centre, curve and scan direction. Newest goes by the
    /// time measured, from the scan's header: copying a file changes its date. Different data with one measurement time, such as
    /// a raw and a processed file, says nothing about which to use, so neither is outdated.
    /// </summary>
    public static class RepeatedScans
    {
        /// <summary>A scan's place in <see cref="Find"/>'s answer: its file and its number there.</summary>
        public static (string File, string Number) KeyOf(ScanRef scan)
        {
            ArgumentNullException.ThrowIfNull(scan);
            return (scan.File, scan.Number);
        }

        public static IReadOnlyDictionary<(string File, string Number), RepeatedScan> Find(IEnumerable<ScanRef> scans)
        {
            ArgumentNullException.ThrowIfNull(scans);
            var found = new Dictionary<(string, string), RepeatedScan>();
            foreach (var group in scans.Where(s => s.Profile.Conditions.MeasuredAt is not null && s.Profile.Scan.CurveType != CurveType.Unknown)
                .GroupBy(SameScan.Of))
            {
                var repeats = group.ToArray();
                if (repeats.Length < 2) continue;
                var newest = repeats.Max(s => s.Profile.Conditions.MeasuredAt);
                var kept = new List<ScanRef>();   // the newest measurement, one of each version of it
                foreach (var s in repeats.Where(s => s.Profile.Conditions.MeasuredAt == newest))
                {
                    if (kept.FirstOrDefault(k => k.Profile.Points.SequenceEqual(s.Profile.Points)) is { } same) found[KeyOf(s)] = new(same, true);
                    else kept.Add(s);
                }
                foreach (var s in repeats.Where(s => s.Profile.Conditions.MeasuredAt != newest)) found[KeyOf(s)] = new(kept[0], false);
            }
            return found;
        }

        /// <summary>
        /// The result with the outdated scans' pairs moved from its rows to <see cref="ProfileBatchResult.Outdated"/>. An older
        /// scan stays when the newest has no pair left in the rows, as when someone ignored it, so its curve isn't lost.
        /// </summary>
        public static ProfileBatchResult NewestOnly(ProfileBatchResult result)
        {
            ArgumentNullException.ThrowIfNull(result);
            var here = result.Rows.Select(r => KeyOf(r.Scan)).ToHashSet();
            var old = result.Rows.ToLookup(r => result.RepeatOf(r.Scan) is { } x && here.Contains(KeyOf(x.Newer)));
            return old[true].Any() ? result with { Rows = old[false].ToArray(), Outdated = old[true].ToArray() } : result;
        }

        /// <summary>As the other <c>NewestOnly</c>, in both sets.</summary>
        public static ScanSetResult NewestOnly(ScanSetResult result)
        {
            ArgumentNullException.ThrowIfNull(result);
            var hereA = result.Rows.Select(r => KeyOf(r.A)).ToHashSet();
            var hereB = result.Rows.Select(r => KeyOf(r.B)).ToHashSet();
            var old = result.Rows.ToLookup(r => (result.RepeatOfA(r.A) is { } a && hereA.Contains(KeyOf(a.Newer)))
                || (result.RepeatOfB(r.B) is { } b && hereB.Contains(KeyOf(b.Newer))));
            return old[true].Any() ? result with { Rows = ScanSetBatch.Recount(old[false], old[true]), Outdated = old[true].ToArray() } : result;
        }

        /// <summary>What makes two scans the same measurement repeated. The field centre, wedge direction and scan
        /// direction are here because the key two sets pair by leaves them out.</summary>
        private sealed record SameScan(string? Linac, string? Detector, string? Serial, ScanSetBatch.PairKey Curve,
            double? CentreCrossplaneMm, double? CentreInplaneMm, string? WedgeDirection, DepthScanDirection? DepthDirection)
        {
            public static SameScan Of(ScanRef s)
            {
                var (p, c) = (s.Profile, s.Profile.Conditions);
                var setup = ScanDoseMatching.FromScan(p).Setup;
                return new(c.Machine.LinacName, c.Detector.Name, c.Detector.SerialNumber, ScanSetBatch.PairKey.Of(p),
                    setup?.CentreCrossplaneMm, setup?.CentreInplaneMm, setup?.WedgeDirection, c.Acquisition.DepthDirection);
            }
        }
    }
}
