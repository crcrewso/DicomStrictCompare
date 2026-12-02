using System;
using System.Collections.Generic;
using System.Linq;
using DSC.Library.Results.DICOM;

namespace DSC.Library.Checks
{
    /// <summary>A note is described on the row; a flag also highlights it, because it changes what the row's numbers mean.</summary>
    public enum CheckLevel
    {
        Note,
        Flag,
    }

    /// <summary>One thing the two sides of a pair disagree on, read from the RT Dose and RT Plan headers.</summary>
    public sealed record HeaderFinding(string Check, CheckLevel Level, string Text)
    {
        /// <summary>
        /// The checks a plan sets once for all its fields: the dose grid and the heterogeneity correction (crcrewso,
        /// 2026-11-30, D46). A window shows them once per plan pair rather than on every row.
        /// </summary>
        public static readonly IReadOnlySet<string> PlanLevelChecks = new HashSet<string> { "grid", "heterogeneity correction" };

        public bool IsPlanLevel => PlanLevelChecks.Contains(Check);

        public override string ToString() => Text;
    }

    /// <summary>Every finding for a pair, flags first, plus the grid grading it was built from.</summary>
    public sealed record HeaderCheckResult(IReadOnlyList<HeaderFinding> Findings, GridMismatch Grid)
    {
        public bool Flagged => Findings.Any(f => f.Level == CheckLevel.Flag);

        /// <summary>"agree", or the findings joined by "; ", flags first.</summary>
        public string Summary => Findings.Count == 0 ? "agree" : string.Join("; ", Findings.Select(f => f.Text));

        /// <summary>
        /// The same findings, every one a note: for a pair whose grids were byte identical, where no difference in the
        /// headers changed the dose (crcrewso, 2026-11-30: flags "noisy and losing value").
        /// </summary>
        public HeaderCheckResult AsNotes() => this with { Findings = Findings.Select(f => f with { Level = CheckLevel.Note }).ToList() };

        /// <summary>The checks that flagged, e.g. "grid", "MU".</summary>
        public IEnumerable<string> FlaggedChecks => Findings.Where(f => f.Level == CheckLevel.Flag).Select(f => f.Check).Distinct();

        public override string ToString() => Summary;
    }

    /// <summary>
    /// The header checks for a matched pair, so a setting that differs is seen before the pass rate is read
    /// (crcrewso, 2026-11-29). Nothing here touches voxels.
    /// <list type="bullet">
    /// <item><b>Flag:</b> grid spacing 1.5x apart or more (<see cref="GridMismatch"/>); heterogeneity correction; dose
    /// units, type and summation; any beam setting <see cref="PlanCheck"/> finds different (MU, energy, jaws, MLC,
    /// angles, wedges, applicator, isocentre, SSD...).</item>
    /// <item><b>Note:</b> grid extent, offset and smaller spacing changes; the treatment machine's name, which differs
    /// whenever a beam model moves to another machine; a plan that could not be checked.</item>
    /// </list>
    /// </summary>
    public static class HeaderChecks
    {
        /// <summary>PlanCheck settings that are described, not flagged.</summary>
        public static readonly IReadOnlyCollection<string> NotedPlanSettings = new[] { "machine" };

        public static HeaderCheckResult For(RTDoseWithPlan source, RTDoseWithPlan target)
        {
            if (source is null) throw new ArgumentNullException(nameof(source));
            if (target is null) throw new ArgumentNullException(nameof(target));
            var findings = new List<HeaderFinding>();

            var grid = GridMismatch.Of(source.Dose, target.Dose);
            if (grid.Level != GridMismatchLevel.None)
                findings.Add(new HeaderFinding("grid", grid.Significant ? CheckLevel.Flag : CheckLevel.Note, "grid " + grid.Description));

            string sh = Correction(source.Dose), th = Correction(target.Dose);
            // A note, not a flag (crcrewso, 2026-11-30): the tag records an HU override but not a material one, so it
            // neither shows nor rules out a difference in the calculation.
            if (!string.Equals(sh, th, StringComparison.Ordinal))
                findings.Add(new HeaderFinding("heterogeneity correction", CheckLevel.Note, $"heterogeneity correction {sh} vs {th}"));

            var s = DoseDescription.Of(source.Dose);
            var t = DoseDescription.Of(target.Dose);
            Differ(findings, "dose units", s.Units, t.Units);
            Differ(findings, "dose type", s.DoseType, t.DoseType);
            Differ(findings, "dose summation", s.SummationType, t.SummationType);

            var plan = PlanCheck.Compare(source, target);
            if (!plan.Checked)
                findings.Add(new HeaderFinding("plan", CheckLevel.Note, plan.Summary));
            foreach (var d in plan.Differences)
                findings.Add(new HeaderFinding(d.Setting, NotedPlanSettings.Contains(d.Setting) ? CheckLevel.Note : CheckLevel.Flag, d.ToString()));

            return new HeaderCheckResult(findings.OrderByDescending(f => f.Level).ToList(), grid);
        }

        /// <summary>The values in a fixed order, so "ROI_OVERRIDE\IMAGE" equals "IMAGE\ROI_OVERRIDE"; "not stated" when absent.</summary>
        private static string Correction(RTDoseResult dose)
        {
            var values = dose.TissueHeterogeneityCorrection.Where(v => v.Length > 0).Select(v => v.ToUpperInvariant())
                .Distinct().OrderBy(v => v, StringComparer.Ordinal).ToArray();
            return values.Length == 0 ? "not stated" : string.Join("\\", values);
        }

        private static void Differ(List<HeaderFinding> findings, string what, string? a, string? b)
        {
            if (!string.Equals(a ?? "", b ?? "", StringComparison.OrdinalIgnoreCase))
                findings.Add(new HeaderFinding(what, CheckLevel.Flag, $"{what} {a ?? "not stated"} vs {b ?? "not stated"}"));
        }
    }
}
