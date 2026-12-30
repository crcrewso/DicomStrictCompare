using DSC.Shared.Logging;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace DSC.Shared.Tests;

/// <summary>The log file (FX43): what it holds, what it leaves out, and that it never gets in the way.</summary>
[TestClass]
public class AppLogTests
{
    private string _folder = null!;

    [TestInitialize] public void MakeFolder() => _folder = Directory.CreateTempSubdirectory("dsc-log-").FullName;
    [TestCleanup] public void RemoveFolder() => Directory.Delete(_folder, recursive: true);

    /// <summary>A log DSC still has open. File.ReadAllText refuses one on Windows, since it doesn't allow for another writer.</summary>
    private static string ReadOpen(string path)
    {
        using var reader = new StreamReader(new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete));
        return reader.ReadToEnd();
    }

    [TestMethod]
    [DataRow("Not read: /data/SMITH, JOHN/RD 1.dcm: PixelData is absent", "Not read: <path>.dcm: PixelData is absent")]
    [DataRow(@"Not read: D:\Export\SMITH, JOHN (12345)\RD.dcm: denied", "Not read: <path>.dcm: denied")]
    [DataRow(@"Reading reference folder \\server\share\SMITH JOHN and its subfolders", "Reading reference folder <path>")]
    [DataRow("Could not find file '/data/SMITH/RD.12345.dcm'.", "Could not find file '<path>.dcm'.")]
    [DataRow("Access to the path '/data/O'SMITH, JOHN/x' is denied.", "Access to the path '<path>' is denied.")]
    [DataRow("DicomFormatException: SMITH JOHN 12345.dcm: BitsAllocated is absent.", "DicomFormatException: <file>.dcm: BitsAllocated is absent.")]
    [DataRow("SMITH JOHN.DCM has no PixelData.", "<file>.dcm has no PixelData.")]
    [DataRow("No position lies inside the dose grid of /data/SMITH/RD.1.2.840.", "No position lies inside the dose grid of <path>")]
    [DataRow("Line 41: cannot read a position from 'Fennimore, Cy'.", "Line 41: cannot read a position from <text>.")]
    [DataRow("line 1 should be BEGIN_SCAN_DATA, not 'O'SMITH, JOHN DOB 1950-01-01'.", "line 1 should be BEGIN_SCAN_DATA, not <text>.")]
    [DataRow("The input string 'SMITH /12345' was not in a correct format.", "The input string <text>")]
    [DataRow("The scans' overlap isn't enough, and couldn't be compared.", "The scans' overlap isn't enough, and couldn't be compared.")]
    [DataRow("   at DSC.Library.Reader.Read(String path) in /home/builder/src/Reader.cs:line 41", "   at DSC.Library.Reader.Read(String path) in Reader.cs:line 41")]
    [DataRow("Comparing 3 pair(s) at 2 criteria: Strict 3%/2 mm/10%, global; Gamma 1%/1 mm/10%, local", "Comparing 3 pair(s) at 2 criteria: Strict 3%/2 mm/10%, global; Gamma 1%/1 mm/10%, local")]
    [DataRow("E15 06X / 10x10, grid 2.5/2.5/3 mm", "E15 06X / 10x10, grid 2.5/2.5/3 mm")]
    public void NamesAreLeftOut(string said, string logged) => Assert.AreEqual(logged, LogNames.Without(said));

    [TestMethod]
    public void AFolderOrFileNamedBareIsLeftOutToo()
    {
        Assert.AreEqual("<name>: 3 plan(s), 7 dose(s)", LogNames.Without("SMITH, JOHN: 3 plan(s), 7 dose(s)", "/data/SMITH, JOHN/"));
        Assert.AreEqual("<name>: PixelSpacing needs two values.", LogNames.Without("RD.1.2.840.12345: PixelSpacing needs two values.", "/data/RD.1.2.840.12345"));
    }

    /// <summary>A folder called "reference" or "scans" took the word out of DSC's own lines (FX51).</summary>
    [TestMethod]
    public void AFolderCalledOneOfOurWordsLeavesTheLinesReadable()
    {
        Assert.AreEqual("Global reference dose: Volume maximum; 12 scans", LogNames.Without("Global reference dose: Volume maximum; 12 scans", "/data/reference", @"D:\Scans"));
        Assert.AreEqual("Reading reference folder <path>", LogNames.Without("Reading reference folder /data/SMITH/reference and its subfolders", "/data/SMITH/reference"));
    }

    [TestMethod]
    [DataRow("Unable to load DLL 'OpenCL.dll' or one of its dependencies: The specified module could not be found.")]
    [DataRow("Unable to load shared library 'OpenCL' or one of its dependencies.")]
    public void AMissingDriverKeepsItsName(string said) => Assert.AreEqual(said, LogNames.Without(said));

    /// <summary>A run refused over its header fixes left nothing in the log (FX51).</summary>
    [TestMethod]
    public async Task ARunRefusedOverItsHeaderFixesIsLogged()
    {
        string scans = Directory.CreateDirectory(Path.Combine(_folder, "SMITH")).FullName;
        File.WriteAllText(DSC.Library.Profiles.ScanHeaderFixes.DefaultPath(scans), "{ not json");
        using var log = AppLog.Open(Path.Combine(_folder, "logs"));
        await new ViewModels.ScanComparisonViewModel((_, _) => Task.FromResult<string?>(null), log) { DosesFolder = scans, ScansFolder = scans }.RunCommand.ExecuteAsync(null);
        await new ViewModels.ScanSetViewModel((_, _) => Task.FromResult<string?>(null), log) { FolderA = scans, FolderB = scans }.RunCommand.ExecuteAsync(null);
        string text = ReadOpen(log.FilePath!);
        StringAssert.Contains(text, "Doses vs scans, not started: The header fixes in <path>.json: ");
        StringAssert.Contains(text, "Scans vs scans, not started: The header fixes in <path>.json: ");
        Assert.IsFalse(text.Contains("SMITH"), text);
    }

    [TestMethod]
    public void ALogHasTheBuildTheComputerEachRunAndItsEnd()
    {
        string path;
        using (var log = AppLog.Open(_folder))
        {
            path = log.FilePath!;
            var run = log.Start("Doses vs doses", new[] { "Criteria: Gamma 3%/2 mm/10%, global" }, "/data/SMITH", "/data/JONES");
            run.Progress("SMITH: 3 plan(s), 7 dose(s), 0 unpaired, 0 unreadable");
            run.Progress("120 of 2537 doses compared");
            run.Errors("pair(s) not compared", new (string?, string?, string?)[] { (null, "a", "b"), ("RD12345: broken", "/data/SMITH/RD12345", null), ("RD67890: broken", "/data/SMITH/RD67890", null) });
            try { throw new InvalidOperationException("no beam for /data/SMITH/x"); } catch (InvalidOperationException ex) { run.Failed("The run", ex); }
            StringAssert.Contains(run.Text, "Gamma 3%/2 mm/10%, global");
            StringAssert.Contains(run.Text, DSC.Library.BuildInfo.Line());
            Assert.IsFalse(ReadOpen(path).Contains("Closed."), "still open, and readable while it is");
        }
        string text = File.ReadAllText(path);
        foreach (string wanted in new[] { DSC.Library.BuildInfo.Line(), "Doses vs doses: started", "<name>: 3 plan(s)", "2 pair(s) not compared: <name>: broken", "InvalidOperationException", "AppLogTests.cs:line", "Closed." })
            StringAssert.Contains(text, wanted);
        foreach (string left in new[] { "SMITH", "JONES", "12345", "67890", "/data", "of 2537", Environment.UserName + "/", Environment.MachineName })
            Assert.IsFalse(text.Contains(left, StringComparison.Ordinal), $"\"{left}\" in the log:\n{text}");
    }

    [TestMethod]
    public void TheLastTwentyAreKeptAndNothingElseIsTouched()
    {
        string other = Path.Combine(_folder, "notes.log");
        File.WriteAllText(other, "mine");
        for (int n = 0; n < 25; n++)
        {
            string old = Path.Combine(_folder, $"DSC-20260101-0000{n:00}Z-1.log");
            File.WriteAllText(old, "");
            File.SetLastWriteTimeUtc(old, new DateTime(2026, 1, 1, 0, 0, n, DateTimeKind.Utc));
        }
        using var log = AppLog.Open(_folder);
        var left = Directory.GetFiles(_folder, "DSC-*.log").Select(Path.GetFileName).ToArray();
        Assert.AreEqual(20, left.Length);
        CollectionAssert.Contains(left, Path.GetFileName(log.FilePath));
        CollectionAssert.Contains(left, "DSC-20260101-000024Z-1.log");
        CollectionAssert.DoesNotContain(left, "DSC-20260101-000005Z-1.log");
        Assert.AreEqual("mine", File.ReadAllText(other));
    }

    [TestMethod]
    public void AFolderThatCantBeWrittenSaysSoAndStopsNothing()
    {
        string file = Path.Combine(_folder, "a file");
        File.WriteAllText(file, "");
        using var log = AppLog.Open(Path.Combine(file, "logs"));
        Assert.IsNull(log.FilePath);
        Assert.IsNotNull(log.Problem);
        log.Write("nothing");
        var run = log.Start("Scans vs scans", Array.Empty<string>());
        StringAssert.Contains(run.Text, "Scans vs scans: started", "the export's copy doesn't need the file");
    }

    /// <summary>What a scan file holds stays in the window (crane, 2026-12-30): the log and the export's copy leave it out.</summary>
    [TestMethod]
    [DataRow("Fennimore, Cy  DOB 1950-01-01  MRN 0012345\nmore", "'Fennimore, Cy  DOB 1950-01-01  MRN 00123…'")]
    [DataRow("Fennimore,\u0085Cy 0012345\nmore", "'Fennimore, Cy 0012345'")]
    [DataRow("BEGIN_SCAN_DATA\nBEGIN_SCAN Fennimore 0012345\n", "'BEGIN_SCAN Fennimore 0012345'")]
    [DataRow("BEGIN_SCAN_DATA\nBEGIN_SCAN 1\nBEGIN_DATA\n\tFennimore\t0012345\n", "'Fennimore'")]
    public void AnUnreadableScanFilesContentsAreLeftOut(string holds, string quoted)
    {
        string scan = Path.Combine(_folder, "x.mcc");
        File.WriteAllText(scan, holds, System.Text.Encoding.Latin1);
        var ex = Assert.ThrowsExactly<DSC.Library.Results.PTW.MCCFormatException>(() => DSC.Library.Results.PTW.MCCParser.ParseFile(scan));
        StringAssert.Contains(ex.Message, quoted);
        using var log = AppLog.Open(_folder);
        var run = log.Start("Scans vs scans", Array.Empty<string>(), _folder);
        run.Errors("file(s) or folder(s) not read", new[] { ((string?)ex.Message, (string?)scan, (string?)null) });
        run.Failed("The run", ex);
        foreach (string text in new[] { run.Text, ReadOpen(log.FilePath!) })
        {
            StringAssert.Contains(text, "<text>");
            foreach (string left in new[] { "Fennimore", "Cy", "1950", "00123" }) Assert.IsFalse(text.Contains(left), $"\"{left}\" in:\n{text}");
        }
    }

    [TestMethod]
    public void AFullLogStops()
    {
        using var log = AppLog.Open(_folder);
        for (int n = 0; n < 1400; n++) log.Write(new string('x', 1_000_000));
        Assert.IsNotNull(log.Problem);
        Assert.IsTrue(new FileInfo(log.FilePath!).Length < AppLog.MostCharacters + 100_000);
        StringAssert.EndsWith(File.ReadAllText(log.FilePath!).TrimEnd(), "nothing more is written to it.");
    }

    /// <summary>
    /// The window's own path: folders and files named as an export names them, one dose cut short and one in a DICOM encoding
    /// DSC can't read. The log says what went wrong with each, names nobody, and goes with the results.
    /// </summary>
    [TestMethod]
    public void ARunThroughTheWindowLogsWhatWentWrongAndNamesNobody() => OneQueue.Run(async () =>
    {
        string resources = ComparisonRunnerTests.Resources();
        string reference = Directory.CreateDirectory(Path.Combine(_folder, "SMITH, JOHN 12345")).FullName, evaluated = Directory.CreateDirectory(Path.Combine(_folder, "JONES 67890")).FullName;
        string dose = Directory.GetFiles(resources, "RD.UnitTest.P1 5 mm.*.dcm").OrderBy(f => f, StringComparer.Ordinal).First(), plan = Directory.GetFiles(resources, "RP.UnitTest.P1 5 mm*.dcm").Single();
        File.Copy(dose, Path.Combine(reference, "RD.12345.dcm"));
        File.Copy(plan, Path.Combine(reference, "RP.12345.dcm"));
        File.Copy(plan, Path.Combine(evaluated, "RP.67890.dcm"));
        byte[] whole = File.ReadAllBytes(dose);
        File.WriteAllBytes(Path.Combine(evaluated, "RD.67890.dcm"), whole[..(whole.Length * 2 / 3)]);
        // A transfer syntax nobody has.
        int syntax = whole.AsSpan().IndexOf("1.2.840.10008.1.2"u8);
        Assert.IsTrue(syntax is > 0 and < 1000);
        whole[syntax + 14] = (byte)'9';
        File.WriteAllBytes(Path.Combine(evaluated, "RD JONES 67890.dcm"), whole);
        string export = Directory.CreateDirectory(Path.Combine(_folder, "out")).FullName;

        using var log = AppLog.Open(Path.Combine(_folder, "logs"));
        var vm = new ViewModels.MainViewModel((_, _) => Task.FromResult<string?>(export), logFile: log)
        {
            ReferenceFolder = reference, EvaluatedFolder = evaluated, ExportPlots = DSC.Plots.PlotSelection.None,
        };
        await vm.RunCommand.ExecuteAsync(null);
        Assert.IsTrue(vm.Rows.Count > 0 && vm.Rows.All(r => !r.Succeeded), vm.Status);
        await vm.ExportCommand.ExecuteAsync(null);

        Console.WriteLine(ReadOpen(log.FilePath!));
        string file = ReadOpen(log.FilePath!), copy = File.ReadAllText(Directory.GetFiles(export, "*-log.txt", SearchOption.AllDirectories).Single());
        foreach (string text in new[] { file, copy })
        {
            foreach (string wanted in new[] { "Doses vs doses: started", "Engine: Hand-written original", "Not read: <path>.dcm: ", "row(s) not compared: ", "0 of 2 compared in " })
                StringAssert.Contains(text, wanted);
            foreach (string left in new[] { "SMITH", "JONES", "12345", "67890", _folder })
                Assert.IsFalse(text.Contains(left, StringComparison.OrdinalIgnoreCase), $"\"{left}\" in:\n{text}");
        }
        StringAssert.Contains(file, "Exported, with 0 plot(s)");
    });

    [TestMethod]
    public void AScansRunLogsAndExportsItsLogToo() => OneQueue.Run(async () =>
    {
        string scan = Directory.GetFiles(Path.Combine(ComparisonRunnerTests.Resources(), "ptw scans"), "*.mcc").Single();
        string a = Directory.CreateDirectory(Path.Combine(_folder, "SMITH A")).FullName, b = Directory.CreateDirectory(Path.Combine(_folder, "SMITH B")).FullName;
        File.Copy(scan, Path.Combine(a, "SMITH.mcc"));
        File.Copy(scan, Path.Combine(b, "SMITH.mcc"));
        File.WriteAllText(Path.Combine(b, "SMITH 2.mcc"), "not a scan");
        string export = Directory.CreateDirectory(Path.Combine(_folder, "out")).FullName;
        using var log = AppLog.Open(Path.Combine(_folder, "logs"));
        var vm = new ViewModels.ScanSetViewModel((_, _) => Task.FromResult<string?>(export), log) { FolderA = a, FolderB = b, ExportPlots = DSC.Plots.PlotSelection.None };
        await vm.RunCommand.ExecuteAsync(null);
        Assert.IsTrue(vm.HasResult, vm.Status);
        await vm.ExportCommand.ExecuteAsync(null);
        string copy = File.ReadAllText(Directory.GetFiles(export, "*-log.txt", SearchOption.AllDirectories).Single());
        StringAssert.Contains(copy, "Scans vs scans: started");
        StringAssert.Contains(copy, "file(s) or folder(s) not read: ");
        Assert.IsFalse(ReadOpen(log.FilePath!).Contains("SMITH", StringComparison.OrdinalIgnoreCase), ReadOpen(log.FilePath!));
        Console.WriteLine(copy);
    });
}
