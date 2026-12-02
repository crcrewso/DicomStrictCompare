using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace DSC.Library.Profiles
{
    /// <summary>
    /// The depths profiles are drawn at (F7), in millimetres below the surface, plus whether dmax is
    /// one of them. The default is the list the Graphs tab has used since 2026-11-09: dmax, 50, 100 and
    /// 200 mm.
    /// </summary>
    public sealed record DepthSettings
    {
        public bool IncludeDmax { get; init; } = true;
        public IReadOnlyList<double> DepthsMm { get; init; }

        public DepthSettings(IEnumerable<double>? depthsMm = null, bool includeDmax = true)
        {
            var depths = (depthsMm ?? new double[] { 50, 100, 200 }).ToArray();
            if (depths.Any(d => double.IsNaN(d) || double.IsInfinity(d) || d < 0))
                throw new ArgumentException("Depths must be finite and not negative (millimetres below the surface).", nameof(depthsMm));
            DepthsMm = depths.Distinct().OrderBy(d => d).ToArray();
            IncludeDmax = includeDmax;
        }

        public static DepthSettings Default { get; } = new();

        /// <summary>
        /// Reads "dmax, 15, 50, 100 mm" or "50;100": numbers in millimetres, the word dmax anywhere,
        /// separated by commas, semicolons or spaces. A unit of "mm" is allowed; "cm" multiplies by ten.
        /// </summary>
        public static DepthSettings Parse(string text)
        {
            if (text is null) throw new ArgumentNullException(nameof(text));
            bool dmax = false;
            var depths = new List<double>();
            foreach (string raw in text.Split(new[] { ',', ';', ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries))
            {
                string token = raw.Trim().ToLowerInvariant();
                if (token == "mm") continue;
                // A unit written as its own word ("5 cm") applies to the number before it.
                if (token == "cm" && depths.Count > 0) { depths[^1] *= 10; continue; }
                if (token == "dmax") { dmax = true; continue; }
                double scale = 1;
                if (token.EndsWith("cm", StringComparison.Ordinal)) { scale = 10; token = token[..^2]; }
                else if (token.EndsWith("mm", StringComparison.Ordinal)) token = token[..^2];
                if (!double.TryParse(token, NumberStyles.Float, CultureInfo.InvariantCulture, out double value))
                    throw new FormatException($"'{raw}' is not a depth: give millimetres, or 'dmax'.");
                depths.Add(value * scale);
            }
            if (!dmax && depths.Count == 0) throw new FormatException("Give at least one depth, or 'dmax'.");
            return new DepthSettings(depths, dmax);
        }

        public override string ToString() =>
            string.Join(", ", (IncludeDmax ? new[] { "dmax" } : Array.Empty<string>())
                .Concat(DepthsMm.Select(d => d.ToString("0.#", CultureInfo.InvariantCulture)))) + " mm";
    }
}
