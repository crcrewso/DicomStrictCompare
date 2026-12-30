using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace DSC.Library.Profiles
{
    /// <summary>The profile metrics a user can choose: FauxPID's nine, the interpolated field width, the integrated area symmetry and the wedge angle.</summary>
    public enum ProfileMetric
    {
        FieldSize, FieldWidth, CaxOffset,
        FlatnessVariance, FlatnessIec, FlatnessCaxVariance, FlatnessCaxRatio,
        SymmetryCaxPoint, SymmetryIec, SymmetryArea, SymmetryAreaIntegrated,
        WedgeAngle,
    }

    /// <summary>
    /// One metric's names: <see cref="Label"/> for the Settings tab, <see cref="Short"/> for the plot's box, <see cref="Column"/>
    /// for the Doses vs scans export (<c>field_size_measured_mm</c>), <see cref="SetName"/> for the Scans vs scans export.
    /// </summary>
    public sealed record ProfileMetricInfo(ProfileMetric Metric, string Label, string Short, string Unit, string Column, string SetName);

    /// <summary>
    /// Which profile metrics are shown and exported, and how the two IEC metrics band their region (crcrewso, 2026-12-03:
    /// "options for which algorithms should be in the settings tab"). The comparison always computes all of them, both
    /// bandings included, so a change applies to the plot and the next export without running again.
    /// </summary>
    public sealed class ProfileMetricChoice
    {
        public static IReadOnlyList<ProfileMetricInfo> Metrics { get; } = new[]
        {
            new ProfileMetricInfo(ProfileMetric.FieldSize, "Field width, to the sample (FauxPID)", "field width (to sample)", "mm", "field_width_to_sample", "field width to sample mm"),
            new ProfileMetricInfo(ProfileMetric.FieldWidth, "Field width (FWHM)", "field width", "mm", "field_width", "field width mm"),
            new ProfileMetricInfo(ProfileMetric.CaxOffset, "CAX offset", "CAX offset", "mm", "cax_offset", "CAX offset mm"),
            new ProfileMetricInfo(ProfileMetric.FlatnessVariance, "Flatness by variance", "flatness (variance)", "%", "flatness_variance", "flatness variance %"),
            new ProfileMetricInfo(ProfileMetric.FlatnessIec, "Flatness by ratio (IEC)", "flatness (IEC ratio)", "%", "flatness_iec", "flatness IEC %"),
            new ProfileMetricInfo(ProfileMetric.FlatnessCaxVariance, "Flatness by CAX variance", "flatness (CAX variance)", "", "flatness_cax_variance", "flatness CAX variance"),
            new ProfileMetricInfo(ProfileMetric.FlatnessCaxRatio, "Flatness by CAX ratio", "flatness (CAX ratio)", "", "flatness_cax_ratio", "flatness CAX ratio"),
            new ProfileMetricInfo(ProfileMetric.SymmetryCaxPoint, "Symmetry by CAX point difference", "symmetry (CAX point)", "%", "symmetry_point", "symmetry CAX point %"),
            new ProfileMetricInfo(ProfileMetric.SymmetryIec, "Symmetry by point ratio (IEC)", "symmetry (IEC ratio)", "%", "symmetry_iec", "symmetry IEC %"),
            new ProfileMetricInfo(ProfileMetric.SymmetryArea, "Symmetry by area", "symmetry (area)", "%", "symmetry_area", "symmetry area %"),
            new ProfileMetricInfo(ProfileMetric.SymmetryAreaIntegrated, "Symmetry by area, integrated", "symmetry (area, integrated)", "%", "symmetry_area_integrated", "symmetry area integrated %"),
            new ProfileMetricInfo(ProfileMetric.WedgeAngle, "Wedge angle at 10 cm deep", "wedge angle", "°", "wedge_angle", "wedge angle deg"),
        };

        /// <summary>
        /// The default set: the interpolated FWHM width, the CAX offset, flatness as (max - min) / (max + min) within 80% of
        /// the field (AAPM TG-45's equation 1) and symmetry as the largest point difference over the CAX dose (no report
        /// defines symmetry; TG-45, TG-142 and TG-198 test its change from baseline). The IEC metrics are the alternative. A wedged profile also has its wedge angle.
        /// </summary>
        public static IReadOnlyList<ProfileMetric> DefaultSet { get; } = new[]
        {
            ProfileMetric.FieldWidth, ProfileMetric.CaxOffset, ProfileMetric.FlatnessVariance, ProfileMetric.SymmetryCaxPoint,
            ProfileMetric.WedgeAngle,
        };

        public static ProfileMetricChoice Default { get; } = new(DefaultSet, IecBanding.FullField);
        public static ProfileMetricChoice All { get; } = new(Metrics.Select(m => m.Metric), IecBanding.FullField);

        private static ProfileMetricChoice _current = Default;

        /// <summary>The choice the plots and exports use; each window sets it from its settings, the command line from its options.</summary>
        public static ProfileMetricChoice Current
        {
            get => _current;
            set
            {
                ArgumentNullException.ThrowIfNull(value);
                if (value.Equals(_current)) return;
                _current = value;
                Changed?.Invoke();
            }
        }

        /// <summary><see cref="Current"/> changed: a window draws its figures again.</summary>
        public static event Action? Changed;

        public ProfileMetricChoice(IEnumerable<ProfileMetric> shown, IecBanding banding, bool aboutSessionCentre = false, bool detector = false)
        {
            ArgumentNullException.ThrowIfNull(shown);
            var set = shown.ToHashSet();
            Shown = Metrics.Select(m => m.Metric).Where(set.Contains).ToArray();
            Banding = banding;
            AboutSessionCentre = aboutSessionCentre;
            Detector = detector;
        }

        /// <summary>
        /// PM2: measured profiles' metrics about their session's field centre (<see cref="ProfileBatch.SessionCentres"/>)
        /// instead of the nominal CAX; off by default. Both are always taken, so this applies without running again.
        /// </summary>
        public bool AboutSessionCentre { get; }

        /// <summary>The figure's metrics box also names the detector (crcrewso, 2026-12-30); off by default. The exports always do.</summary>
        public bool Detector { get; }

        /// <summary>The chosen metrics, in the Settings tab's order.</summary>
        public IReadOnlyList<ProfileMetric> Shown { get; }
        public IecBanding Banding { get; }

        public IEnumerable<ProfileMetricInfo> ShownInfo => Shown.Select(Info);

        public static ProfileMetricInfo Info(ProfileMetric metric) => Metrics.First(m => m.Metric == metric);

        /// <summary>A metric's value in a report, the IEC two by this choice's banding; null when not taken.</summary>
        public double? Value(ProfileMetricsReport? report, ProfileMetric metric)
        {
            if (report is null) return null;
            bool half = Banding == IecBanding.HalfField && report.Banding != IecBanding.HalfField;
            double v = metric switch
            {
                ProfileMetric.FieldSize => report.FieldSizeMm,
                ProfileMetric.FieldWidth => report.FieldWidthMm,
                ProfileMetric.CaxOffset => report.CaxOffsetMm,
                ProfileMetric.FlatnessVariance => report.FlatnessByVariancePercent,
                ProfileMetric.FlatnessIec => half ? report.FlatnessByRatioIecHalfFieldPercent : report.FlatnessByRatioIecPercent,
                ProfileMetric.FlatnessCaxVariance => report.FlatnessByCaxVariance,
                ProfileMetric.FlatnessCaxRatio => report.FlatnessByCaxRatio,
                ProfileMetric.SymmetryCaxPoint => report.SymmetryByCaxPointDifferencePercent,
                ProfileMetric.SymmetryIec => half ? report.SymmetryByPointRatioIecHalfFieldPercent : report.SymmetryByPointRatioIecPercent,
                ProfileMetric.SymmetryArea => report.SymmetryByAreaPercent,
                ProfileMetric.SymmetryAreaIntegrated => report.SymmetryByAreaIntegratedPercent,
                ProfileMetric.WedgeAngle => report.WedgeAngleDegrees,
                _ => double.NaN,
            };
            return double.IsFinite(v) ? v : null;
        }

        /// <summary>How a value is written: 0.0 for sizes and the wedge angle, 0.00 for offsets and percentages, 0.0000 for the unitless ratios.</summary>
        public static string Format(ProfileMetric metric, double value) => value.ToString(metric switch
        {
            ProfileMetric.FieldSize or ProfileMetric.FieldWidth or ProfileMetric.WedgeAngle => "0.0",
            ProfileMetric.CaxOffset => "+0.00;-0.00;0.00",
            ProfileMetric.FlatnessCaxVariance or ProfileMetric.FlatnessCaxRatio => "0.0000",
            ProfileMetric.SymmetryCaxPoint or ProfileMetric.SymmetryArea or ProfileMetric.SymmetryAreaIntegrated => "+0.00;-0.00;0.00",
            _ => "0.00",
        }, CultureInfo.InvariantCulture);

        /// <summary>
        /// The command line's <c>--metrics</c>: <c>default</c>, <c>all</c>, or names separated by commas, each the
        /// enum name or the export column (<c>FieldWidth</c> or <c>field_width</c>).
        /// </summary>
        public static IReadOnlyList<ProfileMetric> Parse(string text)
        {
            ArgumentNullException.ThrowIfNull(text);
            string t = text.Trim();
            if (t.Equals("default", StringComparison.OrdinalIgnoreCase)) return DefaultSet;
            if (t.Equals("all", StringComparison.OrdinalIgnoreCase)) return All.Shown;
            var list = new List<ProfileMetric>();
            foreach (string part in t.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                var info = Metrics.FirstOrDefault(m => m.Metric.ToString().Equals(part, StringComparison.OrdinalIgnoreCase)
                    || m.Column.Equals(part, StringComparison.OrdinalIgnoreCase));
                if (info is null)
                    throw new FormatException($"Unknown profile metric \"{part}\"; known: default, all, " + string.Join(", ", Metrics.Select(m => m.Column)));
                list.Add(info.Metric);
            }
            return list;
        }

        /// <summary>For the settings line of an export: "field_width, cax_offset, ...; IEC banding full field".</summary>
        public override string ToString() =>
            (Shown.Count == 0 ? "none" : string.Join(", ", ShownInfo.Select(m => m.Column)))
            + (Shown.Any(m => m is ProfileMetric.FlatnessIec or ProfileMetric.SymmetryIec)
                ? "; IEC banding " + (Banding == IecBanding.HalfField ? "half-field (FauxPID's code)" : "full field (FauxPID's documentation)") : "");

        public override bool Equals(object? obj) => obj is ProfileMetricChoice o && o.Banding == Banding && o.AboutSessionCentre == AboutSessionCentre && o.Detector == Detector && o.Shown.SequenceEqual(Shown);
        public override int GetHashCode() => HashCode.Combine(Banding, Shown.Count);
    }
}
