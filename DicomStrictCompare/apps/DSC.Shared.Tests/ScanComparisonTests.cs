using DSC.Library;
using DSC.Library.Matching;
using DSC.Library.Profiles;
using DSC.Library.Results.DICOM;
using DSC.Library.Units;
using DSC.Plots;
using DSC.Shared;
using DSC.Shared.Graphs;
using DSC.Shared.ViewModels;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace DSC.Shared.Tests;

/// <summary>
/// The Doses vs scans tab (2026-11-17), with the repository's own files: the committed PTW scan (6 MV, 30 x 30 cm,
/// eleven scans) pairs with none of the 10 MV doses and the tab says why; and a batch built from scans taken from a
/// dose's own lines is listed, filtered, drawn and exported the way DSC.Profiles writes it.
/// </summary>
[TestClass]
public class ScanComparisonTests
{
    private static string Resources()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            var candidate = Path.Combine(dir.FullName, "resources");
            if (Directory.Exists(candidate) && Directory.EnumerateFiles(candidate, "RP.*.dcm").Any())
                return candidate;
            dir = dir.Parent;
        }
        Assert.Inconclusive("resources/ not found above " + AppContext.BaseDirectory);
        return "";
    }

    private static string TempDir() => Path.Combine(Path.GetTempPath(), "dsc-scans-tab-test-" + Guid.NewGuid().ToString("N"));

    [TestMethod]
    public void ASixMvScanFolderPairsWithNoTenMvDoseAndTheTabSaysWhy() => OneQueue.Run(ASixMvScanFolderPairsWithNoTenMvDoseAndTheTabSaysWhyAsync);

    private async Task ASixMvScanFolderPairsWithNoTenMvDoseAndTheTabSaysWhyAsync()
    {
        string folder = Resources();
        var vm = new ScanComparisonViewModel((_, _) => Task.FromResult<string?>(null))
        {
            DosesFolder = folder,
            ScansFolder = Path.Combine(folder, "ptw scans"),
        };
        await vm.RunCommand.ExecuteAsync(null);

        Assert.IsTrue(vm.HasResult, vm.Status);
        Assert.AreEqual(0, vm.Rows.Count, "the reference doses are 10 MV");
        Assert.AreEqual(11, vm.Unpaired.Count, string.Join(Environment.NewLine, vm.Unpaired));
        Assert.IsTrue(vm.Unpaired.All(u => u.StartsWith("PTW_6MV_30x30.mcc scan ", StringComparison.Ordinal) || u.Contains(".mcc scan ")), vm.Unpaired[0]);
        Assert.IsTrue(vm.Unpaired.All(u => u.Contains("energy")), "each reason names the first difference: " + vm.Unpaired[0]);
        Assert.IsTrue(vm.Status.StartsWith("Gamma 1%/1 mm/10%, global, measured reference, pass rate limit 95%: 0 pair(s) of 11 scan(s) in 1 file(s)"), vm.Status);
        Assert.IsNull(vm.SelectedResult);
        Assert.IsFalse(vm.CanSavePlot);
    }

    /// <summary>
    /// A criterion changed after a run rescores the rows from the dose voxels each pair kept, without a new run (crcrewso,
    /// 2026-12-07: "rescale by pdd without having to reopen all of the dose files"). The committed scan, relabelled 10 MV
    /// 10 x 10 cm so it pairs with the reference doses.
    /// </summary>
    [TestMethod]
    public void ACriterionChangeRescoresTheRowsWithoutANewRun() => OneQueue.Run(ACriterionChangeRescoresTheRowsWithoutANewRunAsync);

    private async Task ACriterionChangeRescoresTheRowsWithoutANewRunAsync()
    {
        string folder = Resources();
        string template = Directory.GetFiles(Path.Combine(folder, "ptw scans"), "*.mcc").Single();
        string scans = TempDir();
        Directory.CreateDirectory(scans);
        try
        {
            File.WriteAllText(Path.Combine(scans, "10MV-10x10.mcc"), File.ReadAllText(template).Replace("ENERGY=6.00", "ENERGY=10.00")
                .Replace("FIELD_INPLANE=300.00", "FIELD_INPLANE=100.00").Replace("FIELD_CROSSPLANE=300.00", "FIELD_CROSSPLANE=100.00"));
            var vm = new ScanComparisonViewModel((_, _) => Task.FromResult<string?>(null))
            {
                DosesFolder = folder, ScansFolder = scans, RescoreDelay = TimeSpan.Zero,
            };
            await vm.RunCommand.ExecuteAsync(null);
            Assert.IsTrue(vm.Rows.Count >= 11, vm.Status);
            vm.SelectedRow = vm.Rows[3];

            vm.ScaleBySession = true;
            Assert.IsNotNull(vm.Rescoring, "a rescore started");
            await vm.Rescoring!;

            StringAssert.StartsWith(vm.Status, "Rescored from the doses already read; no file opened. Gamma 1%/1 mm/10%, global");
            Assert.IsTrue(vm.Rows.Where(r => r.Pair.Result is not null).All(r => r.Pair.Result!.Options.ScaleBySession));
            Assert.IsTrue(vm.Rows.Any(r => r.Pair.Result?.Normalization == NormalizationType.SessionDepthDose));
            Assert.AreEqual(4, vm.SelectedRow?.Row, "the selected row stays selected");

            // Gamma at 0 mm can't be compared: said, and the rows stay as they were.
            vm.DistanceMm = 0;
            await vm.Rescoring!;
            Assert.AreEqual("Invalid criterion: DTA mm must be above 0 for gamma.", vm.Status);
            Assert.IsTrue(vm.Rows.Where(r => r.Pair.Result is not null).All(r => r.Pair.Result!.Options.DistanceMm == 1));
        }
        finally { Directory.Delete(scans, true); }
    }

    /// <summary>Clear empties the results and keeps the folders and criterion (crcrewso, 2026-12-01: results only).</summary>
    [TestMethod]
    public void ClearEmptiesTheResultsAndKeepsTheInputs() => OneQueue.Run(ClearEmptiesTheResultsAndKeepsTheInputsAsync);

    private async Task ClearEmptiesTheResultsAndKeepsTheInputsAsync()
    {
        string folder = Resources();
        string scans = Path.Combine(folder, "ptw scans");
        var vm = new ScanComparisonViewModel((_, _) => Task.FromResult<string?>(null)) { DosesFolder = folder, ScansFolder = scans, DosePercent = 2 };
        Assert.IsFalse(vm.ClearCommand.CanExecute(null), "nothing to clear before a run");
        await vm.RunCommand.ExecuteAsync(null);
        Assert.IsTrue(vm.HasResult && vm.Unpaired.Count > 0, vm.Status);
        Assert.IsTrue(vm.ClearCommand.CanExecute(null));

        vm.ClearCommand.Execute(null);

        Assert.IsFalse(vm.HasResult);
        Assert.AreEqual(0, vm.Rows.Count);
        Assert.AreEqual(0, vm.Unpaired.Count);
        Assert.IsNull(vm.SelectedResult);
        Assert.AreEqual("", vm.Listed);
        Assert.IsFalse(vm.ClearCommand.CanExecute(null));
        StringAssert.StartsWith(vm.Status, "Choose a folder of doses");
        Assert.AreEqual(folder, vm.DosesFolder);
        Assert.AreEqual(scans, vm.ScansFolder);
        Assert.AreEqual(2, vm.DosePercent);
    }

    /// <summary>The same on Scans vs scans: a scan file against a copy of itself, then Clear.</summary>
    [TestMethod]
    public void ClearEmptiesScansVsScansAndKeepsTheInputs() => OneQueue.Run(ClearEmptiesScansVsScansAndKeepsTheInputsAsync);

    private async Task ClearEmptiesScansVsScansAndKeepsTheInputsAsync()
    {
        string scan = Directory.GetFiles(Path.Combine(Resources(), "ptw scans"), "*.mcc").Single();
        string root = TempDir(), a = Path.Combine(root, "A"), b = Path.Combine(root, "B");
        Directory.CreateDirectory(a);
        Directory.CreateDirectory(b);
        File.Copy(scan, Path.Combine(a, "scan.mcc"));
        File.Copy(scan, Path.Combine(b, "scan.mcc"));
        try
        {
            var vm = new ScanSetViewModel((_, _) => Task.FromResult<string?>(null)) { FolderA = a, FolderB = b, AliasA = "Commissioning" };
            await vm.RunCommand.ExecuteAsync(null);
            Assert.AreEqual(11, vm.Rows.Count, vm.Status);
            Assert.IsNotNull(vm.SelectedResult);

            vm.ClearCommand.Execute(null);

            Assert.IsFalse(vm.HasResult);
            Assert.AreEqual(0, vm.Rows.Count);
            Assert.IsNull(vm.SelectedResult);
            Assert.IsFalse(vm.CanSavePlot);
            StringAssert.StartsWith(vm.Status, "Choose two folders");
            Assert.AreEqual(a, vm.FolderA);
            Assert.AreEqual("Commissioning", vm.AliasA);
        }
        finally { Directory.Delete(root, true); }
    }

    [TestMethod]
    public async Task TheTabRefusesWhatCantRun()
    {
        string folder = Resources();
        var vm = new ScanComparisonViewModel((_, _) => Task.FromResult<string?>(null));
        await vm.RunCommand.ExecuteAsync(null);
        Assert.IsTrue(vm.Status.StartsWith("Choose a doses folder"), vm.Status);

        vm.DosesFolder = folder;
        vm.ScansFolder = folder;
        vm.PlanFilter = "(";
        await vm.RunCommand.ExecuteAsync(null);
        Assert.IsTrue(vm.Status.StartsWith("Plan label filter isn't a regular expression"), vm.Status);

        vm.PlanFilter = "";
        vm.DistanceMm = 0;   // gamma needs a distance
        await vm.RunCommand.ExecuteAsync(null);
        Assert.AreEqual("Invalid criterion: DTA mm must be above 0 for gamma.", vm.Status);
        Assert.IsFalse(vm.HasResult);

        // In the box's own words, not .NET's "(Parameter 'PassRatePercent')" (crcrewso, 2026-11-30).
        vm.DistanceMm = 1;
        vm.PassRatePercent = 150;
        await vm.RunCommand.ExecuteAsync(null);
        Assert.AreEqual("Invalid criterion: Pass rate limit % must be above 0 and at most 100.", vm.Status);
        vm.PassRatePercent = 95;
        vm.ThresholdPercent = 100;
        await vm.RunCommand.ExecuteAsync(null);
        Assert.AreEqual("Invalid criterion: Threshold % must be 0 or more and below 100.", vm.Status);
    }

    /// <summary>The dose-versus-dose source folder fills the doses box until one is chosen there.</summary>
    [TestMethod]
    public void TheSourceFolderIsOfferedUntilADosesFolderIsChosen()
    {
        var main = new MainViewModel((_, _) => Task.FromResult<string?>(null));
        main.ReferenceFolder = @"C:\a";
        Assert.AreEqual(@"C:\a", main.Scans.DosesFolder);
        main.ReferenceFolder = @"C:\ab";
        Assert.AreEqual(@"C:\ab", main.Scans.DosesFolder, "still following: typing into Source goes letter by letter");
        main.Scans.DosesFolder = @"D:\doses";
        main.ReferenceFolder = @"C:\abc";
        Assert.AreEqual(@"D:\doses", main.Scans.DosesFolder, "chosen here, so kept");
        main.Scans.DosesFolder = "";
        main.ReferenceFolder = @"C:\x";
        Assert.AreEqual(@"C:\x", main.Scans.DosesFolder, "emptied, so offered again");

        var options = LaunchOptions.Parse(new[] { "--scans", @"S:\scans", "--doses", @"D:\doses" });
        Assert.AreEqual(@"S:\scans", options.ScanFolder);
        Assert.AreEqual(@"D:\doses", options.DosesFolder);
    }

    /// <summary>
    /// Three rows: a crossplane scan taken from the dose itself (passes everywhere), a depth dose 2% hotter beyond 50 mm
    /// under the strict 1% test (fails beyond), and a pair the batch couldn't compare. The tab lists, filters and draws
    /// them, and the export writes DSC.Profiles' files with the failing pair's plot named in its row.
    /// </summary>
    [TestMethod]
    public void ABatchIsListedFilteredDrawnAndExportedAsTheProfilesToolWritesIt() => OneQueue.Run(ABatchIsListedFilteredDrawnAndExportedAsTheProfilesToolWritesItAsync);

    private async Task ABatchIsListedFilteredDrawnAndExportedAsTheProfilesToolWritesItAsync()
    {
        string folder = Resources();
        var contents = RTFolderReader.Read(folder);
        var dose = contents.Doses.First(d => d.Beam?.BeamName == "X-100A-10.0-1");
        var grid = ComparisonRunner.LoadWithEvilDicom(dose.Dose.SourcePath);
        var plan = ScanDoseMatching.FromPlan(dose.Beam!).Setup!;
        var (frame, refusal) = PhantomFrame.For(dose.Beam, dose.Plan?.SetupFor(dose.Beam!), grid, null);
        Assert.IsNotNull(frame, refusal);
        var beam = new BeamKey(Modality.Photon, 10, false, Distance.FromMillimetres(plan.CrossplaneMm), Distance.FromMillimetres(plan.InplaneMm),
            plan.SsdMm is { } ssd ? Distance.FromMillimetres(ssd) : null);

        Profile FromDose(ScanKey key, IEnumerable<int> mm, Func<double, double> scale)
        {
            var positions = mm.Select(i => new ProfilePoint(Distance.FromMillimetres(i), 1, null));
            var line = DoseLineSampler.Sample(grid, frame!, new Profile(beam, key, positions), dose.Dose.SourcePath).Calculated;
            return new Profile(beam, key, line.Points.Select(p => new ProfilePoint(p.Position, p.Value * 12.345 * scale(p.Position.Millimetres), null)));
        }
        var cross = FromDose(new ScanKey(CurveType.Crossplane, Distance.FromMillimetres(100)), Enumerable.Range(-60, 121), _ => 1);
        var pdd = FromDose(new ScanKey(CurveType.Pdd, null), Enumerable.Range(0, 150), d => d > 50 ? 1.02 : 1);

        string scansDir = TempDir(), outDir = TempDir();
        string file = Path.Combine(scansDir, "sub", "pretend.mcc");
        var crossRef = new ScanRef(file, "sub", 1, cross);
        var pddRef = new ScanRef(file, "sub", 2, pdd);
        var gamma = new ProfileComparisonOptions(1, 1);
        var strict = new ProfileComparisonOptions(1, 0, ProfileTest.Strict);
        var crossResult = ProfileComparison.Compare(cross, grid, frame!, gamma, dose.Dose.SourcePath);
        var pddResult = ProfileComparison.Compare(pdd, grid, frame!, strict, dose.Dose.SourcePath);
        Assert.AreEqual(100.0, crossResult.PassRate, 1e-9);
        Assert.IsTrue(pddResult.PassRate is > 0 and < 100, ProfilePlot.Verdict(pddResult));
        // A pair passes at a pass rate up to its own and fails above it; every point by default (crcrewso, 2026-11-30).
        Assert.IsFalse(pddResult.Passes, "every point, by default");
        double own = Math.Floor(pddResult.PassRate * 100) / 100, above = Math.Ceiling(pddResult.PassRate * 100) / 100 + 0.01;
        var atOwn = ProfileComparison.Compare(pdd, grid, frame!, strict with { PassRatePercent = own }, dose.Dose.SourcePath);
        var overOwn = ProfileComparison.Compare(pdd, grid, frame!, strict with { PassRatePercent = above }, dose.Dose.SourcePath);
        Assert.IsTrue(atOwn.Passes && !ProfileBatchReport.IsFailing(atOwn), ProfilePlot.Verdict(atOwn));
        Assert.IsFalse(overOwn.Passes, ProfilePlot.Verdict(overOwn));
        StringAssert.Contains(ProfilePlot.Verdict(atOwn), FormattableString.Invariant($"pass rate limit {own:0.##}%"));
        var notes = Array.Empty<string>();
        var batch = new ProfileBatchResult
        {
            Rows = new[]
            {
                new ProfilePairRow(crossRef, dose, null, plan, notes, frame, crossResult, null)
                {
                    HeaderCheck = new ScanHeaderCheckResult(100, 200, 0, new[] { "the header says a 100 mm field crossplane, but the scan's field is 200 mm at the SSD" })
                },
                new ProfilePairRow(pddRef, dose, null, plan, notes, frame, pddResult, null),
                new ProfilePairRow(pddRef with { ScanNumber = 3 }, dose, null, plan, notes, null, null, "the dose couldn't be read: test"),
            },
            Unmatched = new[] { new UnmatchedScan(crossRef with { ScanNumber = 4 }, "energy: scan 6 MV, dose 10 MV") },
            UnreadableScans = Array.Empty<(string, string)>(),
            UnreadableDoses = Array.Empty<(string, string)>(),
            ScanFiles = 1, Scans = 4, Doses = 1, Threads = 1, Elapsed = TimeSpan.FromSeconds(1),
        };

        string? pick = outDir;
        var vm = new ScanComparisonViewModel((_, _) => Task.FromResult<string?>(pick));
        vm.SetResult(batch, folder, scansDir, null, null, gamma);
        try
        {
            Assert.AreEqual(3, vm.Rows.Count);
            CollectionAssert.AreEqual(new[] { 1, 2, 3 }, vm.Rows.Select(r => r.Row).ToArray());
            Assert.AreEqual(Path.Combine("sub", "pretend.mcc") + " scan 1", vm.Rows[0].Scan);
            CollectionAssert.AreEqual(new[] { ScanOutcome.Passed, ScanOutcome.Failed, ScanOutcome.NotCompared }, vm.Rows.Select(r => r.Outcome).ToArray());
            CollectionAssert.AreEqual(new[] { "Crossplane", "Depth dose", "Depth dose" }, vm.Rows.Select(r => r.Curve).ToArray());
            Assert.AreEqual("100", vm.Rows[0].Depth);
            Assert.AreEqual("100.00", vm.Rows[0].PassRate);
            Assert.IsTrue(vm.Rows[2].OutcomeText.StartsWith("not compared: the dose couldn't be read"), vm.Rows[2].OutcomeText);
            CollectionAssert.AreEqual(new[] { "10 MV" }, vm.EnergyFilter.Items.Select(i => i.Label).ToArray());
            Assert.AreEqual("All energies", vm.EnergyFilter.Summary);
            Assert.AreEqual(1, vm.Unpaired.Count);
            Assert.IsTrue(vm.Status.Contains("3 pair(s) of 4 scan(s) in 1 file(s) with 1 dose(s); 1 pass every point, 1 fail somewhere, 1 not compared; 1 scan(s) unpaired"), vm.Status);

            // The Reference list goes by the aliases, and keeps the choice while they change (crane, 2026-12-29).
            CollectionAssert.AreEqual(new[] { "Measured", "Calculated" }, vm.References.Select(r => r.Name).ToArray());
            vm.ReferenceChoice = vm.References[1];
            (vm.ScansAlias, vm.DosesAlias) = ("TrueBeam A", "AAA 18");
            CollectionAssert.AreEqual(new[] { "TrueBeam A", "AAA 18" }, vm.References.Select(r => r.Name).ToArray());
            Assert.AreEqual((ProfileReference.Calculated, "AAA 18"), (vm.Reference, vm.ReferenceChoice.Name));
            (vm.ScansAlias, vm.DosesAlias, vm.Reference) = ("", "Calculated", ProfileReference.Measured);
            Assert.AreEqual("Measured", vm.ReferenceChoice.Name);

            // The first row is chosen and drawn.
            Assert.AreSame(vm.Rows[0], vm.SelectedRow);
            Assert.IsNotNull(vm.SelectedResult);
            Assert.IsTrue(vm.SelectedLabels!.Title.EndsWith(": crossplane at 100 mm"), vm.SelectedLabels.Title);
            Assert.IsTrue(vm.CanSavePlot);
            Assert.IsTrue(vm.Details.StartsWith("Row 1: "), vm.Details);
            var multiplot = new ScottPlot.Multiplot();
            ProfilePlot.Fill(multiplot, vm.Rows[1].Pair.Result!, ScanRows.Labels(vm.Rows[1], scansDir));
            Assert.AreEqual(2, ScottPlot.IMultiplotExtensions.Count(multiplot), "curves above, points below");

            // Ctrl click: several rows drawn together, the ones not compared left out; one figure saved for them.
            vm.Choose(new[] { vm.Rows[1], vm.Rows[0], vm.Rows[2] });
            Assert.AreEqual(2, vm.ChosenPairs.Count, "row 3 has no comparison");
            Assert.IsTrue(vm.Details.StartsWith("3 rows chosen (1, 2, 3), 2 drawn together; Row 1: "), vm.Details);
            // A short figure's box: three lines, the first naming the sides (RL38).
            var crossLabels = ScanRows.Labels(vm.Rows[0], scansDir);
            var shortBox = ProfilePlot.ShortSummary(ProfilePlot.Summary(vm.Rows[0].Pair.Result!, crossLabels), vm.Rows[0].Pair.Result!, crossLabels);
            Assert.AreEqual(3, shortBox.Count, string.Join(" | ", shortBox));
            StringAssert.StartsWith(shortBox[0], "field width", "the default set (2026-12-03)");
            StringAssert.EndsWith(shortBox[0], "(measured / calculated)");
            var pddLabels = ScanRows.Labels(vm.Rows[1], scansDir);
            var pddBox = ProfilePlot.ShortSummary(ProfilePlot.Summary(vm.Rows[1].Pair.Result!, pddLabels), vm.Rows[1].Pair.Result!, pddLabels);
            CollectionAssert.AreEqual(new[] { "dmax", "PDD(10", "PDD(20" }, pddBox.Select(l => l.Split(' ')[0]).ToArray());
            var several = new ScottPlot.Multiplot();
            ProfilePlot.FillMany(several, vm.ChosenPairs);
            Assert.AreEqual(2, ScottPlot.IMultiplotExtensions.Count(several));
            StringAssert.StartsWith(ScanRows.PlotFileName(vm.Rows.Take(2).ToArray(), "png"), "0001+1 ");
            Directory.CreateDirectory(outDir);   // the folder picker gives an existing folder
            await vm.SavePlotCommand.ExecuteAsync(null);
            Assert.IsTrue(File.Exists(Path.Combine(outDir, ScanRows.PlotFileName(vm.Rows.Take(2).ToArray(), "png"))), vm.Status);
            vm.Choose(new[] { vm.Rows[0] });
            Assert.AreEqual(1, vm.ChosenPairs.Count);
            Assert.IsTrue(vm.Details.StartsWith("Row 1: "), vm.Details);

            vm.SelectedRow = vm.Rows[2];
            Assert.IsNull(vm.SelectedResult);
            Assert.IsFalse(vm.CanSavePlot);
            Assert.IsTrue(vm.Details.Contains("not compared: the dose couldn't be read"), vm.Details);

            vm.Show = ScanRows.FailingPairs;
            Assert.AreEqual(2, vm.Rows.Single().Row);
            Assert.AreEqual("1 of 3 pairs listed", vm.Listed);
            vm.Show = ScanRows.NotComparedPairs;
            Assert.AreEqual(3, vm.Rows.Single().Row);
            vm.Show = ScanRows.AllPairs;
            vm.SelectedCurve = "Crossplane";
            Assert.AreEqual(1, vm.Rows.Single().Row);
            vm.SelectedCurve = ScanRows.AnyCurve;

            // The header check: a column, a Show choice, the details line and the run's summary.
            Assert.AreEqual("check", vm.Rows[0].HeaderFlag);
            Assert.AreEqual("", vm.Rows[1].HeaderFlag);
            vm.Show = ScanRows.HeaderDisagrees;
            Assert.AreEqual(1, vm.Rows.Single().Row);
            Assert.IsTrue(vm.Details.Contains("CHECK THE SCAN'S HEADER: the header says a 100 mm field"), vm.Details);
            vm.Show = ScanRows.AllPairs;

            var fixedRow = new ScanPairRow
            {
                Row = 1, Pair = vm.Rows[0].Pair with { Scan = vm.Rows[0].Pair.Scan with { HeaderFix = new ScanHeaderFix("sub/pretend.mcc", 1, Energy: 6) } },
                Scan = "", Energy = "", Field = "", Curve = "", Depth = "", DoseFile = "", Plan = "", Beam = "", PassRate = "", Points = "", MaxGamma = "",
                Outcome = ScanOutcome.Passed, OutcomeText = "",
            };
            Assert.AreEqual("fixed, check", fixedRow.HeaderFlag);
            StringAssert.Contains(fixedRow.HeaderHover, "Header fixed by hand: ");
            Assert.AreEqual(1, ScanRows.Filter(new[] { fixedRow, vm.Rows[1] }, (string?)null, null, null, ScanRows.HeaderFixed).Count);

            // Find: every word, anywhere in the row, case and spaces ignored, numbers whole.
            vm.Find = "PRETEND crossplane";
            Assert.AreEqual(1, vm.Rows.Single().Row);
            vm.Find = "10mv \"depth dose\"";
            CollectionAssert.AreEqual(new[] { 2, 3 }, vm.Rows.Select(r => r.Row).ToArray());
            vm.Find = "10 MV";
            Assert.AreEqual(3, vm.Rows.Count, "two words, 10 and mv, each found whole");
            vm.Find = "nothing-like-this";
            Assert.AreEqual(0, vm.Rows.Count);
            Assert.AreEqual("0 of 3 pairs listed", vm.Listed);
            vm.Find = "";

            // Energy and field size: dropdowns of check boxes with All and None; fields follow the ticked energies.
            vm.EnergyFilter.NoneCommand.Execute(null);
            Assert.AreEqual(0, vm.Rows.Count);
            Assert.AreEqual("None", vm.EnergyFilter.Summary);
            Assert.AreEqual(0, vm.FieldFilter.Items.Count, "no energy ticked, no field sizes to offer");
            vm.EnergyFilter.Items[0].IsChecked = true;
            Assert.AreEqual(3, vm.Rows.Count);
            Assert.IsTrue(vm.FieldFilter.Items.Count > 0 && vm.FieldFilter.Items.All(i => i.IsChecked), "fields offered again, all ticked");
            vm.FieldFilter.NoneCommand.Execute(null);
            Assert.AreEqual(0, vm.Rows.Count);
            vm.FieldFilter.AllCommand.Execute(null);
            Assert.AreEqual(3, vm.Rows.Count);

            var r0 = vm.Rows[0];
            var big = new ScanPairRow
            {
                Row = 9, Pair = r0.Pair, Scan = @"10FFF\X10 FFF OPEN 16X16 XY WAT.mcc scan 1", Energy = "10 MV FFF", Field = "16 x 16 cm",
                Curve = r0.Curve, Depth = "150", DoseFile = "", Plan = "", Beam = "", PassRate = "", Points = "", MaxGamma = "",
                Outcome = r0.Outcome, OutcomeText = r0.OutcomeText,
            };
            Assert.IsFalse(ScanRows.Matches(big, new[] { "6x6" }), "6x6 isn't found inside 16x16");
            Assert.IsFalse(ScanRows.Matches(big, new[] { "50mm" }), "nor 50 mm inside 150 mm");
            Assert.IsTrue(ScanRows.Matches(big, new[] { "10fff", "16x16" }));
            var dated = new ScanPairRow
            {
                Row = 10, Pair = r0.Pair, Scan = @"10x\low res wedges\X10 OPEN 20X20 Y IMR 260616 14'16'17.mcc scan 1", Energy = "10 MV",
                Field = "100 x 100 mm", Curve = r0.Curve, Depth = "100", DoseFile = "", Plan = "", Beam = "", PassRate = "", Points = "",
                MaxGamma = "", Outcome = r0.Outcome, OutcomeText = r0.OutcomeText,
            };
            vm.Find = "low res 14'16'17";
            Assert.IsTrue(ScanRows.Matches(dated, ScanRows.Words(vm.Find)), "a time after a date is still its own number");
            Assert.IsTrue(ScanRows.Matches(dated, ScanRows.Words("10 x 10")), "spaces inside a field size don't matter");
            vm.Find = "";
            Assert.AreEqual(3, vm.Rows.Count);

            // Fix a scan's header: the form is filled from the header, and Save writes the scans folder's fixes file.
            Directory.CreateDirectory(scansDir);   // the pretend scan's folder, where its fixes file goes
            HeaderFixViewModel? shown = null;
            string prefilledWedge = "", prefilledField = "", prefilledCurve = "";
            vm.EditHeaderFix = form =>
            {
                shown = form;
                (prefilledWedge, prefilledField, prefilledCurve) = (form.WedgeAngle, form.FieldInplaneMm, form.Curve);
                form.Curve = "Diagonal";   // crcrewso, 2026-11-30: a scan that is "actually a diagonal scan"
                form.FieldInplaneMm = "200";
                form.WedgeAngle = "15";
                form.WedgeDirection = "OUT";
                form.Note = "test";
                return Task.FromResult(HeaderFixOutcome.Save);
            };
            await vm.FixHeaderCommand.ExecuteAsync(vm.Rows[0]);
            Assert.AreEqual("sub/pretend.mcc", shown!.File);
            Assert.AreEqual(("open", vm.Rows[0].Pair.Scan.Profile.Beam.FieldInplane!.Value.Millimetres.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture)),
                (prefilledWedge, prefilledField), "filled from the header");
            Assert.IsFalse(shown.HasFix);
            Assert.IsTrue(shown.HasCheck, "the form says what the header check found");
            Assert.IsTrue(shown.CanSetCurve, "a profile's direction can be set");
            Assert.AreEqual(HeaderFixViewModel.CurveAsFile, prefilledCurve);
            StringAssert.EndsWith(shown.FileSays, ", crossplane profile at 100 mm");
            StringAssert.StartsWith(vm.Status, "Header fix saved for sub/pretend.mcc scan 1: ");
            var saved = ScanHeaderFixes.Load(ScanHeaderFixes.DefaultPath(scansDir)).For("sub/pretend.mcc", 1)!;
            Assert.AreEqual((200.0, 15.0, "OUT", "test"), (saved.FieldInplaneMm!.Value, saved.WedgeAngle!.Value, saved.WedgeDirection, saved.Note));
            Assert.AreEqual(CurveType.PositiveDiagonal, saved.Curve);
            // Saving recalculates the fixed scan (MP3). This one is invented and has no file to read, so it drops out of
            // the rows; the batch is put back to carry on.
            StringAssert.Contains(vm.Status, "Recalculated: 0 pair(s).");
            Assert.IsFalse(vm.Rows.Any(r => r.Scan.StartsWith("sub/pretend.mcc scan 1", StringComparison.Ordinal)), "recalculated without its file");
            vm.SetResult(batch, folder, scansDir, null, null, gamma);
            vm.EditHeaderFix = form => { shown = form; return Task.FromResult(HeaderFixOutcome.Remove); };
            await vm.FixHeaderCommand.ExecuteAsync(vm.Rows[0]);
            Assert.IsTrue(shown.HasFix, "the second time, the form knows there is a fix");
            Assert.AreEqual("test", shown.Note, "and is filled from it");
            Assert.AreEqual("Diagonal", shown.Curve);
            Assert.AreEqual(0, ScanHeaderFixes.Load(ScanHeaderFixes.DefaultPath(scansDir)).Fixes.Count);
            vm.SetResult(batch, folder, scansDir, null, null, gamma);   // the removal recalculated what it touched
            // Apply (crcrewso, 2026-12-21): saves and recalculates with the form still open; Cancel afterwards keeps it.
            vm.EditHeaderFix = async form =>
            {
                form.WedgeAngle = "30";
                form.WedgeDirection = "IN";
                await form.ApplyAsync();
                StringAssert.Contains(vm.Status, "Recalculated:", "applied while the form is open");
                Assert.IsTrue(form.AlreadyApplied);
                StringAssert.StartsWith(form.AppliedNote, "Applied at ");
                return HeaderFixOutcome.Cancel;
            };
            await vm.FixHeaderCommand.ExecuteAsync(vm.Rows[0]);
            Assert.AreEqual(30.0, ScanHeaderFixes.Load(ScanHeaderFixes.DefaultPath(scansDir)).For("sub/pretend.mcc", 1)!.WedgeAngle!.Value,
                "Cancel after Apply keeps what was applied");
            vm.SetResult(batch, folder, scansDir, null, null, gamma);
            vm.EditHeaderFix = form => Task.FromResult(HeaderFixOutcome.Remove);
            await vm.FixHeaderCommand.ExecuteAsync(vm.Rows[0]);
            Assert.AreEqual(0, ScanHeaderFixes.Load(ScanHeaderFixes.DefaultPath(scansDir)).Fixes.Count);
            vm.SetResult(batch, folder, scansDir, null, null, gamma);
            vm.EditHeaderFix = form => { shown = form; return Task.FromResult(HeaderFixOutcome.Cancel); };
            await vm.FixHeaderCommand.ExecuteAsync(vm.Rows[1]);
            Assert.IsFalse(shown.CanSetCurve, "a depth dose's curve can't be set");

            vm.DosePercent = 2;
            Assert.IsTrue(vm.Status.StartsWith("The rows are at Gamma 1%/1 mm/10%, global, measured reference; run again to compare at Gamma 2%/1 mm/10%"), vm.Status);

            // Export: DSC.Profiles' files, with the failing pair's plot named in its row.
            vm.ExportPlots = PlotSelection.Failing;
            await vm.ExportCommand.ExecuteAsync(null);
            string made = Directory.GetDirectories(outDir, "*-vs-*").Single(), stem = Path.GetFileName(made);   // UX35: a folder of its own
            Assert.AreEqual($"Wrote {stem}-results.csv, {stem}-unpaired.csv, {stem}-settings.txt and 1 plot(s) in {made}", vm.Status);
            var results = File.ReadAllLines(Path.Combine(made, stem + "-results.csv"));
            Assert.AreEqual(4, results.Length, "a header and three rows");
            // The default set of metrics, beside the depth-dose ones (crcrewso, 2026-12-03).
            StringAssert.Contains(results[0], "field_width_measured_mm,field_width_calculated_mm,cax_offset_measured_mm,cax_offset_calculated_mm,"
                + "flatness_variance_measured,flatness_variance_calculated,symmetry_point_measured,symmetry_point_calculated,"
                + "wedge_angle_measured_deg,wedge_angle_calculated_deg,dmax_measured_mm");
            string plotFile = Directory.GetFiles(Path.Combine(made, "plots"), "*", SearchOption.AllDirectories).Single();
            Assert.IsTrue(Path.GetFileName(plotFile).StartsWith("0002 pretend s2 "), plotFile);
            Assert.IsTrue(results[2].EndsWith("," + Path.GetRelativePath(made, plotFile)), results[2]);
            Assert.IsTrue(results[1].EndsWith(","), "a passing row has no plot: " + results[1]);
            Assert.AreEqual(2, File.ReadAllLines(Path.Combine(made, stem + "-unpaired.csv")).Length);
            // With curves, as DSC.Profiles --curves writes them: three CSV files.
            string curvesDir = Path.Combine(outDir, "curves");
            ProfileBatchReport.Write(curvesDir, "x", scansDir, folder, gamma, null, null, batch, curves: true, new Dictionary<int, string>());
            CsvEncodingTests.AssertMarked(curvesDir, 3);
            // The settings file names the build that wrote it (release to-do PK7).
            StringAssert.StartsWith(File.ReadAllText(Path.Combine(made, stem + "-settings.txt")), $"DicomStrictCompare {DSC.Library.BuildInfo.Full}, run ");

            // The aliases name the export, its columns and the curves (crcrewso, 2026-12-29); unchanged, the two sides' usual words.
            StringAssert.StartsWith(stem, "Calculated-vs-Measured-");
            StringAssert.StartsWith(results[0], "row,doses_alias,scans_alias,scan_file,");
            StringAssert.StartsWith(results[1], "1,Calculated,Measured,");
            StringAssert.Contains(results[1], ",1 x 1 x 1,", "the grid as text: Excel reads 1/1/1 as a date");
            Assert.AreEqual(("measured", "calculated"), (vm.SelectedLabels!.MeasuredSide, vm.SelectedLabels.CalculatedSide));
            string aliasDir = Path.Combine(outDir, "aliases");
            pick = aliasDir;
            vm.SetResult(batch, folder, scansDir, null, null, gamma, "AAA 18", "Unit A");
            StringAssert.Contains(vm.Status, "Unit A reference");
            vm.SelectedRow = vm.Rows.First(r => r.Pair.Result is not null);
            Assert.AreEqual(("Unit A", "AAA 18"), (vm.SelectedLabels!.MeasuredSide, vm.SelectedLabels.CalculatedSide));
            await vm.ExportCommand.ExecuteAsync(null);
            string named = Directory.GetDirectories(aliasDir).Single();
            StringAssert.StartsWith(Path.GetFileName(named), "AAA_18-vs-Unit_A-");
            StringAssert.StartsWith(File.ReadAllLines(Directory.GetFiles(named, "*-results.csv").Single())[1], "1,AAA 18,Unit A,");

            // Every listed pair's plot, as SVG; the row that wasn't compared has none.
            string listDir = Path.Combine(outDir, "listed");
            pick = listDir;
            vm.PlotFormat = "svg";
            await vm.SaveListedPlotsCommand.ExecuteAsync(null);
            Assert.AreEqual(2, Directory.GetFiles(Directory.GetDirectories(listDir, "*-plots").Single(), "*.svg", SearchOption.AllDirectories).Length, vm.Status);
            Assert.IsTrue(vm.Status.EndsWith("; 1 listed row(s) have no comparison to draw"), vm.Status);
            Assert.ThrowsExactly<ArgumentException>(() => ProfilePlot.Save(crossResult, ScanRows.Labels(vm.Rows[0], scansDir), Path.Combine(listDir, "x.jpg")));
        }
        finally
        {
            if (Directory.Exists(outDir)) Directory.Delete(outDir, recursive: true);
        }
    }

    [TestMethod]
    public void TheFixedDepthsAreDmaxFiveTenAndTwentyCentimetres()
    {
        CollectionAssert.AreEqual(new[] { "dmax", "50 mm", "100 mm", "200 mm" }, BeamLines.FixedDepths.Select(d => d.Label).ToArray());
        CollectionAssert.AreEqual(new double?[] { null, 50, 100, 200 }, BeamLines.FixedDepths.Select(d => d.Mm).ToArray());

        string folder = Resources();
        var match = DoseMatcher.Match(RTFolderReader.Read(folder).Doses, RTFolderReader.Read(folder).Doses, DoseMatchStrategy.PlanUidAndBeamNumber);
        var pair = match.Pairs.First(p => p.Source.Beam?.BeamName == "X-100A-10.0-1");
        var loaded = BeamLines.Load(pair, ComparisonRunner.LoadWithEvilDicom);
        double dmax = BeamLines.DepthOfMaximum(loaded);
        Assert.IsTrue(dmax > 10 && dmax < 40, $"10 MV dmax on the grid is {dmax} mm");

        // "All depths": one crossplane profile per fixed depth, tagged, dmax first.
        var all = BeamLines.ProfilesAtAllDepths(loaded, CurveKind.Crossplane);
        Assert.AreEqual(4, all.Count);
        Assert.IsTrue(all[0].Tag.StartsWith("dmax "), all[0].Tag);
        CollectionAssert.AreEqual(new[] { "50 mm", "100 mm", "200 mm" }, all.Skip(1).Select(c => c.Tag).ToArray());
        Assert.IsTrue(all[2].Title.Contains("at 100 mm depth"), all[2].Title);
        Assert.AreEqual(1, BeamLines.ProfilesAtAllDepths(loaded, CurveKind.DepthDose).Count, "a depth dose has no depths to run through");

        var vm = new GraphViewModel(ComparisonRunner.LoadWithEvilDicom);
        Assert.AreEqual("dmax", vm.Depth!.Label, "dmax is the default");
        Assert.AreEqual("All depths", vm.DepthChoices[^1].Label);
    }
}
