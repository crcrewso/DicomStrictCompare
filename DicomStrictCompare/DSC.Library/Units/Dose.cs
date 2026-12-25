using System;
using System.Globalization;

namespace DSC.Library.Units
{
    public enum DoseUnit
    {
        Centigray,
        Gray
    }

    /// <summary>
    /// An absolute dose, stored in one canonical unit and carrying no opinion about how it was read
    /// or how it will be shown. The counterpart of <see cref="Distance"/>, and there for the same
    /// reason: the unit lives in the type instead of in a property name.
    /// <para>
    /// <b>Canonically gray</b>, as DICOM states it (crcrewso, 2026-12-24; centigray before that). The conversion is named,
    /// at the boundary: a bare double that is sometimes Gy and sometimes cGy is a hundredfold error that nothing reports.
    /// </para>
    /// <para>
    /// <b>Absolute only.</b> A relative dose is a percentage of something and is not a dose in
    /// gray, so it is not this type - a volume says which it holds through
    /// <see cref="DSC.Library.Profiles.ValueScale"/>. Calling 50% "0.5 Gy" would be false.
    /// </para>
    /// <para>
    /// <b>On precision.</b> RT Dose stores unsigned integers with a scale factor because the format
    /// predates cheap doubles, and the factor was how precision was preserved (crcrewso, 2026-11-08).
    /// Once read, that device has done its job: the measured files use at most 2,904,474 of the 32-bit
    /// range, about seven significant figures, where a double carries about sixteen. So holding
    /// physical dose in a double loses nothing the file contained, and there is no reason to keep the
    /// integer-and-factor pair downstream.
    /// </para>
    /// </summary>
    public readonly struct Dose : IEquatable<Dose>, IComparable<Dose>
    {
        private readonly double _gray;

        private Dose(double gray)
        {
            if (double.IsNaN(gray) || double.IsInfinity(gray))
                throw new ArgumentOutOfRangeException(nameof(gray),
                    "A dose must be finite. An absent dose is null, not NaN.");
            _gray = gray + 0.0;   // normalizes -0.0, which double.Equals treats as distinct
        }

        public static readonly Dose Zero = new(0.0);

        public static Dose FromCentigray(double value) => new(value / 100.0);

        /// <summary>From gray, which is what DICOM's <c>DoseUnits</c> of <c>GY</c> means.</summary>
        public static Dose FromGray(double value) => new(value);

        public static Dose From(double value, DoseUnit unit) => unit switch
        {
            DoseUnit.Centigray => FromCentigray(value),
            DoseUnit.Gray => FromGray(value),
            _ => throw new ArgumentOutOfRangeException(nameof(unit))
        };

        public static Dose? FromCentigray(double? value) => value.HasValue ? FromCentigray(value.Value) : null;

        public static Dose? FromGray(double? value) => value.HasValue ? FromGray(value.Value) : null;

        public double Centigray => _gray * 100.0;

        public double Gray => _gray;

        public double In(DoseUnit unit) => unit switch
        {
            DoseUnit.Centigray => Centigray,
            DoseUnit.Gray => Gray,
            _ => throw new ArgumentOutOfRangeException(nameof(unit))
        };

        /// <summary>This dose as a fraction of a reference dose. Throws when the reference is zero.</summary>
        public double FractionOf(Dose reference) =>
            reference._gray != 0.0
                ? _gray / reference._gray
                : throw new ArgumentOutOfRangeException(nameof(reference), "Cannot take a fraction of zero dose.");

        public static Dose operator +(Dose a, Dose b) => new(a._gray + b._gray);
        public static Dose operator -(Dose a, Dose b) => new(a._gray - b._gray);
        public static Dose operator -(Dose a) => new(-a._gray);
        public static Dose operator *(Dose a, double f) => new(a._gray * f);
        public static Dose operator *(double f, Dose a) => new(a._gray * f);
        public static Dose operator /(Dose a, double d) => new(a._gray / d);
        public static double operator /(Dose a, Dose b) => a._gray / b._gray;
        public static bool operator <(Dose a, Dose b) => a._gray < b._gray;
        public static bool operator >(Dose a, Dose b) => a._gray > b._gray;
        public static bool operator <=(Dose a, Dose b) => a._gray <= b._gray;
        public static bool operator >=(Dose a, Dose b) => a._gray >= b._gray;
        public static bool operator ==(Dose a, Dose b) => a.Equals(b);
        public static bool operator !=(Dose a, Dose b) => !a.Equals(b);

        public bool Equals(Dose other) => _gray.Equals(other._gray);
        public override bool Equals(object? obj) => obj is Dose other && Equals(other);
        public override int GetHashCode() => _gray.GetHashCode();
        public int CompareTo(Dose other) => _gray.CompareTo(other._gray);

        public override string ToString() => ToString(Doses.DisplayUnit);

        public string ToString(DoseUnit unit) =>
            string.Format(CultureInfo.CurrentCulture, "{0} {1}",
                Math.Round(In(unit), Doses.DisplayDecimals), Doses.Suffix(unit));
    }

    /// <summary>
    /// Display policy for doses, the counterpart of <see cref="Distances"/>. Cosmetic only: nothing
    /// here changes what <see cref="Dose"/> stores or how two doses compare.
    /// </summary>
    public static class Doses
    {
        private static DoseUnit _displayUnit = DoseUnit.Gray;
        private static int _displayDecimals = 4;

        public static DoseUnit DisplayUnit
        {
            get => _displayUnit;
            set => _displayUnit = Enum.IsDefined(typeof(DoseUnit), value)
                ? value
                : throw new ArgumentOutOfRangeException(nameof(value));
        }

        public static int DisplayDecimals
        {
            get => _displayDecimals;
            set => _displayDecimals = value is >= 0 and <= 9
                ? value
                : throw new ArgumentOutOfRangeException(nameof(value), "Between 0 and 9 decimals.");
        }

        public static string Suffix(DoseUnit unit) => unit switch
        {
            DoseUnit.Centigray => "cGy",
            DoseUnit.Gray => "Gy",
            _ => throw new ArgumentOutOfRangeException(nameof(unit))
        };
    }
}
