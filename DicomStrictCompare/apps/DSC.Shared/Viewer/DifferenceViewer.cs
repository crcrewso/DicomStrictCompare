using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using DSC.Library;
using DSC.Library.Comparing;
using DSC.Library.Gamma;
using DSC.Library.Maps;
using DSC.Library.Matching;
using DSC.Library.Results.DICOM;

namespace DSC.Shared.Viewer;

/// <summary>
/// What the viewer page shows: the map files, the frame, the criterion and its counts (the page reads it as info.json).
/// <see cref="Test"/> is "gamma", "dta" (the strict test) or "none"; <see cref="Criterion"/> names every parameter.
/// </summary>
public sealed record ViewerMaps(
    string Folder, string Title, string SourceFile, string TargetFile, string FrameNote, string Criterion,
    double SourceMaximumGy, double ThresholdPercent, int Evaluated, int Failed, int DifferenceEvaluated,
    double[] GridSpacingMm, int[] GridShape, string[] Volumes,
    string Test = "gamma", bool Local = false, double ReferenceGy = 0, string ReferenceNote = "", string GammaBy = "");

/// <summary>
/// Turns a pair of doses into the files NiiVue opens (crcrewso, 2026-11-18): the source dose, the gamma map and the
/// signed % difference, as NIfTI in the beam frame (<see cref="BeamFrame"/>), on the source grid. Front-end free, so
/// both GUIs can host the page.
/// </summary>
public static class DifferenceViewer
{
    public const string DoseFile = "dose.nii", GammaFile = "gamma.nii", DtaFile = "dta.nii", PercentFile = "percent.nii", InfoFile = "info.json";

    /// <summary>Global gamma against the source's volume maximum: <see cref="Prepare(string, string, Criterion, MaximumKind, string, IProgress{string}?, CancellationToken)"/> with Global Max.</summary>
    public static ViewerMaps Prepare(string sourcePath, string targetPath, GammaOptions gamma, double thresholdPercent, string folder,
        IProgress<string>? progress = null, CancellationToken cancellation = default) =>
        Prepare(sourcePath, targetPath, Criterion.ForGamma(gamma with { LowDoseThresholdPercent = thresholdPercent }), MaximumKind.GlobalMax,
            folder, progress, cancellation);

    /// <summary>
    /// Reads both doses, finds the source's plan beam for the frame and the maximum, computes the maps under
    /// <paramref name="criterion"/> as the comparison does (<see cref="DifferenceMap"/>) and writes them to <paramref name="folder"/>.
    /// <paramref name="targetScale"/> multiplies the evaluated dose first, as a row scaled by MU was (DM3).
    /// With <paramref name="memory"/>, doses and finished maps from before are used again and gamma runs on the graphics
    /// card where there is one; maps already finished come back in their own folder, not <paramref name="folder"/>.
    /// </summary>
    public static ViewerMaps Prepare(string sourcePath, string targetPath, Criterion criterion, MaximumKind maximum, string folder,
        IProgress<string>? progress = null, CancellationToken cancellation = default, double targetScale = 1, ViewerMemory? memory = null)
    {
        if (criterion.Gamma is not null) memory?.FindCard();
        progress?.Report($"Reading {Path.GetFileName(sourcePath)}");
        var (source, sourceKey) = memory?.Read(sourcePath) ?? (DoseGridReader.Read(sourcePath), "");
        var withPlan = FindPlan(sourcePath);
        var (frame, refusal) = BeamFrame.For(withPlan?.Beam, withPlan?.Beam is { } b ? withPlan.Plan?.SetupFor(b) : null, source);
        if (frame is null) throw new InvalidOperationException("Can't place the beam frame: " + refusal);
        progress?.Report($"Frame: {frame.Note}");
        progress?.Report($"Reading {Path.GetFileName(targetPath)}");
        var (target, targetKey) = memory?.Read(targetPath, targetScale) ?? (DoseGridReader.Read(targetPath), "");
        if (targetScale != 1)
        {
            if (memory is null) target = target.ScaledInPlace(targetScale);
            progress?.Report(string.Create(System.Globalization.CultureInfo.InvariantCulture, $"Evaluated dose scaled × {targetScale:0.0000} by MU, as its row was"));
        }
        target = GridAlignment.Align(source, target);   // as the row's comparison did
        cancellation.ThrowIfCancellationRequested();
        string inputs = memory is null ? "" : ViewerMemory.Inputs(sourceKey, targetKey, withPlan?.Plan?.SourcePath, criterion, maximum);
        if (memory?.Finished(inputs) is { } finished) return finished;
        var reference = ReferenceMaximum.For(source, withPlan?.Beam, maximum);
        progress?.Report($"Computing {Describe(criterion, reference, criterion.Dta.Threshold * 100)} and the % difference");
        var map = DifferenceMap.Compute(source, target, criterion, reference, cancellation,
            memory is null ? null : (options, stop) => memory.Gamma(source, sourceKey, target, targetKey, options, stop));
        var maps = Write(map, frame, sourcePath, targetPath, folder, withPlan, progress, map.Gamma is null ? "" : memory?.GammaBy ?? "the CPU");
        memory?.Finish(inputs, maps);
        return maps;
    }

