using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace DSC.Library.Profiles
{
    /// <summary>
    /// Text in the order a person expects: numbers within it compared as numbers, as if zero-padded, and case ignored, so
    /// "2X2.mcc" comes before "10x10.mcc" and a 5 x 20 field before a 10 x 10 (crcrewso, 2026-12-02: "field size sorts as
    /// if there were leading zeros"; "10x10 was sorting before 3x3").
    /// </summary>
    public static class NaturalOrder
    {
        private static readonly Regex Number = new(@"\d+(?:\.\d+)?", RegexOptions.Compiled);

        /// <summary>The text with every number zero-padded; compare these keys with <see cref="Comparer"/>.</summary>
        public static string Key(string? text) => Number.Replace(text ?? "", m =>
        {
            var parts = m.Value.Split('.');
            string whole = parts[0].TrimStart('0');
            return whole.PadLeft(12, '0') + (parts.Length > 1 ? "." + parts[1].PadRight(8, '0') : "");
        });

        /// <summary>Compares two texts' <see cref="Key"/>s, ignoring case.</summary>
        public static IComparer<string> Comparer { get; } = Comparer<string>.Create((a, b) =>
            StringComparer.OrdinalIgnoreCase.Compare(Key(a), Key(b)));
    }
}
