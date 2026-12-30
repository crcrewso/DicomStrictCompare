using System.Globalization;
using DSC.Library.Checks;
using DSC.Library.Profiles;

namespace DSC.Shared;

/// <summary>
/// The hover text of each flag and note: what differs, which value is whose, and what it means (crcrewso, 2026-12-29:
/// "For grid mismatches I was finding it hard to see which was which").
/// </summary>
public static class CheckHover
{
    /// <summary>"Reference (E15V15)", or the side alone when its folder has no other name.</summary>
    public static string Side(string side, string? alias) =>
        string.IsNullOrWhiteSpace(alias) || string.Equals(alias.Trim(), side, StringComparison.OrdinalIgnoreCase) ? side : $"{side} ({alias.Trim()})";

    public static string For(HeaderFinding finding, string? reference, string? evaluated, bool identical = false)
    {
        ArgumentNullException.ThrowIfNull(finding);
        var lines = new List<string> { (finding.Level == CheckLevel.Flag ? "\u26A0 " : "") + Title(finding) };
        if (finding.Reference is { } r && finding.Evaluated is { } e)
        {
            lines.Add($"{Side("Reference", reference)}: {r}");
            lines.Add($"{Side("Evaluated", evaluated)}: {e}");
        }
        else if (finding.Detail is { } detail) lines.Add(detail);
        lines.Add(Meaning(finding));
        if (identical) lines.Add("The two doses are identical, byte for byte, so this changed nothing.");
        return string.Join(Environment.NewLine, lines);
    }

    /// <summary>A row's Checks cell: every finding in full; null, so no hover text, when there is nothing to say.</summary>
    public static string? ForRow(HeaderCheckResult? checks, string? reference, string? evaluated, bool identical)
    {
        if (checks is not { Findings.Count: > 0 })
            return identical ? "Every dose in the two grids is the same, so no test was needed: every point passes." : null;
        return string.Join(Environment.NewLine + Environment.NewLine, checks.Findings.Select(f => For(f, reference, evaluated, identical)));
    }

    /// <summary>A row's Edge check cell, from its text.</summary>
    public static string? ForEdges(string edgeCheck)
    {
        if (string.IsNullOrEmpty(edgeCheck)) return null;
        if (edgeCheck == "agree") return "In both doses, the field edges at 10 cm deep lie within 2 mm of the plan's jaws.";
        const string which = "Only static open photon fields at gantry and couch 0 are checked. The comparison itself is not affected.";
        if (edgeCheck.StartsWith("not checked", StringComparison.Ordinal)) return char.ToUpperInvariant(edgeCheck[0]) + edgeCheck[1..] + "." + Environment.NewLine + which;
        return edgeCheck.Replace("; ", Environment.NewLine, StringComparison.Ordinal) + Environment.NewLine
            + "Over 2 mm between a jaw, projected to 10 cm deep, and the dose's edge there: its 50% point, or the steepest fall of an FFF beam. The dose may not belong to this plan.";
    }

    /// <summary>A scan's Header cell: what its curve and its header disagree on; null when they agree.</summary>
    public static string? ForScan(ScanHeaderCheckResult check, string? fixNote = null)
    {
        var lines = new List<string>();
        if (check.Summary is { } s) { lines.Add(Sentence(s)); lines.Add(Pairing); }
        if (fixNote is not null) lines.Add(Sentence(fixNote));
        return lines.Count == 0 ? null : string.Join(Environment.NewLine, lines);
    }

    /// <summary>The same for a pair of scans, each named.</summary>
    public static string? ForScans(ScanHeaderCheckResult a, ScanHeaderCheckResult b, string? fixNoteA = null, string? fixNoteB = null)
    {
        var lines = new List<string>();
        if (a.Summary is { } x) lines.Add("Reference: " + x + ".");
        if (b.Summary is { } y) lines.Add("Evaluated: " + y + ".");
        if (lines.Count > 0) lines.Add(Pairing);
        if (fixNoteA is not null) lines.Add("Reference: " + fixNoteA + ".");
        if (fixNoteB is not null) lines.Add("Evaluated: " + fixNoteB + ".");
        return lines.Count == 0 ? null : string.Join(Environment.NewLine, lines);
    }

    /// <summary>A scan's Repeat cell: where and when it was measured again; null for the newest.</summary>
    public static string? ForRepeats(string? said, string? saidEvaluated = null)
    {
        if (said is null && saidEvaluated is null) return null;
        var lines = saidEvaluated is null && !said!.StartsWith("Reference", StringComparison.Ordinal) ? new List<string> { Sentence(said) }
            : new[] { said, saidEvaluated }.OfType<string>().Select(Sentence).ToList();
        lines.Add("It is still compared. Tick Newest only to leave outdated scans out.");
        return string.Join(Environment.NewLine, lines);
    }

