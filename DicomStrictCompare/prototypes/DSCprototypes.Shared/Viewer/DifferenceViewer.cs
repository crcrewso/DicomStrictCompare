using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using DSClibrary;
using DSClibrary.Comparing;
using DSClibrary.Gamma;
using DSClibrary.Maps;
using DSClibrary.Matching;
using DSClibrary.Results.DICOM;

namespace DSCprototypes.Shared.Viewer;

/// <summary>
/// What the viewer page shows: the map files, the frame, the criterion and its counts (the page reads it as info.json).
/// <see cref="Test"/> is "gamma", "dta" (the strict test) or "none"; <see cref="Criterion"/> names every parameter.
/// </summary>
public sealed record ViewerMaps(
    string Folder, string Title, string SourceFile, string TargetFile, string FrameNote, string Criterion,
    double SourceMaximumGy, double CutoffPercent, int Evaluated, int Failed, int PercentEvaluated,
    double[] GridSpacingMm, int[] GridShape, string[] Volumes,
    string Test = "gamma", bool Local = false, double ReferenceGy = 0, string ReferenceNote = "");

/// <summary>
/// Turns a pair of doses into the files NiiVue opens (crcrewso, 2026-11-18): the source dose, the gamma map and the
/// signed % difference, as NIfTI in the beam frame (<see cref="BeamFrame"/>), on the source grid. Front-end free, so
/// both GUIs can host the page.
/// </summary>
public static class DifferenceViewer
{
    public const string DoseFile = "dose.nii", GammaFile = "gamma.nii", DtaFile = "dta.nii", PercentFile = "percent.nii", InfoFile = "info.json";

    /// <summary>Global gamma against the source's volume maximum: <see cref="Prepare(string, string, Criterion, MaximumKind, string, IProgress{string}?, CancellationToken)"/> with Global Max.</summary>
    public static ViewerMaps Prepare(string sourcePath, string targetPath, GammaOptions gamma, double cutoffPercent, string folder,
        IProgress<string>? progress = null, CancellationToken cancellation = default) =>
        Prepare(sourcePath, targetPath, Criterion.ForGamma(gamma with { LowerPercentDoseCutoff = cutoffPercent }), MaximumKind.GlobalMax,
            folder, progress, cancellation);

    /// <summary>
    /// Reads both doses, finds the source's plan beam for the frame and the maximum, computes the maps under
    /// <paramref name="criterion"/> as the comparison does (<see cref="DifferenceMap"/>) and writes them to <paramref name="folder"/>.
    /// </summary>
    public static ViewerMaps Prepare(string sourcePath, string targetPath, Criterion criterion, MaximumKind maximum, string folder,
        IProgress<string>? progress = null, CancellationToken cancellation = default)
    {
        Directory.CreateDirectory(folder);
        progress?.Report($"Reading {Path.GetFileName(sourcePath)}");
        var source = DoseGridReader.Read(sourcePath);
        var withPlan = FindPlan(sourcePath);
        var (frame, refusal) = BeamFrame.For(withPlan?.Beam, withPlan?.Beam is { } b ? withPlan.Plan?.SetupFor(b) : null, source);
        if (frame is null) throw new InvalidOperationException("Can't place the beam frame: " + refusal);
        progress?.Report($"Frame: {frame.Note}");
        progress?.Report($"Reading {Path.GetFileName(targetPath)}");
        var target = DoseGridReader.Read(targetPath);
        cancellation.ThrowIfCancellationRequested();
        var reference = ReferenceMaximum.For(source, withPlan?.Beam, maximum);
        progress?.Report($"Computing {Describe(criterion, reference, criterion.Dta.Threshhold * 100)} and the % difference");
        var map = DifferenceMap.Compute(source, target, criterion, reference, cancellation);
        return Write(map, frame, sourcePath, targetPath, folder, withPlan, progress);
    }

