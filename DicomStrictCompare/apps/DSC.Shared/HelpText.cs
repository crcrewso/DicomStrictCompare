using DSC.Library.Comparing;

namespace DSC.Shared;

/// <summary>
/// One engine in the Settings tab's list: the setting it stands for, a plain name, and what it does. The setting keeps
/// its code name (<see cref="ComparerKind"/>) in settings.json, so files saved before these names still load.
/// </summary>
public sealed record EngineChoice(ComparerKind Kind, string Label, string Description)
{
    public override string ToString() => Label;

    /// <summary>Every engine, in the list's order: the hand-written original first.</summary>
    public static IReadOnlyList<EngineChoice> All { get; } = new[]
    {
        new EngineChoice(ComparerKind.HandWritten, "Hand-written original (slow, for checking)",
            "The original comparison, written and validated by hand, and kept easy to understand: it tests every point of the grid, "
            + "one after another, on one CPU thread. The slowest engine, and the one every other engine is tested against, so use it "
            + "to check a result. Several pairs can still run at once (Threads)."),
        new EngineChoice(ComparerKind.SingleThread, "Processor, one thread per pair",
            "The original's rules, one CPU thread for each pair, skipping the points that can't reach the threshold: only the box "
            + "around the reference dose above it is visited. Several pairs run at once (Threads). Gives the original's counts exactly."),
        new EngineChoice(ComparerKind.MultiThread, "Processor, several threads per pair",
            "The same, with each pair split across several CPU threads (Threads). Gives the original's counts exactly."),
        new EngineChoice(ComparerKind.OpenCl, "Graphics card",
            "The original's rules on the graphics card, written directly in OpenCL, the programming interface most graphics "
            + "cards' drivers provide. Gives the original's counts exactly in double; GPU float may differ on a few points "
            + "in millions."),
    };

    public static EngineChoice For(ComparerKind kind) => All.First(c => c.Kind == kind);

    /// <summary>The engine a run used, by its name in the list, with its threads or its card.</summary>
    public static string Line(ComparerKind kind, DoseComparer engine) => For(kind).Label + engine switch
    {
        MultiThreadComparer m => $": {m.Threads} threads",
        DSC.Library.Comparing.Gpu.OpenClComparer c => $": {c.DeviceName}, {c.Precision.ToString().ToLowerInvariant()}",
        _ => "",
    };
}

/// <summary>
/// The windows' hover text, in one place so both say the same thing (crcrewso, 2026-11-17: hover and help text "that
/// makes sense for things like what 'HandWritten' or ILGPU mean"). Written for physicists, not developers.
/// </summary>
public static class HelpText
{
    // ---- criteria ----
    public const string Tolerance =
        "The dose-difference criterion, in percent: of the global reference dose, or of the reference dose at each point (local).";
    public const string Distance =
        "The distance-to-agreement (DTA) criterion, in mm. A point outside the dose difference still passes if the evaluated dose lies between "
        + "the lowest and highest reference doses found this far away along each axis. For gamma, the distance criterion.";
    public const string Threshold =
        "The low-dose threshold: points where the reference dose is below this percentage of the global reference dose aren't compared.";
    public const string Global =
        "What the dose difference is a percentage of: the global reference dose (TG-218's recommendation), or the reference dose at each point (local).";
    public const string Gamma =
        "Ticked: a gamma index at this dose and distance (the pymedphys method); a point passes when gamma is 1 or less. "
        + "Not ticked: the strict test, TG-218's composite test: the dose difference first, then whether the evaluated dose "
        + "lies between the reference doses at the DTA distance along each axis (a fast stand-in for a DTA search). TG-218 "
        + "notes that gamma is slightly more forgiving than the composite test.";
    public const string AppliesTo =
        "Which beams this criterion compares (photons, electrons, or both), by the reference plan's radiation type. A pair with no reference plan is compared only by Photons and electrons. "
        + "When every criterion applies to one modality, the other's doses are left out before pairing: not paired, checked or listed as unpaired, and the summary counts them.";
    public const string Maximum =
        "What the threshold and a global dose difference are percentages of. Nothing is rescaled.\n"
        + "Volume maximum: the reference grid's highest dose.\n"
        + "CAX maximum: the highest dose on the central axis or, for an arc, the dose at the isocentre; either is the mean of "
        + "3 × 3 voxels. The volume maximum is used instead when there's no plan, the jaws are over 10 mm off centre, or a static "
        + "beam isn't at gantry and couch 0.\n"
        + "Each result row says which was used.";
    public const string GpuFloat =
        "For the graphics-card engine only (Engine, above). Many graphics cards run double precision far slower than "
        + "float, for example NVIDIA GeForce RTX 20 and 30 series. Float may differ from the original on a few points in "
        + "millions; double matches it exactly.";
    /// <summary>The check box's text on the Settings tab, where GPU float has been since 2026-11-17.</summary>
    public const string GpuFloatLabel = "Float on the graphics card (unticked: double)";
    /// <summary>The Settings tab's note above it: unlike the machine settings, it can change counts.</summary>
    public const string GpuFloatSection =
        "For the graphics-card engine only. Float is much faster on many cards but may differ from the original on a "
        + "few points in millions, so it can change counts. It is kept with this tab's other settings.";

