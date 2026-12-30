using System.Globalization;
using DSC.Library.Profiles;
using DSC.Plots;

// DSC.Profiles: water-tank scans against calculated doses, from the command line.
//
//   DSC.Profiles <scansDir> <dosesDir> <outputDir> [options]
//
//   Every PTW mcc scan under scansDir is paired with every RT Dose under dosesDir whose plan beam is the same field
//   (DSC.Library.Profiles.ScanDoseMatching), the dose is sampled along the scan's line, and the two are compared.
//
//   --dose 2               dose-difference criterion, %                  --distance 2      DTA criterion, mm
//   --test gamma|strict    gamma, or the strict DTA rule (distance 0: dose difference only)
//   --reference measured|calculated                                      --local           local dose difference
//   --threshold 10         low-dose threshold for profiles, % of the reference maximum
//   --pdd-threshold 10     the same for depth doses
//   --max-gamma inf        gamma search cap (pymedphys max_gamma)        --interp 10       gamma interp_fraction
//   --depth-shift 3[,0.1]  search a depth-dose shift of +-3 mm in 0.1 mm steps, fitted from 5 to 50 mm deep above 85% of dmax
//   --session-pdd          scale each session's curves by its PDD at dmax, not each curve on its own (MP7)
//   --depth-offsets cp,ce,dp,de  fixed depth offsets, mm (negative toward the surface): cylindrical chamber photons,
//                          electrons, diode photons, electrons; e.g. -1.65,-1.38,0,0
//   --plans <regex>        only doses whose plan label matches           --exclude <regex> skip scan folders matching
//   --threads N            doses loaded at once                          --curves          also write every curve
//   --stem name            output file stem (default "profiles")
//   --scans-alias, --doses-alias NAME   the sides' names in the results and plots (default Measured, Calculated)
//   --plots                an image of every compared pair, in <stem>-plots/ (the Graphs tab's figure)
//   --plots-failing        the same, only for pairs with a point that failed
//   --plot-format png|svg  (default png)                                 --plot-size 1200x900   pixels
//   --header-fixes FILE    people's corrections to scan headers (default: the scans folder's dsc-header-fixes.json
//                          when there is one)                            --no-header-fixes  use the files' headers as they are
//   --newest-only          when a scan was measured again later, use only the newest (without it, older ones are marked)
//   --keep-ignored         compare the pairs ignored in the window too (the scans folder's dsc-ignored-pairs.json)
//   --metrics default|all|a,b profile metrics in the results (default: field_width, cax_offset, flatness_variance,
//                          symmetry_point)                               --iec-banding full|half   the IEC metrics' region
//   --metrics-about cax|session  measured metrics about the nominal CAX (default) or each session's field centre (PM2)

if (args is ["--version"]) { Console.WriteLine(DSC.Library.BuildInfo.VersionText("DSC.Profiles")); return 0; }
if (args.Length < 3)
{
    Console.Error.WriteLine("usage: DSC.Profiles <scansDir> <dosesDir> <outputDir> [--dose 2] [--distance 2] [--test gamma|strict]");
    Console.Error.WriteLine("       [--reference measured|calculated] [--local] [--threshold 10] [--pdd-threshold 10] [--max-gamma inf]");
    Console.Error.WriteLine("       [--interp 10] [--depth-shift 3[,0.1]] [--session-pdd] [--depth-offsets cp,ce,dp,de] [--plans regex] [--exclude regex] [--threads N] [--curves] [--stem name] [--scans-alias name] [--doses-alias name]");
    Console.Error.WriteLine("       [--plots | --plots-failing] [--plot-format png|svg] [--plot-size 1200x900] [--header-fixes FILE | --no-header-fixes] [--keep-ignored] [--newest-only]");
    Console.Error.WriteLine("       [--metrics default|all|name,name] [--iec-banding full|half] [--metrics-about cax|session]");
    Console.Error.WriteLine("       DSC.Profiles --version");
    return 2;
}