    /// <summary>Writes already computed maps, so a caller holding the grids can skip the reads.</summary>
    public static ViewerMaps Write(DifferenceMap map, BeamFrame frame, string sourcePath, string targetPath, string folder,
        RTDoseWithPlan? source = null, IProgress<string>? progress = null)
    {
        Directory.CreateDirectory(folder);
        var volumes = new List<string> { DoseFile };
        NiftiWriter.Write(Path.Combine(folder, DoseFile), map.SourceDose, map.Grid, frame, "source dose, Gy");
        if (map.Gamma is { } g) { NiftiWriter.Write(Path.Combine(folder, GammaFile), g, map.Grid, frame, "gamma, capped at 3"); volumes.Add(GammaFile); }
        if (map.DtaFailures is { } f) { NiftiWriter.Write(Path.Combine(folder, DtaFile), f, map.Grid, frame, "strict test: 0 passed, 1 failed"); volumes.Add(DtaFile); }
        NiftiWriter.Write(Path.Combine(folder, PercentFile), map.PercentDifference, map.Grid, frame,
            map.LocalPercent ? "target - source, % of source voxel" : "target - source, % of reference max");
        volumes.Add(PercentFile);
        string criterion = map.Criterion is { } c ? Describe(c, map.Reference, map.CutoffPercent) : "the % difference only";
        string test = map.Gamma is not null ? "gamma" : map.DtaFailures is not null ? "dta" : "none";
        string title = source?.Beam is { } beam
            ? $"{source.Plan?.RTPlanLabel ?? "plan"} / {beam.BeamName ?? beam.BeamNumber?.ToString(CultureInfo.InvariantCulture) ?? "beam"}"
            : Path.GetFileNameWithoutExtension(sourcePath);
        var maps = new ViewerMaps(folder, title, Path.GetFileName(sourcePath), Path.GetFileName(targetPath), frame.Note, criterion,
            map.SourceMaximum, map.CutoffPercent, map.Evaluated, map.Failed, map.PercentEvaluated,
            new[] { map.Grid.XRes, map.Grid.YRes, map.Grid.ZRes }, new[] { map.Grid.DimensionX, map.Grid.DimensionY, map.Grid.DimensionZ },
            volumes.ToArray(), test, map.LocalPercent, map.Reference.Dose, map.Reference.Note);
        File.WriteAllText(Path.Combine(folder, InfoFile), JsonSerializer.Serialize(maps, ViewerJson.Default.ViewerMaps));
        progress?.Report($"Maps written to {folder}");
        return maps;
    }

    /// <summary>
    /// Every parameter of a criterion in words, as the comparison applies it: the test, its tolerances, global or local,
    /// and the threshold as a percent of the maximum used, with that maximum and how it was chosen.
    /// </summary>
    public static string Describe(Criterion c, ReferenceMaximum reference, double thresholdPercent)
    {
        var inv = CultureInfo.InvariantCulture;
        string test = c.Gamma is { } g
            ? string.Create(inv, $"gamma {g.DosePercentThreshold:0.##} % / {g.DistanceThreshold:0.##} mm")
            : c.Dta.UseMM && c.Dta.Distance > 0
                ? string.Create(inv, $"strict test {c.Dta.Tolerance * 100:0.##} % / {c.Dta.Distance:0.##} mm")
                : string.Create(inv, $"strict test {c.Dta.Tolerance * 100:0.##} %, dose difference only");
        return string.Create(inv, $"{test}, {(c.Global ? "global" : "local")}, threshold {thresholdPercent:0.##} % of {reference.Dose:0.###} Gy ({reference.Note})")
            + (c.Gamma is null ? "" : string.Create(inv, $", gamma capped at {DifferenceMap.GammaCap:0}"));
    }

    /// <summary>The dose with its plan beam, from the dose's own folder (its plan is exported beside it), else its parent's tree.</summary>
    public static RTDoseWithPlan? FindPlan(string dosePath)
    {
        string full = Path.GetFullPath(dosePath);
        string? folder = Path.GetDirectoryName(full);
        foreach (bool recursive in new[] { false, true })
        {
            if (folder is null) break;
            var root = recursive ? Directory.GetParent(folder)?.FullName ?? folder : folder;
            var found = RTFolderReader.Read(root, recursive: recursive, headersOnly: true).Doses
                .FirstOrDefault(d => string.Equals(Path.GetFullPath(d.Dose.SourcePath), full, StringComparison.Ordinal));
            if (found?.Beam is not null) return found;
        }
        return null;
    }
}

/// <summary>Source-generated, so it also works where reflection-based JSON is off (file-based apps, trimming).</summary>
[JsonSourceGenerationOptions(WriteIndented = true)]
[JsonSerializable(typeof(ViewerMaps))]
internal sealed partial class ViewerJson : JsonSerializerContext;
