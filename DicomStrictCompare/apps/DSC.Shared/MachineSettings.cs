using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using DSC.Library.Comparing;

namespace DSC.Shared;

/// <summary>The windows' colours: the system's, or light or dark whatever the system says (crcrewso, 2026-11-30).</summary>
public enum AppTheme { System, Light, Dark }

/// <summary>
/// Where the scans tabs put their table, around the figure (crcrewso, 2026-12-21: "change from beside, above to above,
/// left, right, below"). Above and below, the figure's two plots sit side by side (UX6). Left was "Beside".
/// </summary>
public enum ScansLayout { Left = 0, Above = 1, Right = 2, Below = 3 }

/// <summary>
/// Settings that belong to this machine: how fast to run and how the windows look, never what a result is, except GPU
/// float, kept here so the Settings tab comes back as it was left (crcrewso, 2026-11-30). None of them changes a count. Kept in
/// <see cref="DefaultPath"/>, one file per user and machine (crcrewso, 2026-11-15: "Build the settings page and file").
/// Max and GPU float, which can change results, are the comparison's, not the machine's.
/// </summary>
public sealed record MachineSettings
{
    public int Version { get; init; } = 1;

    /// <summary>The comparison engine; HandWritten, the reference, unless chosen.</summary>
    public ComparerKind Engine { get; init; } = ComparerKind.HandWritten;

    /// <summary>CPU threads; null is the recommended count, <see cref="CpuTopology.PhysicalCores"/>, on whatever machine runs it.</summary>
    public int? Threads { get; init; }

    /// <summary>Pairs compared at once; null chooses from free memory.</summary>
    public int? PairsAtOnce { get; init; }

    /// <summary>Read each target only where the criteria and the edge check use it. On by default (agreed 2026-11-15).</summary>
    public bool PartialTargetReads { get; init; } = true;

    /// <summary>Files read at once ahead of the comparison; 0 has each worker read its own pair. 4 by default (agreed 2026-11-15).</summary>
    public int Readers { get; init; } = 4;

    /// <summary>Loaded pairs the read queue holds.</summary>
    public int PairsHeld { get; init; } = 2;

    /// <summary>Part of a GPU's name, or null for the first GPU.</summary>
    public string? Device { get; init; }

    /// <summary>How a dose's algorithm is read from its names (<see cref="AlgorithmTokens"/>); null for the default list.</summary>
    public string? AlgorithmTokens { get; init; }

    /// <summary>Machines' other names (<see cref="DSC.Library.Matching.NameAliases"/>), for matching by beam parameters; null for none.</summary>
    public string? MachineNames { get; init; }

    /// <summary>Energies' other names, as <c>15X = 16X</c>, for matching by beam parameters; null for none.</summary>
    public string? EnergyNames { get; init; }

    /// <summary>Light, dark, or the system's choice (the default).</summary>
    public AppTheme Theme { get; init; } = AppTheme.System;

    /// <summary>Slightly smaller text and less white space, for smaller monitors; on by default (crcrewso, 2026-12-24).</summary>
    public bool CompactView { get; init; } = true;

    /// <summary>The scans tabs' table beside the figure (the default) or above it (crcrewso, 2026-12-01, UX6); chosen in each scans tab.</summary>
    public ScansLayout ScansLayout { get; init; } = ScansLayout.Left;

    /// <summary>Float on the graphics card, else double (the default). It can change counts; the tab says so.</summary>
    public bool GpuFloat { get; init; }

    /// <summary>The Results table's columns in the order shown, or null for the default (<see cref="ColumnLayout"/>).</summary>
    public string[]? ResultsColumnOrder { get; init; }

    /// <summary>The Results columns hidden, or null for none.</summary>
    public string[]? ResultsHiddenColumns { get; init; }

    /// <summary>The Doses vs scans Pairs table's columns, as <see cref="ResultsColumnOrder"/>.</summary>
    public string[]? ScanPairsColumnOrder { get; init; }
    public string[]? ScanPairsHiddenColumns { get; init; }

    /// <summary>The Scans vs scans Pairs table's columns, as <see cref="ResultsColumnOrder"/>.</summary>
    public string[]? ScanSetPairsColumnOrder { get; init; }
    public string[]? ScanSetPairsHiddenColumns { get; init; }