var ci = CultureInfo.InvariantCulture;
double dose = 2, distance = 2, cutoff = 10, pddCutoff = 10, maxGamma = double.PositiveInfinity, interp = 10;
var test = ProfileTest.Gamma;
var reference = ProfileReference.Measured;
bool local = false, curves = false;
DepthShiftSearch? shift = null;
DepthOffsets? offsets = null;
bool sessionPdd = false;
string? plans = null, exclude = null, stem = "profiles", headerFixes = null;
bool noHeaderFixes = false, keepIgnored = false, newestOnly = false;
string scansAlias = ProfileBatchReport.DefaultScansAlias, dosesAlias = ProfileBatchReport.DefaultDosesAlias;
int? threads = null;
var plots = PlotSelection.None;
string plotFormat = "png";
int plotWidth = ProfilePlot.DefaultWidth, plotHeight = ProfilePlot.DefaultHeight;
IReadOnlyList<ProfileMetric> metrics = ProfileMetricChoice.DefaultSet;
var banding = IecBanding.FullField;
bool aboutSession = false;
for (int i = 3; i < args.Length; i++)
{
    switch (args[i])
    {
        case "--dose": dose = double.Parse(args[++i], ci); break;
        case "--distance": distance = double.Parse(args[++i], ci); break;
        case "--test": test = Enum.Parse<ProfileTest>(args[++i], ignoreCase: true); break;
        case "--reference": reference = Enum.Parse<ProfileReference>(args[++i], ignoreCase: true); break;
        case "--local": local = true; break;
        case "--threshold": cutoff = double.Parse(args[++i], ci); break;
        case "--pdd-threshold": pddCutoff = double.Parse(args[++i], ci); break;
        case "--max-gamma": maxGamma = args[++i] is "inf" ? double.PositiveInfinity : double.Parse(args[i], ci); break;
        case "--interp": interp = double.Parse(args[++i], ci); break;
        case "--session-pdd": sessionPdd = true; break;
        case "--depth-offsets":
        {
            var mm = args[++i].Split(',').Select(s => double.Parse(s, ci)).ToArray();
            if (mm.Length != 4) { Console.Error.WriteLine("--depth-offsets takes four numbers: chamber photons, electrons, diode photons, electrons"); return 2; }
            offsets = new DepthOffsets(mm[0], mm[1], mm[2], mm[3]);
            break;
        }
        case "--depth-shift":
        {
            var parts = args[++i].Split(',');
            shift = new DepthShiftSearch(double.Parse(parts[0], ci), parts.Length > 1 ? double.Parse(parts[1], ci) : 0.1);
            break;
        }
        case "--plans": plans = args[++i]; break;
        case "--exclude": exclude = args[++i]; break;
        case "--threads": threads = int.Parse(args[++i], ci); break;
        case "--curves": curves = true; break;
        case "--stem": stem = args[++i]; break;
        case "--scans-alias": scansAlias = args[++i]; break;
        case "--doses-alias": dosesAlias = args[++i]; break;
        case "--plots": plots = PlotSelection.All; break;
        case "--plots-failing": plots = PlotSelection.Failing; break;
        case "--header-fixes": headerFixes = args[++i]; break;
        case "--no-header-fixes": noHeaderFixes = true; break;
        case "--keep-ignored": keepIgnored = true; break;
        case "--newest-only": newestOnly = true; break;
        case "--plot-format":
            plotFormat = args[++i].ToLowerInvariant().TrimStart('.');
            if (plotFormat is not ("png" or "svg")) { Console.Error.WriteLine($"--plot-format is png or svg, not '{args[i]}'"); return 2; }
            break;
        case "--plot-size":
        {
            var parts = args[++i].ToLowerInvariant().Split('x');
            if (parts.Length != 2 || !int.TryParse(parts[0], NumberStyles.None, ci, out plotWidth) || !int.TryParse(parts[1], NumberStyles.None, ci, out plotHeight)
                || plotWidth < 100 || plotHeight < 100)
            { Console.Error.WriteLine($"--plot-size is WIDTHxHEIGHT in pixels, at least 100x100, not '{args[i]}'"); return 2; }
            break;
        }
        case "--metrics":
            try { metrics = ProfileMetricChoice.Parse(args[++i]); }
            catch (FormatException ex) { Console.Error.WriteLine(ex.Message); return 2; }
            break;
        case "--iec-banding":
            banding = args[++i].ToLowerInvariant() switch { "full" => IecBanding.FullField, "half" => IecBanding.HalfField, _ => (IecBanding)(-1) };
            if (!Enum.IsDefined(banding)) { Console.Error.WriteLine($"--iec-banding is full or half, not '{args[i]}'"); return 2; }
            break;
        case "--metrics-about":
            switch (args[++i].ToLowerInvariant())
            {
                case "cax": aboutSession = false; break;
                case "session": aboutSession = true; break;
                default: Console.Error.WriteLine($"--metrics-about is cax or session, not '{args[i]}'"); return 2;
            }
            break;
        default: Console.Error.WriteLine($"unknown option '{args[i]}'"); return 2;
    }
}

