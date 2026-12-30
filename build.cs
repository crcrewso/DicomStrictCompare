#!/usr/bin/env dotnet
#:package Bullseye@6.3.0
#:package SimpleExec@13.1.0
#:property PublishAot=false

// The project's tasks (crcrewso, 2026-12-04 and 2026-12-29). From the repository root, on any OS:
//   dotnet build.cs                      lists them
//   dotnet build.cs build test           runs some, in order
//   dotnet build.cs run                  builds DSC and opens it
//   dotnet build.cs publish -o <folder> --version-suffix beta.1
// (or dotnet run build.cs -- <the same>)
// Needs only the .NET SDK. The user guide also needs uv, or Python with docs/requirements.txt installed; without a
// working one it's skipped with a warning and everything else still runs.

using System.ComponentModel;
using System.Runtime.InteropServices;
using SimpleExec;
using static Bullseye.Targets;
using static SimpleExec.Command;

string root = (string)AppContext.GetData("EntryPointFileDirectoryPath")!;
string code = Path.Combine(root, "DicomStrictCompare");
string window = Path.Combine("apps", "DSC.AvaloniaApp"), docs = Path.Combine(root, "docs"), guide = Path.Combine(docs, "_build", "html");

var asked = args.ToList();
string? versionSuffix, output;
try
{
    versionSuffix = Value("--version-suffix", "a value, for example beta.1");
    output = (Value("-o", "a folder") ?? Value("--output", "a folder")) is { } folder ? Path.GetFullPath(folder) : null;
    if (output is not null && !asked.Contains("build") && !asked.Contains("publish")) throw new ArgumentException("-o goes with build or publish");
}
catch (ArgumentException ex) { Console.Error.WriteLine(ex.Message); return 2; }
if (asked.Count == 0) asked.Add("--list-targets");
string? guideProblem = null;

Target("build", "Build every project (Release); with -o <folder>, DSC goes there too", async () =>
{
    await RunAsync("dotnet", "build DicomStrictCompare.slnx -c Release", code);
    // dotnet refuses -o for a whole solution, so it gets the window's program (crcrewso, 2026-12-30).
    if (output is not null && asked.Contains("build")) await RunAsync("dotnet", ["build", window, "-c", "Release", "-o", output], code);
});

Target("run", "Build DSC and open its window", () => RunAsync("dotnet", ["run", "--project", window, "-c", "Release"], code));

Target("test", "Run both test suites (several minutes)", dependsOn: ["build"],
    () => RunAsync("dotnet", "test DicomStrictCompare.slnx -c Release --no-build", code));

Target("coverage", "Test coverage, into DicomStrictCompare/coverage/report (slow: see CONTRIBUTING.md for one area)", async () =>
{
    string raw = Path.Combine(code, "coverage", "raw");
    if (Directory.Exists(raw)) Directory.Delete(raw, recursive: true);   // else the report merges earlier runs in
    await RunAsync("dotnet", "tool restore", code);
    await RunAsync("dotnet", "test DicomStrictCompare.slnx --settings coverage.runsettings --results-directory coverage/raw "
        + "--filter TestCategory!=WholeGrid", code);
    await RunAsync("dotnet", ["reportgenerator", "-reports:coverage/raw/*/coverage.cobertura.xml", "-targetdir:coverage/report",
        "-reporttypes:Html;TextSummary"], code);
});

Target("docs", "Build the user guide, which the window's Help then carries (needs uv, or Python with Sphinx)", BuildGuideAsync);