    /// <summary>
    /// The profile metrics shown and exported, by name (<see cref="DSC.Library.Profiles.ProfileMetric"/>), or null for the
    /// default set (crcrewso, 2026-12-03).
    /// </summary>
    public string[]? ProfileMetrics { get; init; }

    /// <summary>The beam-parameter match's settings (<see cref="DSC.Library.Matching.BeamMatchSettings.Format"/>), or null for the defaults.</summary>
    public string? BeamMatch { get; init; }

    /// <summary>How the two IEC metrics band their region: on the full field (FauxPID's documentation, the default) or per half-field (FauxPID's code).</summary>
    public DSC.Library.Profiles.IecBanding IecBanding { get; init; } = DSC.Library.Profiles.IecBanding.FullField;

    /// <summary>PM2: measured profiles' metrics about their session's field centre, not the nominal CAX.</summary>
    public bool MetricsAboutSessionCentre { get; init; }

    /// <summary>The profile figures' metrics box also names the detector.</summary>
    public bool MetricsDetector { get; init; }

    /// <summary>The profile figures' legend of file names and colours, shown (the default) or hidden (UX25).</summary>
    public bool ProfileLegend { get; init; } = true;

    /// <summary>Fixed depth offsets in mm, negative toward the surface, by detector and modality (DSC.Library.Profiles.DepthOffsets).</summary>
    public double DepthOffsetChamberPhotonMm { get; init; }
    public double DepthOffsetChamberElectronMm { get; init; }
    public double DepthOffsetDiodePhotonMm { get; init; }
    public double DepthOffsetDiodeElectronMm { get; init; }

    /// <summary>Start with the folders, criteria, filters and window size of the last time; off, none of them is kept (crcrewso, 2026-12-29).</summary>
    public bool StartWhereLeftOff { get; init; } = true;
    public LastDoses? LastDosesVsDoses { get; init; }
    public LastDosesVsScans? LastDosesVsScans { get; init; }
    public LastScansVsScans? LastScansVsScans { get; init; }
    public LastWindow? LastWindow { get; init; }
    /// <summary>Where each Browse and Save dialog was last used (<see cref="Shared.LastFolders"/>).</summary>
    public SortedDictionary<string, string>? LastFolders { get; init; }

    /// <summary>The metric choice these settings name; names it doesn't know are dropped.</summary>
    public DSC.Library.Profiles.ProfileMetricChoice MetricChoice() => new(
        ProfileMetrics is null ? DSC.Library.Profiles.ProfileMetricChoice.DefaultSet
            : ProfileMetrics.Select(n => Enum.TryParse<DSC.Library.Profiles.ProfileMetric>(n, out var m) ? m : (DSC.Library.Profiles.ProfileMetric?)null)
                .OfType<DSC.Library.Profiles.ProfileMetric>(),
        IecBanding, MetricsAboutSessionCentre, MetricsDetector);

    /// <summary>The names to save: null when they are the default set, so a later default reaches users who never changed it.</summary>
    public static string[]? MetricsToSave(IEnumerable<DSC.Library.Profiles.ProfileMetric> shown)
    {
        var choice = new DSC.Library.Profiles.ProfileMetricChoice(shown, DSC.Library.Profiles.IecBanding.FullField);
        return choice.Shown.SequenceEqual(DSC.Library.Profiles.ProfileMetricChoice.DefaultSet) ? null : choice.Shown.Select(m => m.ToString()).ToArray();
    }

    public static MachineSettings Defaults { get; } = new();