    // ---- dose versus dose results ----
    public const string Key = "The reference and evaluated doses this row compares, by the key they were matched on.";
    public const string Criterion = "This row's criterion: dose / distance / threshold, global or local, and gamma.";
    public const string Ambiguous =
        "\"worst of N\" when N doses on the other side matched this key: every pairing was compared and this row is the "
        + "worst (a pairing that couldn't be compared first, then the lowest pass rate).";
    public const string MaximumUsed = "The global reference dose used: the CAX maximum, the isocentre dose for an arc, or the volume maximum and why.";
    public const string EdgeCheck =
        "Whether the dose's field agrees with its plan's jaws: at 10 cm depth the 50% points, or the steepest fall of an "
        + "FFF beam, should lie within 2 mm of the jaws. Checked only for static open photon fields at gantry and couch 0, not wedged or MLC-shaped.";
    public const string Checks =
        "What the two sides' headers and plans disagree on, before any dose is compared, led by \"identical, byte for "
        + "byte\" when the two grids are. Marked \u26A0 and coloured by kind: "
        + "grid spacing 1.5x apart or more on any axis (the pair is compared on the coarser grid); dose units, type or "
        + "summation; any beam setting (MU, energy, jaws, MLC, angles, wedges, applicator, isocentre, SSD). Described "
        + "only: grid extent, offset and smaller spacing changes, heterogeneity correction (e.g. a structure density "
        + "override on one side only), the machine's name, and a plan that could not be checked.";
    public const string OnlyFlaggedLabel = "Only flagged rows";
    public const string OnlyFlagged = "Show only the rows a header check flagged (\u26A0 in the Checks column).";
    public const string Compared =
        "Points evaluated: those at or above the threshold. For a pair whose grids are identical byte for byte, every "
        + "voxel, since every voxel was evaluated (the Checks column says so) and no engine ran.";
    public const string Failed = "Evaluated points that failed.";
    public const string PassRateDoses = "Pass rate: passed points as a percentage of evaluated points (100 less the failed percentage).";
    public const string PassRate = "Pass rate: passed points as a percentage of evaluated points.";
    public const string ScansLayout =
        "Where the scans tabs' table goes around the figure: above, left, right or below. Above or below, the curves and the "
        + "points sit side by side, to see more of each row. Both scans tabs follow it. Saved plot files keep the figure as "
        + "it is with the table at the side. Kept with the settings.";
    public const string ProfileMetricsSection =
        "Which profile metrics the scans tabs' plots and exports show, for both curves of a pair. The comparison computes "
        + "them all, so a change shows at once. The default set: field width, CAX offset, flatness by "
        + "variance, symmetry by CAX point difference and, for a wedged profile, its wedge angle. CPQR's and TG-142's routine test is beam profile constancy (the "
        + "Constancy column); flatness and symmetry are here for those who work to them. The same choice is on the Settings tab, "
        + "which says what each default is.";
    /// <summary>The Settings tab's fuller account of the profile metrics and their defaults (crcrewso, 2026-12-04).</summary>
    public const string ProfileMetricsSettings =
        "Which profile metrics the scans tabs' figures and exports show, for both curves of a pair. The same choice is behind "
        + "Profile metrics… beside each scans tab's export: a tick in any of the three places shows in all of them, in the "
        + "figures at once and in the next export, with no run, since the comparison computes every metric. Kept with the "
        + "settings.\n\n"
        + "Ticked by default: Field width (FWHM), interpolated between samples so a sub-millimetre edge shift shows; CAX "
        + "offset, the field centre less the central axis, in half-sample steps; Flatness by variance, (max - min) / "
        + "(max + min) × 100 over the central 80% of the field, AAPM TG-45's equation 1; and Symmetry by CAX point "
        + "difference, the largest difference between mirrored points over the CAX dose, × 100. No report read defines "
        + "symmetry: TG-45, TG-142 and TG-198 test its change from baseline. A wedged profile also has its Wedge angle at "
        + "10 cm deep.\n\n"
        + "Not ticked by default: Field width, to the sample (FauxPID's count of whole samples); Flatness by ratio and "
        + "Symmetry by point ratio (IEC), as FauxPID gives them, ratios where 100 is perfect; Flatness by CAX variance and by CAX ratio; and "
        + "Symmetry by area, summed and integrated. IEC region by half-field, off by default, bands the two IEC metrics as FauxPID's code does "
        + "instead of as its documentation states.\n\n"
        + "CPQR's and TG-142's routine test is beam profile constancy (the Constancy column); flatness and symmetry are here "
        + "for those who work to them. DSC.Profiles takes --metrics default, all, or names. Reset all settings to default "
        + "puts these defaults back. The metrics are ported from FauxPID.";
    public const string ProfileMetricsButton =
        "Which profile metrics the plots and exports show, for both scans tabs. Kept with the settings.";
    public const string IecHalfFieldLabel = "IEC region by half-field, as FauxPID's code does";

    public const string MetricsAboutSessionCentreLabel = "Measured metrics about the session's field centre";

    public const string DepthOffsetsSection =
        "A fixed depth offset in mm for each detector and beam, added to every measured scan's depth as it is read, before "
        + "the scans tabs compare it: negative moves it toward the surface, as for a cylindrical chamber's effective point of "
        + "measurement (TG-51 uses -0.6 r for photons and -0.5 r for electrons, r the cavity radius). Cylindrical (thimble) "
        + "chambers and diodes only, by the scan's detector; plane-parallel chambers and arrays are left as they are. Doses vs scans "
        + "moves depth doses and reads each profile's dose at its offset depth (listed at its nominal depth); Scans vs scans "
        + "moves depth doses only. On top of anything the tank "
        + "software already applied, so leave 0 where it did. Each moved scan says so in its notes; at most 10 mm either way.";
    public const string MetricsDetectorLabel = "Detector, in the figure's metrics box";
    public const string MetricsDetector = "Names the scan's detector in the metrics box of the Doses vs scans and Scans vs scans figures, depth doses too; both scans' "
        + "when they differ. The tables and exports always have a detector column.";
    public const string ProfileLegendLabel = "Show the profile figures' legend (file names and colours)";
    public const string ProfileLegend =
        "The legend of file names and colours on the Graphs, Doses vs scans and Scans vs scans figures, on screen and in "
        + "saved images. Unticked, the curves keep their colours (measured blue, calculated orange) without the names. "
        + "Also on each figure's right-click menu. Kept with the settings.";

