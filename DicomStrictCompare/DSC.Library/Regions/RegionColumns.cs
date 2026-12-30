using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace DSC.Library.Regions
{
    /// <summary>
    /// The export's columns for a pair's regions (D54), in one place so the two scans exports say the same thing: the
    /// Doses vs scans file names its columns in snake case, the Scans vs scans file in words.
    /// </summary>
    public static class RegionColumns
    {
        private static readonly (string Snake, string Words)[] Names =
        {
            ("region_preset", "Regions by"),
            ("region_verdict", "Region verdict"),
            ("high_dose_max_percent", "High dose max % of local"),
            ("high_dose_mean_percent", "High dose mean % of local"),
            ("high_dose_verdict", "High dose verdict"),
            ("penumbra_max_mm", "Penumbra max mm"),
            ("penumbra_verdict", "Penumbra verdict"),
            ("edge_shift_low_side_mm", "Edge shift low side mm"),
            ("edge_shift_high_side_mm", "Edge shift high side mm"),
            ("tail_max_percent_of_max", "Tail max % of maximum"),
            ("tail_verdict", "Tail verdict"),
            ("shoulder_max_percent", "Shoulder max % of local"),
            ("buildup_max_mm", "Build-up max mm"),
            ("region_notes", "Region notes"),
        };

        /// <summary>The headings as the Doses vs scans results file writes them.</summary>
        public static IReadOnlyList<string> Snake { get; } = Names.Select(n => n.Snake).ToArray();

        /// <summary>The headings as the Scans vs scans results file writes them.</summary>
        public static IReadOnlyList<string> Words { get; } = Names.Select(n => n.Words).ToArray();

        /// <summary>
        /// One row's cells, in the headings' order. With no report (a pair that wasn't compared, an electron beam) every
        /// cell is empty but the notes, which say why.
        /// </summary>
        public static IReadOnlyList<string> Cells(RegionReport? report, string? notJudged)
        {
            if (report is null)
                return Names.Select(n => n.Snake == "region_notes" ? notJudged ?? "" : "").ToArray();

            static string Number(double? v, string format) => v is { } x ? x.ToString(format, CultureInfo.InvariantCulture) : "";
            static string Verdict(RegionResult? r) => r is null || r.Points == 0 ? "" : Word(r.Verdict);
            RegionResult? high = report[CurveRegion.HighDose], shoulder = report[CurveRegion.Shoulder], penumbra = report[CurveRegion.Penumbra],
                tail = report[CurveRegion.LowDoseTail], buildup = report[CurveRegion.Buildup];
            double? Shift(int side) => report.Edges.Count > side ? report.Edges[side].ShiftMm : null;

            return new[]
            {
                report.Preset.Name,
                Word(report.Verdict),
                Number(high?.Worst, "0.00"), Number(high?.Mean, "0.00"), Verdict(high),
                Number(penumbra?.Worst, "0.00"), Verdict(penumbra),
                Number(Shift(0), "0.00"), Number(Shift(1), "0.00"),
                Number(tail?.Worst, "0.00"), Verdict(tail),
                Number(shoulder?.Worst, "0.00"),
                Number(buildup?.Worst, "0.00"),
                string.Join("; ", report.Notes),
            };
        }

        /// <summary>"pass", "fail" or "not judged".</summary>
        public static string Word(RegionVerdict verdict) => verdict switch
        {
            RegionVerdict.Pass => "pass",
            RegionVerdict.Fail => "fail",
            _ => "not judged",
        };
    }
}