    /// <summary>%APPDATA%\DicomStrictCompare\settings.json on Windows, ~/.config/DicomStrictCompare/settings.json on Linux: the same
    /// for every build. Not verified, because a ~/.config not made yet gave no path, so a file beside wherever the window was started.</summary>
    public static string DefaultPath { get; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData, Environment.SpecialFolderOption.DoNotVerify), "DicomStrictCompare", "settings.json");

    /// <summary>The run settings for a comparison: these, plus its Max and GPU precision.</summary>
    public RunSettings ToRun(MaximumKind maximum, GpuPrecision precision) => new(
        maximum,
        new ComparerSettings(Engine, Threads, precision, Device: Device),
        PairsAtOnce,
        PartialTargetReads,
        Readers > 0 ? Readers : null,
        Readers > 0 ? PairsHeld : null);

    /// <summary>The file's settings, or the defaults when there is no file. An unreadable file also gives the defaults, and says
    /// why; one value this build can't use (a later build's choice, say) gives that setting's default and leaves the rest.</summary>
    public static MachineSettings Load(string path, out string? problem) => Load(path, out problem, out _);

    public static MachineSettings Load(string path, out string? problem, out LightState state)
    {
        problem = null;
        state = LightState.None;
        if (!File.Exists(path)) return Defaults;
        state = LightState.Loaded;
        try
        {
            string json = WithoutRemovedEngine(File.ReadAllText(path), out problem);
            json = WithDefaults(WithoutUnusable(WithRenamedLayout(json), out var unusable));
            if (unusable.Count > 0)
                problem = (problem is null ? "" : problem + " ") + $"{path}: {string.Join(", ", unusable)} can't be used by this version, so the default is.";
            if (problem is not null) state = LightState.Check;
            return JsonSerializer.Deserialize(json, MachineSettingsJson.Default.MachineSettings) ?? Defaults;
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException or NotSupportedException)
        {
            problem = $"{path} could not be read ({ex.Message}); using the defaults.";
            state = LightState.Problem;
            return Defaults;
        }
    }

    /// <summary>
    /// A file from before 2.0 may name the ILGPU engine, which 2.0 dropped (crcrewso, 2026-12-01); an unknown engine would
    /// make the whole file unreadable. It becomes OpenCL, the same graphics card with the reference's counts, and says so.
    /// </summary>
    internal static string WithoutRemovedEngine(string json, out string? note)
    {
        note = null;
        if (JsonNode.Parse(json) is not JsonObject settings || settings["Engine"] is not JsonValue engine
            || !engine.TryGetValue(out string? name) || !string.Equals(name, "Ilgpu", StringComparison.OrdinalIgnoreCase))
            return json;
        settings["Engine"] = nameof(ComparerKind.OpenCl);
        note = "The ILGPU engine was removed in 2.0; the graphics card now runs through OpenCL, with the same counts.";
        return settings.ToJsonString();
    }

    /// <summary>The file without the values this build can't read, each named: one unknown choice used to cost every setting.</summary>
    internal static string WithoutUnusable(string json, out IReadOnlyList<string> unusable)
    {
        var bad = new List<string>();
        unusable = bad;
        if (JsonNode.Parse(json) is not JsonObject file) return json;
        foreach (var (name, value) in file.ToArray())
        {
            if (Reads(name, value)) continue;
            // A tab's section loses only the values that can't be read.
            if (value is JsonObject section)
                foreach (var (part, partValue) in section.ToArray())
                    if (!Reads(name, new JsonObject { [part] = partValue?.DeepClone() })) { bad.Add($"{name}.{part} {partValue?.ToJsonString() ?? "null"}"); section.Remove(part); }
            if (Reads(name, value)) continue;
            bad.Add($"{name} {value?.ToJsonString() ?? "null"}");
            file.Remove(name);
        }
        return file.ToJsonString();

        static bool Reads(string name, JsonNode? value)
        {
            try { JsonSerializer.Deserialize(new JsonObject { [name] = value?.DeepClone() }.ToJsonString(), MachineSettingsJson.Default.MachineSettings); return true; }
            catch (JsonException) { return false; }
        }
    }

    /// <summary>
    /// The file's values laid over <see cref="Defaults"/>: the source-generated reader gives a setting the file doesn't
    /// name zero or false, not its default, so a file saved before a setting existed lost it (the UX25 legend came up
    /// hidden; Readers and Held came up 0).
    /// </summary>
    internal static string WithDefaults(string json)
    {
        if (JsonNode.Parse(json) is not JsonObject file) return json;
        var merged = JsonNode.Parse(JsonSerializer.Serialize(Defaults, MachineSettingsJson.Default.MachineSettings))!.AsObject();
        foreach (var (name, value) in file.ToArray())
        {
            string key = merged.Select(p => p.Key).FirstOrDefault(k => string.Equals(k, name, StringComparison.OrdinalIgnoreCase)) ?? name;
            merged[key] = value?.DeepClone();
        }
        return merged.ToJsonString();
    }

    /// <summary>A file saved before 2026-12-21 names the table's place "Beside", now <see cref="ScansLayout.Left"/>, the same place.</summary>
    internal static string WithRenamedLayout(string json)
    {
        if (JsonNode.Parse(json) is not JsonObject settings || settings["ScansLayout"] is not JsonValue layout
            || !layout.TryGetValue(out string? name) || !string.Equals(name, "Beside", StringComparison.OrdinalIgnoreCase))
            return json;
        settings["ScansLayout"] = nameof(ScansLayout.Left);
        return settings.ToJsonString();
    }

    /// <summary>
    /// Writes the file. With <paramref name="since"/>, the settings as last read or saved, only what has changed since then is
    /// written over the file's own values: a setting of a later build, a choice this one can't read, or a change another open
    /// window made meanwhile stays. A file that can't be read is kept beside it as settings.json.unreadable.
    /// </summary>
    public void Save(string path, MachineSettings? since = null)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var file = AsJson(this);
        if (since is not null && File.Exists(path))
        {
            JsonObject? there = null;
            try { there = JsonNode.Parse(File.ReadAllText(path)) as JsonObject; }
            catch (JsonException) { }
            if (there is null) File.Copy(path, path + ".unreadable", overwrite: true);
            else KeepUnchanged(file, AsJson(since), there);
        }
        // Whole or not at all: a crash or a full disk part way through leaves the old file.
        string target = (File.Exists(path) ? File.ResolveLinkTarget(path, returnFinalTarget: true)?.FullName : null) ?? path, part = $"{target}.{Environment.ProcessId}.tmp";
        try
        {
            File.WriteAllText(part, file.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
            File.Move(part, target, overwrite: true);
        }
        finally { File.Delete(part); }
    }

    /// <summary>Puts the file's own value back for everything this window hasn't changed, inside each tab's section too.</summary>
    private static void KeepUnchanged(JsonObject now, JsonObject? before, JsonObject there)
    {
        foreach (var (name, value) in there.ToArray())
        {
            string? key = now.Select(p => p.Key).FirstOrDefault(k => string.Equals(k, name, StringComparison.OrdinalIgnoreCase));
            if (key is null || JsonNode.DeepEquals(before?[key], now[key])) now[key ?? name] = value?.DeepClone();
            else if (value is JsonObject section && now[key] is JsonObject mine) KeepUnchanged(mine, before?[key] as JsonObject, section);
        }
    }

    /// <summary>The same settings, lists compared by what they hold.</summary>
    public bool SameAs(MachineSettings? other) => other is not null && JsonNode.DeepEquals(AsJson(this), AsJson(other));

    private static JsonObject AsJson(MachineSettings s) =>
        JsonNode.Parse(JsonSerializer.Serialize(s, MachineSettingsJson.Default.MachineSettings))!.AsObject();

    /// <summary>
    /// The thread counts a front end lists: 1 to 4, then every 2 to 12, then every 4, up to <paramref name="max"/>; the
    /// recommended count and the maximum are always listed (crcrewso, 2026-11-15).
    /// </summary>
    public static IReadOnlyList<int> ThreadCounts(int max, int recommended)
    {
        max = Math.Max(1, max);
        var counts = new SortedSet<int> { Math.Clamp(recommended, 1, max), max };
        for (int n = 1; n <= max; n += n < 4 ? 1 : n < 12 ? 2 : 4) counts.Add(n);
        return counts.ToArray();
    }

    /// <summary>The listed count for a wanted one: the largest not above it, so a count between steps rounds down.</summary>
    public static int ListedThreads(IReadOnlyList<int> listed, int? wanted)
    {
        int w = wanted ?? CpuTopology.PhysicalCores;
        return listed.LastOrDefault(c => c <= w, listed[0]);
    }
}

// Source-generated, so a trimmed or file-based program can read it too.
[JsonSourceGenerationOptions(WriteIndented = true, UseStringEnumConverter = true, DefaultIgnoreCondition = JsonIgnoreCondition.Never)]
[JsonSerializable(typeof(MachineSettings))]
internal sealed partial class MachineSettingsJson : JsonSerializerContext;