    public const string MetricsAboutSessionCentre =
        "Unticked, every metric is taken about the nominal central axis, so a tank set up off-centre reads as asymmetry "
        + "and CAX offset. Ticked, a measured profile's metrics are taken about its session's field centre: the median FWHM "
        + "midpoint of the session's crossplane, or inplane, profiles (same file and detector). One shift per "
        + "session and axis, the same for every profile in it, so a field off the others' centre still shows its own "
        + "CAX offset. A calculated dose stays on its nominal axis. Both are always taken; this chooses which is shown.";
    public const string IecBanding =
        "The region the two IEC metrics use. Unticked, the full field, as FauxPID's documentation states it "
        + "(fields up to 10 cm less 2 cm, up to 30 cm 80%, larger less 6 cm). Ticked, each half-field banded on its own, "
        + "as FauxPID's code does, which matches its numbers.";

    /// <summary>A profile metric's hover text.</summary>
    public static string ProfileMetric(DSC.Library.Profiles.ProfileMetric metric) => metric switch
    {
        DSC.Library.Profiles.ProfileMetric.FieldSize =>
            "Field width as FauxPID counts it: from the first to the last sample above half the central-axis (CAX) dose, plus one "
            + "sample spacing. It moves in whole samples, so a shift smaller than the scan step doesn't show. Projected to the "
            + "nominal plane (100 cm from the source).",
        DSC.Library.Profiles.ProfileMetric.FieldWidth =>
            "Field width (FWHM), interpolated between samples (pylinac's Field Width): sees sub-sample edge shifts. Projected to the "
            + "nominal plane (100 cm from the source). The 50% level is of the CAX dose, not the maximum, which differs for FFF "
            + "and wedged fields.",
        DSC.Library.Profiles.ProfileMetric.CaxOffset => "Beam centre (the midpoint of the outermost samples above 50%) minus the central axis (CAX), in mm. "
            + "It moves in half-sample steps.",
        DSC.Library.Profiles.ProfileMetric.FlatnessVariance =>
            "(max - min) / (max + min) × 100 over the central 80% of the field: AAPM TG-45's equation 1. DSC's field is between the "
            + "points at 50% of the CAX dose, and its 80% is centred on the axis; TG-45's on the profile.",
        DSC.Library.Profiles.ProfileMetric.FlatnessIec => "max / min × 100 over a region that depends on the field size, as FauxPID gives it for IEC. 100 is perfect; larger is worse.",
        DSC.Library.Profiles.ProfileMetric.FlatnessCaxVariance => "(max - min) / CAX over the whole field (Sun Nuclear's CAX variance).",
        DSC.Library.Profiles.ProfileMetric.FlatnessCaxRatio => "max / CAX over 90% of the field (Sun Nuclear's CAX ratio).",
        DSC.Library.Profiles.ProfileMetric.SymmetryCaxPoint =>
            "The largest difference between two points mirrored about the axis, over the CAX dose, x 100, within 80% of the "
            + "field: the CAX point difference (Sun Nuclear's name). No report defines symmetry; TG-45, TG-142 and TG-198 test "
            + "its change from baseline. Negative: the right side is higher.",
        DSC.Library.Profiles.ProfileMetric.SymmetryIec => "Higher / lower × 100 for the mirrored pair with the largest difference, over the same region as Flatness by ratio (IEC). 100 is perfect; larger is worse.",
        DSC.Library.Profiles.ProfileMetric.SymmetryArea =>
            "The difference of the two halves' areas over their sum, × 200, within 80% of the field (Sun Nuclear's area symmetry, "
            + "as FauxPID sums it: one value per sample, so it is wrong on unevenly stepped scans; see the integrated one).",
        DSC.Library.Profiles.ProfileMetric.SymmetryAreaIntegrated =>
            "As Symmetry by area, with each half's area integrated over position between the interpolated 50% edges, so the "
            + "sample spacing doesn't matter. Use it for scans stepped unevenly. Negative: the left side is higher.",
        DSC.Library.Profiles.ProfileMetric.WedgeAngle =>
            "A wedged photon profile's angle as if it had been scanned at 10 cm deep: its slope across the central half of the "
            + "field over the depth dose's fall at 10 cm. For dynamic wedges at 6, 10 and 15 MV, 10 x 10 to 20 x 20 cm, SSD 100 cm, the "
            + "fall and the depth correction come from simulated wedges. Otherwise the session's own depth dose is used, "
            + "with no depth correction. A real EDW reads below its name: about 26° for 30° at 10 x 10. Not taken under "
            + "10 x 10 cm. The notes say which way was used and the header's angle.",
        _ => "",
    };
    /// <summary>A match mode's hover text.</summary>
    public static string MatchHelp(DSC.Library.Matching.DoseMatchStrategy strategy) => strategy switch
    {
        DSC.Library.Matching.DoseMatchStrategy.PlanUidAndBeamName => MatchByPlanUid,
        DSC.Library.Matching.DoseMatchStrategy.PlanLabelAndBeamName => MatchByPlanLabel,
        DSC.Library.Matching.DoseMatchStrategy.Identifier => MatchByPatient,
        DSC.Library.Matching.DoseMatchStrategy.BeamParameters => MatchByParameters,
        _ => "",
    };
    public const string Theme = "Light or dark colours, or the system's choice. Saved with the other settings.";
    public const string CompactView = "Slightly smaller text and about half the white space, so more rows fit on a smaller monitor. "
        + "On by default; saved with the other settings. A window under 1200 × 780 always uses it.";
    public const string CompactForSize = "In use now: the standard view needs a window of at least 1200 × 780.";
    public const string StartWhereLeftOff = "Start with each tab's folders, names, criteria, Plan label filter and Skip folders, and the window's size, as they were at the last run or "
        + "when the window was closed. Unticked, they start afresh and what was kept is forgotten: the choice for a login several people share. "
        + "A window opened with command-line options always starts afresh.";
    public const string ResetSettings = "Every setting on this tab back to its default (Float on the graphics card off), and each tab's names, criteria, Plan label filter and Skip folders. The folders stay. Saved at once.";
    public const string PassRateSetting = "The pass rate limit: a pair passes when at least this percentage of its evaluated points pass; 100 asks for every "
        + "point. TG-218 calls such a limit a tolerance limit; its 95% is for gamma 3%/2 mm/10%, global, in IMRT QA, not for this test.";
    public const string MaxGammaDoses =
        "The largest gamma index found (gamma criteria only). To save time the search stops at 1.1, so 1.1 means 1.1 or "
        + "more, and stops at a point once it passes, so a value of 1 or less is an upper bound.";
    public const string ReferenceMu = "Monitor units of the reference plan's beam.";
    public const string EvaluatedMu = "Monitor units of the evaluated plan's beam. A difference from the reference suggests the doses weren't planned alike.";
    public const string Seconds = "Seconds this pair took. Each pair is loaded once for all its criteria, so its rows share the time.";
    public const string Failure = "Error: why the pair couldn't be compared, when it couldn't.";

