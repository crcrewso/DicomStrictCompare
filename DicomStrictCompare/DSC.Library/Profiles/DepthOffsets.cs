using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using DSC.Library.Units;

namespace DSC.Library.Profiles
{
    /// <summary>
    /// A fixed depth offset for each detector type and modality, in mm, added to every measured scan's depth before it is
    /// compared: negative moves it toward the surface, as for a cylindrical chamber's effective point of measurement
    /// (crcrewso, 2026-12-21: "support electron/photon diode/ion chamber having negative depth for depth correction").
    /// A depth dose's positions move; in Doses vs scans a profile's dose is read that much deeper or shallower too
    /// (<see cref="ScanKey.DepthOffsetMm"/>), where the detector measured, while it keeps its nominal depth in the
    /// table. Scans vs scans moves depth doses only: two measured profiles have no dose to read again. Only
    /// thimble (cylindrical) chambers and diodes, by the scan's DETECTOR: a plane-parallel chamber such as a Markus
    /// measures at its front window, and an array is left as it is. All zero, the default, changes nothing. On top of
    /// whatever the tank software already did.
    /// </summary>
    public sealed record DepthOffsets(double ChamberPhotonMm = 0, double ChamberElectronMm = 0, double DiodePhotonMm = 0,
        double DiodeElectronMm = 0)
    {
        /// <summary>No offsets.</summary>
        public static DepthOffsets None { get; } = new();

        /// <summary>The largest offset taken, in mm either way: an effective point is a few millimetres at most.</summary>
        public const double LimitMm = 10;

        public bool IsNone => ChamberPhotonMm == 0 && ChamberElectronMm == 0 && DiodePhotonMm == 0 && DiodeElectronMm == 0;

        public void Validate()
        {
            foreach (var (value, name) in new[] { (ChamberPhotonMm, nameof(ChamberPhotonMm)), (ChamberElectronMm, nameof(ChamberElectronMm)),
                (DiodePhotonMm, nameof(DiodePhotonMm)), (DiodeElectronMm, nameof(DiodeElectronMm)) })
                if (!double.IsFinite(value) || Math.Abs(value) > LimitMm) throw new ArgumentOutOfRangeException(name, $"a depth offset is at most {LimitMm} mm either way");
        }

        /// <summary>"cylindrical chamber" or "diode" for a scan's DETECTOR, or null for a detector these don't cover.</summary>
        public static string? Kind(string detector)
        {
            string d = (detector ?? "").ToUpperInvariant();
            if (d.Contains("THIMBLE", StringComparison.Ordinal) || d.Contains("CYLINDRICAL", StringComparison.Ordinal)) return "cylindrical chamber";
            if (d.Contains("DIODE", StringComparison.Ordinal)) return "diode";
            return null;
        }

        /// <summary>The offset for this scan, in mm, and what it is for; 0 and null when none applies.</summary>
        public (double Mm, string? What) For(Profile scan)
        {
            if (scan is null) throw new ArgumentNullException(nameof(scan));
            string? kind = Kind(scan.Conditions.Detector.Kind);
            if (kind is null) return (0, null);
            bool electron = scan.Beam.Modality == Modality.Electron;
            double mm = (kind, electron) switch
            {
                ("cylindrical chamber", false) => ChamberPhotonMm,
                ("cylindrical chamber", true) => ChamberElectronMm,
                ("diode", false) => DiodePhotonMm,
                _ => DiodeElectronMm,
            };
            return mm == 0 ? (0, null) : (mm, $"{kind}, {(electron ? "electrons" : "photons")}");
        }

        /// <summary>The scan with its offset applied, and the note that says so; the scan itself, and null, when none applies.
        /// <paramref name="profiles"/> false applies it to depth doses alone.</summary>
        public (Profile Profile, string? Note) Apply(Profile scan, bool profiles = true)
        {
            var (mm, what) = For(scan);
            if (what is null || (!profiles && scan.Scan.CurveType != CurveType.Pdd)) return (scan, null);
            var ci = CultureInfo.InvariantCulture;
            string note = $"depth offset {mm.ToString("+0.0#;-0.0#", ci)} mm ({what})";
            var shift = Distance.FromMillimetres(mm);
            if (scan.Scan.CurveType == CurveType.Pdd)
            {
                var points = scan.Points.Select(p => p with { Position = p.Position + shift });
                return (new Profile(scan.Beam, scan.Scan, points, scan.Conditions, scan.Source, scan.Normalization, scan.Correction,
                    scan.CorrectionDescription, scan.ValueScale), note);
            }
            if (scan.Scan.Depth is null) return (scan, null);
            var key = scan.Scan with { DepthOffsetMm = mm };
            return (new Profile(scan.Beam, key, scan.Points, scan.Conditions, scan.Source, scan.Normalization, scan.Correction,
                scan.CorrectionDescription, scan.ValueScale), note);
        }

        /// <summary>"cylindrical chamber photons -1.65, electrons -1.38 mm; diode none", or "none".</summary>
        public string Describe()
        {
            if (IsNone) return "none";
            var ci = CultureInfo.InvariantCulture;
            string Pair(double p, double e) => p == 0 && e == 0 ? "none"
                : $"photons {p.ToString("+0.0#;-0.0#;0", ci)}, electrons {e.ToString("+0.0#;-0.0#;0", ci)} mm";
            return $"cylindrical chamber {Pair(ChamberPhotonMm, ChamberElectronMm)}; diode {Pair(DiodePhotonMm, DiodeElectronMm)}";
        }
    }
}
