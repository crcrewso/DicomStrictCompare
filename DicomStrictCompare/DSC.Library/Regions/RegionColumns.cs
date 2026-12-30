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

        /// <summary>
        /// A pair's regions in a few words, for a table cell: "pass"; "fail: penumbra +2.60 mm, tail -3.40% of max", naming
        /// each failing region with its worst value; "not judged" when nothing could be; blank when the regions leave the
        /// pair alone (an electron beam, a pair that wasn't compared).
        /// </summary>
        public static string Summary(RegionReport? report)
        {
            if (report is null) return "";
            string verdict = report.Verdict != RegionVerdict.Fail ? Word(report.Verdict)
                : "fail: " + string.Join(", ", report.Regions.Where(r => r.Verdict == RegionVerdict.Fail).Select(Short));
            return verdict + EdgesLeftOut(report);
        }

        /// <summary>
        /// ", one edge not judged" after a verdict that doesn't cover both, as "pass" for half a profile misleads (crane,
        /// 2026-12-30: a scan cut inside its edge); blank when both were judged, or nothing was.
        /// </summary>
        private static string EdgesLeftOut(RegionReport report) => report.Verdict == RegionVerdict.NotJudged ? "" : report.EdgesJudged switch
        {
            (false, false) => ", neither edge judged",
            (true, false) or (false, true) => ", one edge not judged",
            _ => "",
        };

        /// <summary>"by region: " and the notes, for the line of a pair's details; null when there are none.</summary>
        public static string? Notes(RegionReport? report) => report is { Notes.Count: > 0 } ? "by region: " + string.Join("; ", report.Notes) : null;

        /// <summary>One region's worst value with its name and unit: "penumbra +2.60 mm", "high dose -3.10%".</summary>
        public static string Short(RegionResult region)
        {
            ArgumentNullException.ThrowIfNull(region);
            string value = region.Worst is { } w ? w.ToString("+0.00;-0.00;0.00", CultureInfo.InvariantCulture) : "-";
            return region.Region switch
            {
                CurveRegion.HighDose => $"high dose {value}%",
                CurveRegion.Shoulder => $"shoulder {value}%",
                CurveRegion.Penumbra => $"penumbra {value} mm",
                CurveRegion.LowDoseTail => $"tail {value}% of max",
                CurveRegion.BeyondTail => $"beyond the tail {value}% of max",
                CurveRegion.Buildup => $"build-up {value} mm",
                _ => value,
            };
        }

        /// <summary>
        /// The lines a figure's box gives a pair's regions: the report and its verdict, with any edge it leaves out, then each region that has points,
        /// with the limit it is judged against or "not judged".
        /// </summary>
        public static IReadOnlyList<string> BoxLines(RegionReport? report)
        {
            if (report is null) return Array.Empty<string>();
            var lines = new List<string> { $"by region ({report.Preset.Name}): {Word(report.Verdict)}" };
            if (report.Verdict != RegionVerdict.NotJudged && report.EdgesJudged is { } judged && !(judged.Low && judged.High))
                lines.Add(!judged.Low && !judged.High ? "  neither edge judged" : $"  {(judged.Low ? "high" : "low")}-position edge not judged");
            if (report.Notes.Contains(CurveRegions.TooSmall)) lines.Add("  no high-dose region: field too small");
            foreach (var r in report.Regions.Where(r => r.Points > 0 && r.Region != CurveRegion.BeyondTail))
                lines.Add("  " + Short(r) + (r.Limit is { } l
                    ? " (limit " + l.Judged.ToString("0.##", CultureInfo.InvariantCulture) + (r.Verdict == RegionVerdict.Fail ? ": fail)" : ")")
                    : " (not judged)"));
            return lines;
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