    // ---- settings ----
    public const string Engine =
        "How the comparison is computed. Every engine applies the same rules and gives the hand-written original's counts; they differ "
        + "in speed and in the hardware they use. The line below describes the one chosen.";
    public const string Threads =
        "CPU threads, for every tab, the 3D viewer and saving plots. Processor, several threads per pair, splits each pair across them. The original and Processor, one thread "
        + "per pair, compare up to that many pairs at once, the graphics card up to 2. The recommended count is one per full-speed core, leaving out hyper-threads (SMT) and low-power E-cores.";
    public const string PairsAtOnce =
        "Pairs compared at the same time. 0 chooses from free memory: as many as half of it holds, leaving room for one reader "
        + "and the held pairs, up to the thread count (2 for several threads per pair and for the graphics card).";
    public const string TargetBoxOnly =
        "Read each evaluated dose only where the comparison and the field-edge check look, not the whole grid. A pair with a "
        + "gamma criterion is read whole. The counts are the same either way; it saves memory and time.";
    public const string Readers =
        "Dose files read ahead, at once, while others are being compared; fewer if memory is short. 0 has each comparison read its own pair.";
    public const string Held =
        "Pairs read ahead and waiting to be compared, when Readers is above 0. Each waiting pair holds two grids in memory, "
        + "so fewer are held if memory is short.";

    // ---- doses versus scans ----
    public const string ScanTest =
        "Gamma: the gamma index along the scan (the pymedphys method); a point passes when gamma is 1 or less. "
        + "Strict: this program's dose comparison along the scan; a point passes on dose difference, else if the reference's "
        + "doses within the distance bracket the other curve's dose. With distance 0, a dose difference only.";
    public const string ScanReference =
        "The reference curve: its points are the ones evaluated, and the dose difference and threshold are percentages of its maximum. "
        + "The scan or the dose, by their aliases. The result can change with the choice (TG-218 §2).";
    public const string ScanPoints = "Points passed / points evaluated.";
    public const string ScanMaxGamma = "The largest gamma index found (gamma test only).";
    public const string ScanOutcome =
        "pass: at least Pass rate limit % of the evaluated points passed. fail: fewer did, or none could be evaluated. not compared: and why.";
    public const string ScanRegions =
        "A preview. The pair by region, beside the outcome and without changing it: the reference curve's points sorted into "
        + "high dose (the central 80% of the field, at least 5 mm inside the 50% edge), penumbra (from the 80% point to 8 mm past the edge) and "
        + "low-dose tail (from there to 5 cm past the edge), each judged against MPPG 5.b: 2% of local dose, 2 mm, 3% of the maximum. "
        + "\"fail\" names each region that fails with its worst value; \"one edge not judged\" means a curve ends before the field edge there. The shoulder between the flat part and the penumbra, "
        + "and a depth dose's build-up, are reported in the export and not judged. Blank for electron beams. "
        + "MPPG names the regions; where each begins and ends is DSC's choice.";
    public const string ScanFind =
        "Lists only the pairs that contain every word you type, anywhere in the scan's folder and file name, detector, energy, field, "
        + "curve, depth, dose file, plan, beam or outcome. Case and spaces are ignored: \"10FFF 6x6\" keeps the 10FFF folder's "
        + "6 x 6 scans, and a number matches only whole, so 6x6 doesn't find 16x16. Works with the other filters.";
    public const string FixHeader =
        "Correct the selected scan's header: energy, FFF, field size and centre, SSD, depth, wedge, profile direction or a mirrored axis, for this scan or every "
        + "scan in its file. "
        + "Saved in dsc-header-fixes.json in the scans folder; the scan file isn't changed. Saving recalculates the scans it "
        + "touches, paired and checked as fixed, and every row they give says what was fixed. Also on a row's right-click menu.";
    public const string ScanHeader =
        "\"check\" when the scan's own curve disagrees with its file's header: the field measured between the penumbrae is "
        + "more than 15% off the header's, a photon field the header calls open slopes more than 3% from side to side, "
        + "or a wedged scan slopes the opposite way to its dose (looks mirrored). "
        + "Pairing trusts the header, so such a scan may be paired with the wrong dose; it is still compared. "
        + "The row's details say what disagrees; Show, Header disagrees lists them.\n"
        + "\"fixed\" when a header fix saved in the scans folder was applied: hover over it for what it changed. "
        + "Show, Header fixed lists them.";
    // ---- hover text added for 2.0 (release to-do HT1-HT7); one place ----