string scans = Path.GetFullPath(args[0]), doses = Path.GetFullPath(args[1]), output = Path.GetFullPath(args[2]);
if (!Directory.Exists(scans)) { Console.Error.WriteLine($"scans folder not found: {scans}"); return 2; }
if (!Directory.Exists(doses)) { Console.Error.WriteLine($"doses folder not found: {doses}"); return 2; }
Directory.CreateDirectory(output);

// The plots and the results file both read it.
ProfileMetricChoice.Current = new ProfileMetricChoice(metrics, banding, aboutSession);

var comparison = new ProfileComparisonOptions(dose, distance, test, reference, cutoff, pddCutoff, local, maxGamma, interp, shift,
    ScaleBySession: sessionPdd, DepthOffsets: offsets);
try { comparison.Validate(); }
catch (ArgumentOutOfRangeException ex) { Console.Error.WriteLine($"invalid criterion: {ex.Message}"); return 2; }

void Say(string message) => Console.WriteLine($"[{DateTime.UtcNow:HH:mm:ss}Z] {message}");
Say($"criterion: {comparison}");

ScanHeaderFixes? fixes = null;
if (!noHeaderFixes)
{
    string fixesPath = headerFixes is null ? ScanHeaderFixes.DefaultPath(scans) : Path.GetFullPath(headerFixes);
    if (headerFixes is not null && !File.Exists(fixesPath)) { Console.Error.WriteLine($"header fixes file not found: {fixesPath}"); return 2; }
    try { fixes = ScanHeaderFixes.Load(fixesPath); }
    catch (Exception ex) when (ex is InvalidDataException or System.Text.Json.JsonException or IOException)
    { Console.Error.WriteLine($"header fixes can't be read: {ex.Message}"); return 2; }
    if (fixes.Fixes.Count > 0) Say($"{fixes.Fixes.Count} header fix(es) from {fixesPath}");
}
IgnoredPairs ignored;
try { ignored = keepIgnored ? IgnoredPairs.Empty : IgnoredPairs.Load(IgnoredPairs.DefaultPath(scans)); }
catch (Exception ex) when (ex is InvalidDataException or System.Text.Json.JsonException or IOException)
{ Console.Error.WriteLine($"ignored pairs can't be read: {ex.Message}"); return 2; }
var result = ignored.Split(ProfileBatch.Run(scans, doses, new ProfileBatchOptions(comparison, plans, exclude, threads, fixes), Say), scans);
if (newestOnly) result = RepeatedScans.NewestOnly(result);
if (result.Repeats.Count > 0) Say($"{result.Repeats.Count} scan(s) outdated or copied; " + (newestOnly ? $"{result.Outdated.Count} pair(s) left out" : "--newest-only leaves them out"));
foreach (var (fix, reason) in result.UnusedFixes) Say($"header fix not used: {fix}: {reason}");
if (result.Ignored.Count > 0) Say($"{result.Ignored.Count} pair(s) ignored, from {IgnoredPairs.DefaultPath(scans)}");
IReadOnlyDictionary<int, string> plotFiles = new Dictionary<int, string>();
void Write(bool withCurves, bool plotsToCome) => ProfileBatchReport.Write(output, stem!, scans, doses, comparison, plans, exclude, result, withCurves, plotFiles,
    scansAlias: scansAlias, dosesAlias: dosesAlias, plotsToCome: plotsToCome);
Write(curves, plots != PlotSelection.None);
string? problem = plots == PlotSelection.None ? null : PlotsLast.Run(
    () => plotFiles = ProfilePlotExport.Write(output, stem!, scans, result, plots, plotFormat, plotWidth, plotHeight, threads, Say,
        sides: ProfilePlotLabels.Sides(scansAlias, dosesAlias)),
    () => Write(false, false));
if (problem is not null) Say(problem);

int compared = result.Rows.Count(r => r.Result is not null);
Say($"{compared} of {result.Rows.Count} pairs compared, {result.Unmatched.Count} scans unpaired, "
    + $"{result.Threads} thread(s), {result.Elapsed.TotalSeconds:0.0} s; written to {output}");
return 0;
