using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace DSC.Library.Regions
{
    /// <summary>
    /// One tolerance of a preset, as crcrewso asked for it on 2026-11-20: the report's recommended tolerance, its hard
    /// limit where it has one, and the site's own, which may be tighter than the recommended one and never looser.
    /// </summary>
    public sealed record RegionLimit(double Recommended, double? Hard = null, double? Site = null)
    {
        /// <summary>What a value is judged against: the site's tolerance when one is set, else the recommended one.</summary>
        public double Judged => Site ?? Recommended;

        /// <summary>The same limit with a site tolerance. Tighten, never loosen: a looser one is refused.</summary>
        public RegionLimit WithSite(double site)
        {
            if (!(site > 0) || !double.IsFinite(site)) throw new ArgumentOutOfRangeException(nameof(site), "a site tolerance must be positive");
            if (site > Recommended)
                throw new ArgumentOutOfRangeException(nameof(site),
                    FormattableString.Invariant($"a site tolerance may be tighter than the report's {Recommended}, never looser: {site}"));
            return this with { Site = site };
        }

        internal void Validate(string name)
        {
            if (!(Recommended > 0) || !double.IsFinite(Recommended)) throw new InvalidDataException($"{name}: the recommended tolerance must be positive");
            if (Hard is { } h && !(h >= Recommended)) throw new InvalidDataException($"{name}: the hard limit can't be tighter than the recommended tolerance");
            if (Site is { } s && !(s > 0 && s <= Recommended)) throw new InvalidDataException($"{name}: the site tolerance must be positive and no looser than the recommended one");
        }
    }

    /// <summary>
    /// A report's way of sorting a curve's points into regions and judging each: data, not code (D54; crane's rule of
    /// 2026-11-20, "a preset is a named, versioned data file"). The presets are the JSON files in Regions/Presets.
    /// <para>
    /// MPPG 5.a and 5.b name three regions (high dose, penumbra, low-dose tail) and give each a tolerance, but neither says
    /// where one region ends and the next begins. The boundaries are therefore DSC's choice, taken from TG-53, and each
    /// preset says so in <see cref="Boundaries"/>.
    /// </para>
    /// </summary>
    /// <param name="InnerFieldFraction">High dose: this share of the field width, about the field centre (TG-53's central 80%).</param>
    /// <param name="PenumbraLowFraction">The penumbra runs out to where the reference falls to this share of its central-axis value (20%).</param>
    /// <param name="PenumbraHalfWidthMm">...and no farther than this from the 50% edge, inward or outward: TG-53's other
    /// definition, 0.5 cm inside and outside each edge. Without it the 20% point of a large field at depth lies far out in
    /// the scatter, and the "penumbra" becomes a long gentle slope (crcrewso, 2026-12-30: "Cap the penumbra").</param>
    /// <param name="TailBeyondEdgeMm">The low-dose tail ends this far outside the 50% edge (MPPG's "up to 5 cm from field edge").</param>
    /// <param name="HighDoseLocalPercent">High dose: the difference as a percentage of the local reference dose.</param>
    /// <param name="PenumbraDistanceMm">Penumbra: the distance to agreement, in mm.</param>
    /// <param name="TailPercentOfMaximum">Low-dose tail: the difference as a percentage of the field's maximum dose.</param>
    /// <param name="BuildupDistanceMm">Build-up: null when the report gives no tolerance, and the region is then reported, not judged.</param>
    public sealed record RegionPreset(
        string Name,
        int Version,
        string Source,
        string Boundaries,
        double InnerFieldFraction,
        double PenumbraLowFraction,
        double PenumbraHalfWidthMm,
        double TailBeyondEdgeMm,
        RegionLimit HighDoseLocalPercent,
        RegionLimit PenumbraDistanceMm,
        RegionLimit TailPercentOfMaximum,
        RegionLimit? BuildupDistanceMm)
    {
        /// <summary>The preset used where none is chosen: MPPG 5.b (crcrewso, 2026-12-30).</summary>
        public static RegionPreset Default => Mppg5b;

        /// <summary>MPPG 5.b (2022), the current edition: penumbra 2 mm.</summary>
        public static RegionPreset Mppg5b => Load("mppg-5b");

        /// <summary>MPPG 5.a (2015): the same, with the penumbra at 3 mm.</summary>
        public static RegionPreset Mppg5a => Load("mppg-5a");

        /// <summary>The names <see cref="Load"/> takes.</summary>
        public static IReadOnlyList<string> Names { get; } = typeof(RegionPreset).Assembly.GetManifestResourceNames()
            .Where(n => n.StartsWith(Prefix, StringComparison.Ordinal) && n.EndsWith(".json", StringComparison.Ordinal))
            .Select(n => n[Prefix.Length..^".json".Length]).OrderBy(n => n, StringComparer.Ordinal).ToArray();

        private const string Prefix = "DSC.Library.Regions.Presets.";

        private static readonly JsonSerializerOptions Json = new() { PropertyNameCaseInsensitive = true, ReadCommentHandling = JsonCommentHandling.Skip };

        /// <summary>A preset the library carries, by its file name without ".json".</summary>
        public static RegionPreset Load(string name)
        {
            using Stream? stream = typeof(RegionPreset).Assembly.GetManifestResourceStream(Prefix + name + ".json");
            if (stream is null) throw new ArgumentException($"No region preset \"{name}\"; known: {string.Join(", ", Names)}", nameof(name));
            using var reader = new StreamReader(stream);
            return Parse(reader.ReadToEnd());
        }

        /// <summary>A preset from its JSON text. What it can't use, it refuses by name.</summary>
        public static RegionPreset Parse(string json)
        {
            RegionPreset? preset;
            try { preset = JsonSerializer.Deserialize<RegionPreset>(json, Json); }
            catch (JsonException ex) { throw new InvalidDataException("The region preset isn't valid JSON: " + ex.Message, ex); }
            if (preset is null) throw new InvalidDataException("The region preset is empty.");
            preset.Validate();
            return preset;
        }

        private void Validate()
        {
            if (string.IsNullOrWhiteSpace(Name)) throw new InvalidDataException("A region preset needs a name.");
            if (!(InnerFieldFraction > 0 && InnerFieldFraction < 1)) throw new InvalidDataException("innerFieldFraction must be between 0 and 1");
            if (!(PenumbraLowFraction > 0 && PenumbraLowFraction < 0.5)) throw new InvalidDataException("penumbraLowFraction must be between 0 and 0.5");
            if (!(PenumbraHalfWidthMm > 0)) throw new InvalidDataException("penumbraHalfWidthMm must be positive");
            if (!(TailBeyondEdgeMm > PenumbraHalfWidthMm)) throw new InvalidDataException("tailBeyondEdgeMm must be beyond penumbraHalfWidthMm");
            if (HighDoseLocalPercent is null || PenumbraDistanceMm is null || TailPercentOfMaximum is null)
                throw new InvalidDataException("A region preset needs highDoseLocalPercent, penumbraDistanceMm and tailPercentOfMaximum.");
            HighDoseLocalPercent.Validate("highDoseLocalPercent");
            PenumbraDistanceMm.Validate("penumbraDistanceMm");
            TailPercentOfMaximum.Validate("tailPercentOfMaximum");
            BuildupDistanceMm?.Validate("buildupDistanceMm");
        }

        public override string ToString() => $"{Name} (regions v{Version})";
    }
}