    // Doses vs doses
    public const string ReferenceFolder =
        "The reference doses: a folder of RT Dose files and the RT Plans they came from, sub-folders included. Browse, or drop the folder here.";
    public const string EvaluatedFolder =
        "The doses under test: a folder of RT Dose files and their RT Plans, sub-folders included. Browse, or drop the folder here.";
    public const string Alias = "A short name for this side, used in the results and plots: Reference and Evaluated unless changed.";
    public const string MatchByPlanUid =
        "The same plan by its UID, ignoring Eclipse's save time, and the same beam by name: for one system's recalculations.";
    public const string MatchByPlanLabel =
        "The same plan label and beam name under any patient: for two systems, whose UIDs differ (--match label).";
    public const string MatchByPatient = "The same patient, plan label and beam name.";
    public const string MatchByParameters =
        "A preview: the same beam, whatever its names, on the parameters chosen with Parameters…: by default the image set, "
        + "energy, angles, jaws, leaves, wedge, applicator, blocks, isocentre, MU, algorithm and machine. The matching itself "
        + "is settled; the work around it (the Parameters window, its settings and what the rows report) is still being "
        + "finished.";

    public const string BeamMatchButton = "Choose which beam parameters pair doses, each one's tolerance, and many to one or many to many.";

    public const string BeamMatchIntro =
        "A dose pairs on every parameter ticked in Use. One that pairs with nothing is tried again without the lowest ticked "
        + "parameter not marked Must match, then the next up; its row says what was left out. The order is fixed.";

    public const string BeamMustMatch = "Never dropped: a dose that doesn't match on this pairs with nothing.";

    public const string BeamManyToOne = "Each evaluated dose pairs with one reference dose, the closest; a reference dose may take several.";

    public const string BeamManyToMany =
        "Every matching combination, each its own row. Once an evaluated dose has matched, no more parameters are dropped for it.";

    public const string BeamScaleByMuLabel = "Scale the evaluated dose by the MU ratio when MU differ";

    public const string BeamScaleByMu =
        "Off by default. When a pair's MU differ (within the MU tolerance, or with MU dropped), the evaluated dose is multiplied by "
        + "reference MU / evaluated MU before the threshold and every criterion. The row's key says \"scaled × 1.0101 (MU 100/99)\" "
        + "and the export's DoseScale column gives the factor. A known physical correction, not a renormalization: doses are "
        + "never normalized to a point or their maximum.";

    /// <summary>A parameter's hover text in the beam-parameter pop-up.</summary>
    public static string BeamParameter(DSC.Library.Matching.BeamParameter p) => p switch
    {
        DSC.Library.Matching.BeamParameter.ImageSet => "The plan's frame of reference: the image set (phantom) it was planned on.",
        DSC.Library.Matching.BeamParameter.Energy => "Radiation type, nominal energy and FFF.",
        DSC.Library.Matching.BeamParameter.Gantry => "Gantry angle; for an arc, its direction and end angle too.",
        DSC.Library.Matching.BeamParameter.Jaws => "X and Y jaw positions, each edge to the tolerance.",
        DSC.Library.Matching.BeamParameter.Mlc => "Every control point's leaf positions, each to the tolerance, and its meterset weight.",
        DSC.Library.Matching.BeamParameter.Isocentre => "The isocentre's distance apart, in the image set's coordinates.",
        DSC.Library.Matching.BeamParameter.IsocentreDepth =>
            "How deep the isocentre is on the central axis, from where the axis enters the dose: the same across image sets, "
            + "where the isocentre's coordinates aren't. Read from each dose, to about half a voxel.",
        DSC.Library.Matching.BeamParameter.MonitorUnits => "The beam's monitor units from the plan.",
        DSC.Library.Matching.BeamParameter.Grid => "The dose grid's spacing on each axis.",
        DSC.Library.Matching.BeamParameter.Algorithm => "The algorithm, from the names or the folder's Algorithm box: unticked, AAA pairs with AXB.",
        DSC.Library.Matching.BeamParameter.Machine => "The treatment machine's name, not case-sensitive; Settings, Machine names, gives a renamed machine its other names.",
        DSC.Library.Matching.BeamParameter.PlanLabel => "The plan label. Ticked loose: Plan-01, Plan02 and Plan3 on the evaluated side match Plan.",
        DSC.Library.Matching.BeamParameter.BeamName => "The beam name. Ticked loose: a trailing number on the evaluated side is ignored.",
        _ => "Matched exactly.",
    };
    public const string Unmatched =
        "Reference doses with no partner in the evaluated set (and, ticked, evaluated doses with no reference), and doses that share a key, "
        + "each with the reason.";
    public const string UnmatchedEvaluated = "Also list the evaluated set's doses that have no reference; by default only the reference set's missing doses are listed.";
    public const string Log = "What the run did, step by step, including anything it skipped and why.";
    public const string OpenLogs =
        "What DSC did and what went wrong, one file for each time it was started, the last 20 kept. File and folder names, and text quoted from a file, are left out. Send the newest with a problem report.";
    public const string RunComparison =
        "Compare every pair at every criterion. Rows appear as pairs finish; a large run can take hours (Match first to see how many).";
    public const string ExportResults = "Write the results, the unpaired doses if any, and the plots into a new folder, named by the two aliases and the time, inside a folder you choose.";
    public const string DosePlots = "Which pairs the export also draws, as PNG files in plots/<plan>: every pair, those with a failed point, or none. Export results then asks which curves.";
    public const string ExportOtherDepths = "Depths in mm below the surface, separated by commas; dmax is the reference dose's own depth of maximum. A number followed by cm is read as cm.";
    public const string ExportArcs = "Two images for each arc: a cylinder of 104 mm radius about the isocentre, unwrapped, and five planes through the isocentre. Each shows both doses and the difference.";
    public const string ExportProfilesNote = "Inplane and crossplane are one image each, with every depth on it.";
    public const string CriteriaList = "One line per criterion. Choose a line to see and change its settings below.";
    public const string MoveCriterionUp = "Moves the chosen criterion up the list. The next run uses the criteria in this order.";
    public const string MoveCriterionDown = "Moves the chosen criterion down the list. The next run uses the criteria in this order.";