    private const string Pairing =
        "Scans are paired by their headers, so this one may be paired wrongly. If the header is wrong, right-click the row to fix it.";

    private static string Sentence(string s) => char.ToUpperInvariant(s[0]) + s[1..] + ".";

    private static bool IsMlc(string check) => check.StartsWith("MLC", StringComparison.OrdinalIgnoreCase);

    private static string? Jaws(string check) => check.ToUpperInvariant() switch { "ASYMX" or "X" => "X jaws", "ASYMY" or "Y" => "Y jaws", _ => null };

    private static string Title(HeaderFinding f) => f.Check switch
    {
        "grid" => f.Grid switch
        {
            GridMismatchLevel.Resolution => "Dose grid spacing differs",
            GridMismatchLevel.Misaligned => "Dose grids don't line up",
            GridMismatchLevel.Extent => "Dose grids cover different regions",
            _ => "Dose grids differ",
        },
        "plan" => "Beam settings not checked",
        "energy" => "Beam energy differs",
        "radiation" => "Radiation type differs",
        "machine" => "Treatment machine's name differs",
        "wedges" => "Wedges differ",
        "blocks" => "Number of blocks differs",
        "SSD" or "MU" or "FFF" => f.Check + " differs",
        var c when Jaws(c) is { } jaws => jaws + " differ",
        var c when IsMlc(c) => "MLC leaves differ",
        var c => char.ToUpperInvariant(c[0]) + c[1..] + " differs",
    };

    private static string Apart(double limit, string unit) => string.Create(CultureInfo.InvariantCulture, $"Marked when more than {limit}{unit} apart.");

    private static string Meaning(HeaderFinding f)
    {
        string mm = Apart(PlanCheck.PositionToleranceMm, " mm"), degrees = Apart(PlanCheck.AngleToleranceDegrees, "°");
        const string fields = "The doses may not be of the same field.";
        return f.Check switch
        {
            "grid" => f.Grid switch
            {
                GridMismatchLevel.Resolution => "Spacing in x, y and z. "
                    + "The strict test compares at the coarser grid's points, gamma at the reference's. In steep gradients the spacing alone can fail points. "
                    + string.Create(CultureInfo.InvariantCulture, $"Marked from {GridMismatch.SignificantRatio}x apart on any axis."),
                GridMismatchLevel.Misaligned => "The dose between points is interpolated, which matters most in steep gradients.",
                GridMismatchLevel.Extent => "The spacing and points are the same. Only the region both grids cover is compared.",
                _ => "",
            },
            "heterogeneity correction" => "What each file says about tissue density. IMAGE: taken from the images. ROI_OVERRIDE: set by hand for at "
                + "least one structure. WATER: all taken as water. It doesn't say whether the dose changed.",
            "dose units" => "GY is absolute dose; RELATIVE is a fraction of some reference. The two can't be compared point by point.",
            "dose type" => "PHYSICAL is absorbed dose; EFFECTIVE is weighted for its biological effect.",
            "dose summation" => "What each dose adds up: one BEAM, or a whole PLAN, for example. Different sums aren't the same dose.",
            "plan" => "Energy, MU, jaws, MLC, angles and the rest were not compared, so a different field would not be noticed.",
            "machine" => "Described only: a beam model often has another name on another system.",
            "MU" => "Dose follows MU, so a difference in MU is a difference in dose. " + Apart(PlanCheck.MonitorUnitTolerance, " MU"),
            "energy" => "In MV for photons, MeV for electrons. " + fields,
            "FFF" => "Whether the beam is flattening filter free. " + fields,
            "radiation" or "applicator" or "wedges" or "blocks" => fields,
            "gantry" or "collimator" or "couch" => (f.Check == "gantry" ? "For an arc, where it starts. " : "") + degrees,
            "isocentre" => "x, y and z in mm. " + mm,
            "SSD" => mm,
            var c when c.StartsWith("block ", StringComparison.Ordinal) => "The block's shape. " + mm,
            var c when Jaws(c) is not null || IsMlc(c) => "At the first control point. " + mm,
            _ => "",
        };
    }
}

/// <summary>One plan pair's line on the Plans tab, and its hover text.</summary>
public sealed record PlanFindingLine(string Text, string Hover)
{
    public override string ToString() => Text;
}
