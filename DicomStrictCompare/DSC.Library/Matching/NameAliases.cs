using System;
using System.Collections.Generic;
using System.Linq;

namespace DSC.Library.Matching
{
    /// <summary>
    /// Other names for one thing, for matching by beam parameters (crcrewso, 2026-12-04): a renamed machine,
    /// <c>TrueBeamA = TrueBeamB; ClinacA = ClinacB, ClinacC</c>, or an energy, <c>15X = 16X</c>. Names are whole and ignore
    /// case; a name not listed is its own.
    /// </summary>
    public sealed class NameAliases
    {
        private readonly Dictionary<string, string> _toName;

        public static NameAliases None { get; } = new(Array.Empty<(string, IReadOnlyList<string>)>());

        public IReadOnlyList<(string Machine, IReadOnlyList<string> Names)> Entries { get; }

        private NameAliases(IReadOnlyList<(string Machine, IReadOnlyList<string> Names)> entries)
        {
            Entries = entries;
            _toName = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var (machine, names) in entries)
                foreach (string n in names.Prepend(machine))
                {
                    if (_toName.TryGetValue(n, out var other) && !string.Equals(other, machine, StringComparison.OrdinalIgnoreCase))
                        throw new FormatException($"\"{n}\" is given to both {other} and {machine}");
                    _toName[n] = machine;
                }
        }

        /// <summary>Parses <c>Machine = name, name; Machine = name</c>; empty text maps nothing.</summary>
        public static NameAliases Parse(string? text)
        {
            if (string.IsNullOrWhiteSpace(text)) return None;
            var entries = new List<(string, IReadOnlyList<string>)>();
            foreach (string part in text.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                int eq = part.IndexOf('=');
                if (eq <= 0) throw new FormatException($"\"{part}\" needs the form Name = other name, other name");
                string machine = part[..eq].Trim();
                var names = part[(eq + 1)..].Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
                if (machine.Length == 0 || names.Length == 0) throw new FormatException($"\"{part}\" names nothing or no other name");
                entries.Add((machine, names));
            }
            return new NameAliases(entries);
        }

        /// <summary>The name matched by: the one a name is listed under, else its own.</summary>
        public string? Of(string? machine) => machine is not null && _toName.TryGetValue(machine.Trim(), out var name) ? name : machine;

        public override string ToString() => string.Join("; ", Entries.Select(e => $"{e.Machine} = {string.Join(", ", e.Names)}"));
    }
}