    // Graphs
    public const string GraphEnergy = "List only the pairs at this energy.";
    public const string GraphFieldSize = "List only the pairs with this field size.";
    public const string GraphBeam = "The pair whose curves are drawn.";
    public const string GraphCurve = "The curve read out of both doses: the depth dose along the central axis, or a profile across it. For an arc: the dose on a cylinder about the isocentre, unwrapped, or on planes through it; both work for a static beam too.";
    public const string GraphDepth = "The depth a profile is read at; All depths draws one curve per depth.";

    // Doses vs scans and Scans vs scans
    public const string ScansFolder =
        "A folder of PTW .mcc scans, sub-folders included. Each scan pairs with every dose of the same beam. Browse, or drop the folder here.";
    public const string ScanSetFolderA =
        "A folder of PTW .mcc scans, sub-folders included: the baseline. Its points are evaluated, and percentages are of its maximum. Browse, or drop the folder here.";
    public const string ScanSetFolderB = "A folder of PTW .mcc scans to compare with the reference, sub-folders included. Browse, or drop the folder here.";
    public const string ScanDose = "The dose-difference criterion, in % of the reference maximum, or of each reference point (local).";
    public const string ScanDistance = "The distance-to-agreement (DTA) criterion, in mm. 0 with the strict test: dose difference only.";
    public const string ScanLocal = "What the dose difference is a percentage of: the reference maximum (global), or the reference dose at each point (local).";
    public const string ScanCutoff = "The low-dose threshold: points below this percentage of the reference maximum aren't evaluated.";
    public const string ScanEnergyFilter = "List only the pairs at the ticked energies; All and None tick or clear them all.";
    public const string ScanAlgorithmFilter =
        "List only the pairs whose dose is from the ticked algorithms, read from the plan label and beam name. Each scan "
        + "pairs with the finest-grid dose of each algorithm; the others are listed under Unpaired.";
    public const string ScanChamber = "The detector the scan was measured with, as its header names it; else its kind (thimble chamber, diode).";
    public const string ScanSetChamber = "Each scan's detector; one name when both sets used the same, reference / evaluated when not.";
    public const string ScanChamberFilter = "List only the pairs measured with the ticked detectors (chamber, diode or array).";
    public const string ScanSetChamberFilter = "List only the pairs whose two scans were both measured with ticked detectors.";
    public const string ScanFieldFilter = "List only the pairs with the ticked field sizes; it offers only the sizes measured at the ticked energies.";
    public const string ScanCurveFilter = "List only one kind of curve: depth dose, inplane or crossplane profile.";
    public const string ScanShow =
        "List all pairs, only the failing ones, those not compared, those whose scan disagrees with its header, those with a header fix, those with an outdated scan, or those you ignored.";
    public const string NewestOnly =
        "When the same curve was measured more than once with the same linac and detector, use only the newest, by the time measured. "
        + "The others are listed under Unpaired and by Show, Outdated. Without it every one is compared and the older are flagged. "
        + "The newest can be a shorter scan, an annual check against commissioning say: hover over Repeat to see.";
    public const string Repeat =
        "\"outdated\" when the same folder holds a newer measurement of this curve: same linac, detector, beam, field and scan direction. "
        + "\"copy\" for the same measurement a second time. Hover over it for which scan is newer.";
    public const string FlagKey = "What the row colours mean, and how many listed rows have each. A row with several flags has a band of each colour.";
    public const string IgnorePair =
        "For a problematic scan: leaves this comparison out of the table, the counts and the exports, which list it under Unpaired. "
        + "Kept for later runs in dsc-ignored-pairs.json in the scans folder (the reference's, for two sets of scans). "
        + "To bring it back, choose Show, Ignored and right-click it.";
    public const string ScanRow = "The pair's row number: the same in the results CSV and in its plot's file name.";
    public const string ScanName = "The scan file, relative to the scans folder, and the scan's number within it.";
    public const string ScanCurve = "Depth dose, inplane or crossplane profile, or diagonal.";
    public const string ScanDirection =
        "Which way a depth dose was scanned, from its file's header: depth up (the usual way) or surface down, worth a "
        + "look since the detector passing through the surface can ripple it. Blank for a profile, or a file that "
        + "doesn't say.";
    public const string ScanSetDirection =
        "Which way each depth dose was scanned, from its file's header: depth up (the usual way) or surface down, worth "
        + "a look since the detector passing through the surface can ripple it. One value when both scans agree, else "
        + "each scan's, as \"reference depth up, evaluated surface down\" (\"not recorded\" for a file that doesn't say). Blank for a "
        + "profile.";
    public const string ScanDepth = "A profile's depth in water, in mm; empty for a depth dose.";
    public const string ScanEnergy = "The beam's energy: MV, MV FFF (flattening-filter free) or MeV (electrons).";
    public const string ScanField = "The field size at the isocentre.";
    public const string ScanDoseFile = "The calculated RT Dose file the scan is compared with.";
    public const string ScanConstancy =
        "Beam profile constancy (TG-142): the mean |other - reference| / reference, in %, over the central 80% of the "
        + "reference field, every point rather than a few chosen ones. The reference is the "
        + "Reference folder's scan.";
    public const string ScanSetAmbiguous =
        "How many of the evaluated set's scans share this scan's beam and curve. Above 1, each is its own row: check which is meant.";
    public const string ScanA = "The reference scan: the file, relative to its folder, and the scan's number within it.";
    public const string ScanB = "The evaluated scan: the file, relative to its folder, and the scan's number within it.";
    public const string Unpaired = "Scans nothing pairs with, each with the first thing that differs from the nearest candidate; then header fixes that named no scan.";
    public const string PlotFormat = "PNG or SVG, for Save plot and for the plots the export writes.";
    public const string ExportPlots = "Which plots the export also writes: none, the failing pairs', or every listed pair's.";

