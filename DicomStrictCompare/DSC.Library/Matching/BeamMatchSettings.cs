using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace DSC.Library.Matching
{
    /// <summary>
    /// What two beams can be compared on when matching by beam parameters (DM2, crcrewso 2026-12-04). The order is fixed:
    /// when a dose pairs with nothing, the lowest parameter in use that needn't match is dropped and it tries again.
    /// </summary>
    public enum BeamParameter
    {
        ImageSet,
        Energy,
        Applicator,
        Wedge,
        Blocks,
        Gantry,
        Collimator,
        Couch,
        Jaws,
        Mlc,
        Isocentre,
        /// <summary>
        /// How deep the isocentre is on the central axis: from where the axis enters the dose to the isocentre. Unlike the
        /// isocentre's coordinates it doesn't depend on the image set (crcrewso, 2026-12-04).
        /// </summary>
        IsocentreDepth,
        MonitorUnits,
        Grid,
        Algorithm,
        Machine,
        PlanLabel,
        BeamName,
    }

    /// <summary>How evaluated doses may pair (crcrewso, 2026-12-04).</summary>
    public enum BeamPairing
    {
        /// <summary>Each evaluated dose pairs with one reference dose, the closest; a reference may take several.</summary>
        ManyToOne,

        /// <summary>
        /// Every matching combination: an evaluated dose pairs with each reference it matches, and once it has matched no
        /// more parameters are dropped for it.
        /// </summary>
        ManyToMany,
    }

    /// <summary>One parameter's setting: whether it's used, whether it must always match, and its tolerance.</summary>
    /// <param name="Loose">
    /// Plan label and beam name: an evaluated name with a trailing number dropped also matches ("Plan-01", "Plan02" and
    /// "Plan3" match "Plan"). Jaws, many to many only: an evaluated field shaped by the MLC matches a reference field
    /// shaped by the jaws when the openings agree.
    /// </param>
    public sealed record BeamParameterOption(BeamParameter Parameter, bool Use, bool MustMatch, double? Tolerance = null, bool Loose = false);

    /// <summary>The beam-parameter match's settings: every parameter, in the fixed order, and the pairing.</summary>
    public sealed record BeamMatchSettings
    {
        private static readonly CultureInfo Ci = CultureInfo.InvariantCulture;

        public IReadOnlyList<BeamParameterOption> Options { get; }
        public BeamPairing Pairing { get; init; } = BeamPairing.ManyToOne;

        /// <summary>
        /// Scale the evaluated dose by reference MU / evaluated MU when a pair's MU differ (DM3, crcrewso 2026-12-04); off by
        /// default. A known physical correction, not a renormalization: every scaled row says so.
        /// </summary>
        public bool ScaleByMu { get; init; }

        public BeamMatchSettings(IEnumerable<BeamParameterOption> options)
        {
            var given = (options ?? throw new ArgumentNullException(nameof(options))).ToDictionary(o => o.Parameter);
            // Every parameter, in the fixed order; any not given keeps its default.
            Options = Enum.GetValues<BeamParameter>().Select(p => given.TryGetValue(p, out var o) ? o : DefaultOption(p)).ToArray();
        }

        public BeamParameterOption this[BeamParameter p] => Options[(int)p];

        /// <summary>
        /// The defaults: everything that shapes the beam must match; isocentre, MU and the machine's name may be dropped,
        /// in that order from the bottom. Names and the grid aren't used.
        /// </summary>
        public static BeamMatchSettings Default { get; } = new(Enum.GetValues<BeamParameter>().Select(DefaultOption));

        /// <summary>The unit a parameter's tolerance is in, or null when it matches exactly.</summary>
        public static string? Unit(BeamParameter p) => p switch
        {
            BeamParameter.Gantry or BeamParameter.Collimator or BeamParameter.Couch => "°",
            BeamParameter.Jaws or BeamParameter.Mlc or BeamParameter.Isocentre or BeamParameter.IsocentreDepth or BeamParameter.Grid => "mm",
            BeamParameter.MonitorUnits => "MU",
            _ => null,
        };

        /// <summary>Whether the parameter has a <see cref="BeamParameterOption.Loose"/> choice.</summary>
        public static bool HasLoose(BeamParameter p) => p is BeamParameter.PlanLabel or BeamParameter.BeamName or BeamParameter.Jaws;

        private static BeamParameterOption DefaultOption(BeamParameter p) => p switch
        {
            BeamParameter.Gantry or BeamParameter.Collimator or BeamParameter.Couch => new(p, true, true, 0.1),
            BeamParameter.Jaws => new(p, true, true, 0.1),
            // Leaf positions to 1 mm (crcrewso, 2026-12-04).
            BeamParameter.Mlc => new(p, true, true, 1.0),
            BeamParameter.Isocentre => new(p, true, false, 1.0),
            BeamParameter.MonitorUnits => new(p, true, false, 1.0),
            // Read from the dose grid, so to within about a voxel: 3 mm allows for a 2.5 mm grid on each side.
            BeamParameter.IsocentreDepth => new(p, false, false, 3.0),
            BeamParameter.Machine => new(p, true, false),
            BeamParameter.Grid => new(p, false, false, 0.01),
            BeamParameter.PlanLabel or BeamParameter.BeamName => new(p, false, false),
            _ => new(p, true, true),
        };

        /// <summary>The short name used on the command line and in the settings file.</summary>
        public static string Token(BeamParameter p) => p switch
        {
            BeamParameter.ImageSet => "image",
            BeamParameter.MonitorUnits => "mu",
            BeamParameter.IsocentreDepth => "depth",
            BeamParameter.PlanLabel => "plan",
            BeamParameter.BeamName => "beam",
            _ => p.ToString().ToLowerInvariant(),
        };

        /// <summary>
        /// The settings as text: <c>one|many</c>, <c>scale-mu</c> when on, then each parameter, <c>-</c> before one not
        /// used, <c>!</c> after one that must match, <c>=</c> and its tolerance, and <c>~</c> for the loose choice.
        /// "many; scale-mu; image!, mu=1, -plan~".
        /// </summary>
        public string Format() =>
            (Pairing == BeamPairing.ManyToMany ? "many" : "one") + (ScaleByMu ? "; scale-mu" : "") + "; " + string.Join(", ", Options.Select(o =>
                (o.Use ? "" : "-") + Token(o.Parameter) + (o.MustMatch ? "!" : "")
                + (o.Tolerance is { } t ? "=" + t.ToString("0.###", Ci) : "") + (o.Loose ? "~" : "")));

        /// <summary>
        /// Reads <see cref="Format"/>'s text; a parameter it doesn't name is left at its default. Null when the text
        /// names an unknown parameter or a bad number.
        /// </summary>
        public static BeamMatchSettings? Parse(string? text)
        {
            if (string.IsNullOrWhiteSpace(text)) return Default;
            var pairing = BeamPairing.ManyToOne;
            bool scaleByMu = false;
            var options = Default.Options.ToDictionary(o => o.Parameter);
            foreach (string raw in text.Split(new[] { ';', ',' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                string token = raw.ToLowerInvariant();
                if (token is "one" or "many-to-one") { pairing = BeamPairing.ManyToOne; continue; }
                if (token is "many" or "many-to-many") { pairing = BeamPairing.ManyToMany; continue; }
                if (token is "scale-mu") { scaleByMu = true; continue; }
                bool use = !token.StartsWith('-');
                token = token.TrimStart('-');
                bool loose = token.EndsWith('~');
                token = token.TrimEnd('~');
                double? tolerance = null;
                int eq = token.IndexOf('=');
                if (eq >= 0)
                {
                    if (!double.TryParse(token[(eq + 1)..], NumberStyles.Float, Ci, out double t) || t < 0 || !double.IsFinite(t)) return null;
                    tolerance = t;
                    token = token[..eq];
                }
                bool must = token.EndsWith('!');
                token = token.TrimEnd('!');
                var p = Enum.GetValues<BeamParameter>().Cast<BeamParameter?>().FirstOrDefault(x => Token(x!.Value) == token);
                if (p is not { } parameter) return null;
                var old = options[parameter];
                options[parameter] = new BeamParameterOption(parameter, use, must,
                    Unit(parameter) is null ? null : tolerance ?? old.Tolerance, HasLoose(parameter) && loose);
            }
            return new BeamMatchSettings(options.Values) { Pairing = pairing, ScaleByMu = scaleByMu };
        }

        /// <summary>
        /// The parameter sets tried in turn: every one in use, then without the lowest that needn't match, and so on
        /// until only those that must match are left.
        /// </summary>
        public IReadOnlyList<IReadOnlyList<BeamParameter>> Levels()
        {
            var current = Options.Where(o => o.Use).Select(o => o.Parameter).ToList();
            var levels = new List<IReadOnlyList<BeamParameter>> { current.ToArray() };
            for (int i = current.Count - 1; i >= 0; i--)
            {
                if (this[current[i]].MustMatch) continue;
                current.RemoveAt(i);
                levels.Add(current.ToArray());
            }
            return levels;
        }

        public override string ToString() => Format();
    }
}