Target("publish", "Make one self-contained program, with the guide, at the repository root or in -o <folder>", dependsOn: ["docs"], async () =>
{
    // crcrewso, 2026-12-29. Not named DicomStrictCompare: on Linux that is the source folder.
    string system = OperatingSystem.IsWindows() ? "win" : OperatingSystem.IsLinux() ? "linux"
        : throw new InvalidOperationException("publish makes a program for Windows or Linux only");
    string rid = $"{system}-{RuntimeInformation.OSArchitecture.ToString().ToLowerInvariant()}";
    string made = Path.Combine(code, "artifacts", "publish"), extension = OperatingSystem.IsWindows() ? ".exe" : "";
    if (Directory.Exists(made)) Directory.Delete(made, recursive: true);
    string[] options = ["publish", window, "-c", "Release", "-r", rid, "--self-contained",
        "-p:PublishSingleFile=true", "-p:IncludeNativeLibrariesForSelfExtract=true", "-o", made];
    await RunAsync("dotnet", versionSuffix is null ? options : [.. options, $"-p:VersionSuffix={versionSuffix}"], code);

    string program = Path.Combine(made, "DicomStrictCompare" + extension), target = Path.Combine(output ?? root, "DSC-v2-Beta" + extension);
    Directory.CreateDirectory(output ?? root);
    var beside = Directory.GetFiles(made, "*", SearchOption.AllDirectories).Where(f => f != program).Select(Path.GetFileName).ToList();
    if (beside.Count > 0) throw new InvalidOperationException("the program isn't one file: also " + string.Join(", ", beside));
    try { File.Move(program, target, overwrite: true); }
    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
    {
        throw new InvalidOperationException($"couldn't replace {target} (is it running?): {ex.Message}");
    }
    Directory.Delete(made, recursive: true);
    Console.WriteLine($"The program is {target} ({new FileInfo(target).Length / 1_000_000} MB, {rid}).");
});

try { await RunTargetsWithoutExitingAsync(asked, messageOnly: ex => ex is ExitCodeException or InvalidOperationException); }
catch (Exception ex) when (ex is Bullseye.TargetFailedException or Bullseye.InvalidUsageException)
{
    if (ex is Bullseye.InvalidUsageException) Console.Error.WriteLine(ex.Message);
    return 1;   // Bullseye has said which target failed, and why
}
if (guideProblem is null) return 0;
Warn("finished without a new user guide; the reason is above.");
return asked.Contains("docs") ? 1 : 0;   // asked for by name, so a script (the release workflow) can tell

// Takes an option and its value out of what was asked for; null when it isn't there.
string? Value(string option, string needs)
{
    int at = asked.IndexOf(option);
    if (at < 0) return null;
    if (at + 1 >= asked.Count || asked[at + 1].StartsWith('-')) throw new ArgumentException($"{option} needs {needs}");
    string value = asked[at + 1];
    asked.RemoveRange(at, 2);
    return value;
}

// Tries uv, then Python's own Sphinx. Never fails: the guide is an extra. It's built aside and swapped in only when whole, so a
// failed build leaves the last good guide.
async Task BuildGuideAsync()
{
    string made = Path.Combine(docs, "_build", "new");
    string[] sphinx = ["-q", "-W", docs, made];
    (string Tool, string[] Args)[] ways =
    [
        ("uv", ["run", "-q", "--no-project", "--with-requirements", Path.Combine(docs, "requirements.txt"), "sphinx-build", .. sphinx]),
        ("python3", ["-m", "sphinx", .. sphinx]),
        ("python", ["-m", "sphinx", .. sphinx]),
    ];
    var problems = new List<string>();
    foreach (var (tool, arguments) in ways)
    {
        if (Directory.Exists(made)) Directory.Delete(made, recursive: true);
        try
        {
            await RunAsync(tool, arguments, root);
            if (Directory.Exists(guide)) Directory.Delete(guide, recursive: true);
            Directory.Move(made, guide);
            Console.WriteLine($"The user guide is in {Path.GetRelativePath(root, guide)}, built with {tool}.");
            return;
        }
        catch (Win32Exception) { problems.Add($"{tool} isn't installed"); }
        catch (ExitCodeException ex) { problems.Add($"{tool} failed (exit code {ex.ExitCode}; its messages are above)"); }
        catch (IOException ex) { problems.Add($"{tool}: {ex.Message}"); }
    }
    guideProblem = string.Join("; ", problems);
    Warn($"the user guide wasn't built, carrying on {(Directory.Exists(guide) ? "with the last one that was" : "without it")}: {guideProblem}");
}

static void Warn(string text)
{
    Console.ForegroundColor = ConsoleColor.Yellow;
    Console.Error.WriteLine("warning: " + text);
    Console.ResetColor();
}