    // Fix scan header
    public const string FixHeaderA = "Correct the header of the chosen row's reference scan; saved in the reference folder, the scan file unchanged. Saving runs the comparison again.";
    public const string FixHeaderB = "Correct the header of the chosen row's evaluated scan; saved in the evaluated folder, the scan file unchanged. Saving runs the comparison again.";
    public const string FixEnergy = "The beam's nominal energy: MV for photons, MeV for electrons.";
    public const string FixFff = "A flattening-filter-free photon beam.";
    public const string FixFieldCrossplane = "The field's size along the tank's crossplane axis, at the isocentre: 200 for a 20 cm field.";
    public const string FixFieldInplane = "The field's size along the tank's inplane axis, at the isocentre: 200 for a 20 cm field.";
    public const string FixFieldCentre =
        "How far the field's centre is from the axis, in mm at the isocentre, as the scan file has it: 0 for a centred field. For a half "
        + "field, correct the size too: 30 cm with one half blocked is 150, centre 75 or -75. Mirrored turns it.";
    public const string FixSsd = "The distance from the source to the water surface, in mm: 1000 for 100 cm.";
    public const string FixDepth = "The profile's depth below the water surface, in mm.";
    public const string FixWedge = "The wedge angle, or open for none.";
    public const string FixWhy = "Why the header is wrong. Kept in the fixes file and shown with every row the fix touches.";
    public const string OpenHelp =
        "Opens the user guide in your browser, at the part for the tab you're on. F1 does the same where the system lets it. It's served "
        + "from this computer; nothing leaves it.";
    public const string FixRemove =
        "Removes this scan's own fix, or with \"Every scan in this file\" ticked, the file's; the other stays.";
    public const string FixWholeFile =
        "Applies what you change here to every scan in this file; each scan keeps its own header for everything you leave as it is.";
    public const string FixApply =
        "Saves the fix and recalculates the scans it touches, leaving this form open, so you can see the result behind it and "
        + "change the fix again. Save then closes; Cancel closes and keeps what was applied.";

    // Viewer
    public const string ViewerReference = "The reference RT Dose file. Browse, or drop the file here.";
    public const string ViewerEvaluated = "The RT Dose file compared with it. Browse, or drop the file here.";
    public const string ViewerCompute = "Compute the maps with the criterion on this line and show them below; a large grid takes a while.";
    public const string ViewerBrowser = "Show the same page in the system browser.";