    /// <summary>Writes already computed maps, so a caller holding the grids can skip the reads.</summary>
    public static ViewerMaps Write(DifferenceMap map, BeamFrame frame, string sourcePath, string targetPath, string folder,
        RTDoseWithPlan? source = null, IProgress<string>? progress = null, string gammaBy = "")
    {
        Directory.CreateDirectory(folder);
        var volumes = new List<string> { DoseFile };
        NiftiWriter.Write(Path.Combine(folder, DoseFile), map.SourceDose, map.Grid, frame, "reference dose, Gy");
        if (map.Gamma is { } g) { NiftiWriter.Write(Path.Combine(folder, GammaFile), g, map.Grid, frame, "gamma, capped at 3"); volumes.Add(GammaFile); }
        if (map.DtaFailures is { } f) { NiftiWriter.Write(Path.Combine(folder, DtaFile), f, map.Grid, frame, "strict test: 0 passed, 1 failed"); volumes.Add(DtaFile); }
        NiftiWriter.Write(Path.Combine(folder, PercentFile), map.PercentDifference, map.Grid, frame,
            map.LocalPercent ? "evaluated - reference, % of reference voxel" : "evaluated - reference, % of reference max");
        volumes.Add(PercentFile);
        string criterion = map.Criterion is { } c ? Describe(c, map.Reference, map.ThresholdPercent) : "the % difference only";
        string test = map.Gamma is not null ? "gamma" : map.DtaFailures is not null ? "dta" : "none";
        string title = source?.Beam is { } beam
            ? $"{source.Plan?.RTPlanLabel ?? "plan"} / {beam.BeamName ?? beam.BeamNumber?.ToString(CultureInfo.InvariantCulture) ?? "beam"}"
            : Path.GetFileNameWithoutExtension(sourcePath);
        var maps = new ViewerMaps(folder, title, Path.GetFileName(sourcePath), Path.GetFileName(targetPath), frame.Note, criterion,
            map.SourceMaximum, map.ThresholdPercent, map.Evaluated, map.Failed, map.DifferenceEvaluated,
            new[] { map.Grid.XRes, map.Grid.YRes, map.Grid.ZRes }, new[] { map.Grid.DimensionX, map.Grid.DimensionY, map.Grid.DimensionZ },
            volumes.ToArray(), test, map.LocalPercent, map.Reference.Dose, map.Reference.Note, gammaBy);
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
            ? CriterionText.Format(true, g.DoseDifferencePercent, g.DistanceToAgreementMm, thresholdPercent, c.Global)
            : CriterionText.Format(false, c.Dta.Tolerance * 100, c.Dta.UseMM ? c.Dta.Distance : 0, thresholdPercent, c.Global)
              + (c.Dta.UseMM && c.Dta.Distance > 0 ? "" : " (dose difference only)");
        return string.Create(inv, $"{test}; percentages of {reference.Dose:0.###} Gy ({reference.Note})")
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
