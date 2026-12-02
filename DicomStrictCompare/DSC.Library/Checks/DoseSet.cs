using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json.Serialization;

namespace DSC.Library.Checks
{
    /// <summary>
    /// What a person declares about a set's doses that the RT Dose file has no standard place for. An
    /// AXB calculation can report dose to water or dose to medium; comparing one against the other
    /// without knowing is a silent error (design/withdrawn/comparison-studies.md, F4).
    /// </summary>
    public enum DoseReporting
    {
        NotStated = 0,
        DoseToWater = 1,
        DoseToMedium = 2
    }

    /// <summary>
    /// A folder of RT Dose and RT Plan files under a name a person chose, with what they know about it
    /// (F1). Name, folder and the rest are as typed: nothing is inferred from the folder name.
    /// </summary>
    public sealed record DoseSet
    {
        public string Name { get; init; }
        public string Folder { get; init; }

        /// <summary>For example "AAA 15.6.06" or "AXB 18.0". Free text.</summary>
        public string? Algorithm { get; init; }

        /// <summary>For example "Eclipse 15.6". Free text.</summary>
        public string? TpsVersion { get; init; }

        public DoseReporting Reporting { get; init; } = DoseReporting.NotStated;
        public string? Notes { get; init; }

        /// <summary>
        /// A regular expression a dose's plan label must match to belong to the set, or null for every
        /// dose. For an export that holds both algorithms in one folder, as QAtpsPTW does: "AXB$" for
        /// the Acuros plans, "^(?!.*AXB)" for the rest. A dose whose plan was not found never matches
        /// a filter. Measured 2026-11-14: without one, a folder compared with itself paired every AAA
        /// plan with itself.
        /// </summary>
        public string? PlanFilter { get; init; }

        /// <summary>True when the dose belongs to this set under <see cref="PlanFilter"/>.</summary>
        public bool Includes(DSC.Library.Results.DICOM.RTDoseWithPlan dose)
        {
            if (string.IsNullOrEmpty(PlanFilter)) return true;
            return dose.Plan?.RTPlanLabel is { } label
                   && System.Text.RegularExpressions.Regex.IsMatch(label, PlanFilter,
                       System.Text.RegularExpressions.RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));
        }

        public DoseSet(string name, string folder)
        {
            if (string.IsNullOrWhiteSpace(name)) throw new ArgumentException("A dose set needs a name.", nameof(name));
            if (string.IsNullOrWhiteSpace(folder)) throw new ArgumentException("A dose set needs a folder.", nameof(folder));
            Name = name.Trim();
            Folder = folder.Trim();
        }

        /// <summary>
        /// True when the declared algorithm, or failing that the set's name, names Acuros (AXB). Used
        /// only to decide whether a missing dose-reporting declaration deserves a warning.
        /// </summary>
        [JsonIgnore]
        public bool LooksLikeAcuros
        {
            get
            {
                string text = (Algorithm ?? "") + " " + Name;
                return text.Contains("AXB", StringComparison.OrdinalIgnoreCase)
                       || text.Contains("Acuros", StringComparison.OrdinalIgnoreCase);
            }
        }

        public override string ToString() => $"{Name} ({Folder})";
    }
}