    // ---- once written out in each window; moved here in HT8 so the two can't drift ----
    public const string FolderAlgorithm =
        "For doses whose plan label and beam name name no algorithm (Settings, Algorithm names). AAA pairs only with AAA; "
        + "unknown only with unknown.";
    public const string AlgorithmNames = "Algorithm = token, token; ... Tokens are matched anywhere in a name, ignoring case.";
    public const string MachineNames =
        "Machine = other name, other name; ... For matching by beam parameters: a beam on any of the names counts as on the "
        + "machine. Whole names, ignoring case; a name not listed is its own. TrueBeamB = TrueBeamC; TrueBeamD = TrueBeamA, ClinacA.";
    public const string EnergyNames =
        "Energy = other name; ... For matching by beam parameters: a beam at any of the names counts as at that energy, "
        + "written 6X, 6FFF, 9E. Whole names, ignoring case. 15X = 16X.";
    public const string PairingSection =
        "Algorithm names change which doses pair, so they can change counts. A dose's algorithm is read from its plan label "
        + "and beam name, else from its folder's Algorithm box; AAA pairs only with AAA, and a dose with none only with others "
        + "that have none. Machine names and Energy names give a renamed machine or energy its other names, for matching by beam "
        + "parameters.";
    public const string MatchButton =
        "Pair the doses and count the result rows a run would give, without comparing: seconds. What doesn't pair goes in "
        + "the Unpaired tab.";
    public const string PlanFindings =
        "Grid and heterogeneity-correction differences, said once per plan pair with how many of its field pairs show them. Hold the pointer on a line for which value is whose.";
    public const string GraphDepths = "For example: dmax, 15, 50, 100, 200, 300 mm (cm also accepted).";
    public const string ScanDosesFolder = "Filled in from the Doses vs doses reference folder until you choose a folder here. Browse, or drop the folder here.";
    public const string ScanPlanFilter = "Only doses whose plan label matches this regular expression, ignoring case.";
    public const string ScanExclude = "Scan files under a folder whose name matches this regular expression are left out.";
    public const string ScanSetExclude =
        "Scan files under a folder whose name matches this regular expression are left out, in both sets.";
    public const string ScanSessionScale =
        "Scale each measuring session's curves by its depth dose at dmax, not each curve on its own: the scans by the PDD's "
        + "reading at dmax, the doses by their 3 × 3 central-axis dose there. A session is the same file, detector "
        + "and beam; one with no PDD on the axis, or several, keeps the usual normalization and says so. A PDD from another "
        + "day is used, with a note. Then a profile "
        + "whose level is off at its depth fails, where normalizing it on its own would hide it.";
    public const string ScanDepthShift =
        "Depth doses only: read the dose at depth + s for s within 3 mm in 0.1 mm steps, the best fit (smallest mean "
        + "square) from 5 to 50 mm deep, where the measurement is at least 85% of its maximum.";
    public const string ScanSetDepthShift =
        "Depth doses only: read the evaluated scan at depth + s for s within 3 mm in 0.1 mm steps, the best fit (smallest mean square) "
        + "from 5 to 50 mm deep, where the reference is at least 85% of its maximum (detectors with different effective points of "
        + "measurement).";
    public const string DosesAlias = "A short name for the doses, used in the figure and the export: Calculated unless changed. AAA 18, say.";
    public const string ScansAlias = "A short name for the scans: Measured unless changed. TrueBeam A, say.";
    public const string ScanSetAliasA = "A short name for the reference scans, used in the figure and the export: Reference unless changed. Commissioning, say.";
    public const string ScanSetAliasB = "A short name for the evaluated scans: Evaluated unless changed. Annual 2025, say.";
    public const string SaveListedPlots = "One image per pair the filters list, named by its row and filed by energy, in a new folder inside the one you choose.";
    /// <summary>A table's count, the same in every tab (UX15 C12): "12 of 78 rows listed", "1 of 1 pair listed".</summary>
    public static string Listed(int shown, int total, string noun) => $"{shown} of {total} {noun}{(total == 1 ? "" : "s")} listed";
    public const string ClearResults = "Empty the results, the unpaired list, the plans, the log and the graphs. The folders and criteria stay, ready to run again.";
    public const string ClearScanResults = "Empty the pairs, the unpaired scans and the plot. The folders and the criterion stay, ready to run again.";
    public const string ExportProfiles =
        "The files DSC.Profiles writes (results, unpaired and settings) and the plots, by energy, in a new folder named by the "
        + "two aliases and the time, inside a folder you choose.";
    public const string ExportScanSets =
        "The results (each pair's counts, constancy and both sets' metrics with evaluated - reference), the unpaired scans, and the plots, by "
        + "energy, in a new folder named by the two sets and the time, inside a folder you choose.";
    public const string FixWedgeDirection =
        "As PTW writes it on the scan (WEDGE=15 out); pairing reads Eclipse's orientation 0 as IN and 180 as OUT.";
    public const string ScanChooseSeveral =
        "Ctrl or Shift click to choose several pairs: their curves are drawn together, one colour each, and Save plot saves "
        + "that figure.";
    public const string FixMirror =
        "The scan was taken with the tank, or its software, the other way round along this axis: its positions and "
        + "offsets change sign. For a scan flagged \"looks mirrored\".";
    public const string ResultPlanFilter = "Show only the ticked reference plans. Filled when a run ends.";
    public const string ResultCriterionFilter = "Show only the ticked criteria.";
    public const string ResultShow =
        "All rows; only rows with failed points; only rows with none; or only pairs that couldn't be compared (Errors).";
    public const string ResultFind =
        "Words to find in the key, files, plans, criterion or failure; every word must match. 6x6 isn't found in 16x16.";
    public const string ResultColumns =
        "Which columns the Results table shows, and their order: tick them and drag them in the list, or drag a column's "
        + "header. Kept with the settings; the export always has every column.";
    public const string ScanColumns =
        "Which columns the Pairs table shows, and their order: tick them and drag them in the list, or drag a column's "
        + "header. Kept with the settings; the export always has every column.";
    public const string ColumnChooserIntro = "Tick the columns to show. Drag a row by its ≡, or use ↑ and ↓, to move it. Changes show at once.";
    public const string FixCurve =
        "For a profile whose header names the wrong direction: a diagonal scan saved as crossplane, say. A diagonal is read "
        + "from the dose 45° between crossplane and inplane, positions along the diagonal.";
    public const string ViewerDose = "The dose-difference criterion, % of the global reference dose or of each point (local).";
    public const string ViewerDistance = "The distance-to-agreement (DTA) criterion, mm; 0 with the strict test: dose difference only.";
    public const string ViewerCutoff = "The low-dose threshold: points below this % of the global reference dose aren't evaluated.";
    public const string ViewerGamma = "Ticked: the gamma index. Unticked: the strict test, dose difference then distance to agreement.";
    public const string ViewerGlobal = "What the dose difference is a % of: the global reference dose, or each point's dose (local).";
    public const string ViewerMaximum =
        "The dose the threshold and a global dose difference are percentages of, as on the Doses vs doses tab.";
}
