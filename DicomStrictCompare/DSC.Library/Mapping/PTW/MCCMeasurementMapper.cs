using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using DSC.Library.Results.PTW;
using DSC.Library.Mapping;
using DSC.Library.Profiles;
using DSC.Library.Units;

namespace DSC.Library.Mapping.PTW
{
    /// <summary>
    /// Maps a PTW <see cref="MCCResult"/> onto the canonical model.
    /// <para>
    /// <b>Units.</b> PTW states lengths in millimetres and the canonical model uses millimetres, so
    /// nothing is scaled. Measured on the committed test file: SSD=1000.00 with FIELD_INPLANE=300.00
    /// and SCAN_DEPTH values of 16 to 300, and profile positions running to +-182.88 mm at 16 mm depth
    /// and +-234 mm at 300 mm - exactly 1.2 times the field half width at each depth, which is the
    /// divergence a 300 mm field at 1000 mm SSD must show. The 2024 ParsePTW divided SSD and both
    /// field sizes by ten into centimetres, which put centimetre values beside a millimetre dose grid.
    /// </para>
    /// <para>
    /// <b>Acquisition.</b> A PTW water tank moves one detector to each position with a three axis
    /// gantry, so the mode is <see cref="AcquisitionMode.Sequential"/>: positions are measured data,
    /// and the third data column is the reference chamber that such a scan needs in order to correct
    /// for output drift across its duration.
    /// </para>
    /// <para>
    /// <b>Detector geometry.</b> Left <see cref="DetectorGeometryCorrection.Unknown"/>. An mcc header
    /// has CORRECTION_FACTOR, which is a scalar, and DETECTOR_IS_CALIBRATED, which is about
    /// calibration - neither states whether the values were adjusted for the detector's volume.
    /// </para>
    /// </summary>
    public sealed class MCCMeasurementMapper : IMeasurementMapper<MCCResult>
    {
        public string Vendor => "PTW";

        private const string ReaderName = nameof(MCCMeasurementMapper);

        public MeasurementSet Map(MCCResult result)
        {
            if (result is null) throw new ArgumentNullException(nameof(result));
            return MeasurementSet.Create(result.Scans.Select(s => MapScan(s, result)));
        }

        public Profile MapScan(MCCScan scan, MCCResult result)
        {
            if (scan is null) throw new ArgumentNullException(nameof(scan));

            var conditions = MapConditions(scan);
            var modality = MapModality(scan.Modality);
            var beam = new BeamKey(
                modality: modality,
                energy: scan.Energy,
                isFff: MapFilter(scan.Filter),
                // PTW states every length in millimetres. Saying so here, once, is the whole of the
                // unit handling for this format: Distance carries it from this point on.
                fieldInplane: Distance.FromMillimetres(scan.FieldInplane),
                fieldCrossplane: Distance.FromMillimetres(scan.FieldCrossplane),
                ssd: Distance.FromMillimetres(scan.Ssd),
                gantryAngleDegrees: scan.Gantry,
                collimatorAngleDegrees: scan.CollAngle,
                // Most wedged scans name the wedge only in WEDGE ("10 in"); an electron scan's WEDGE isn't a wedge.
                wedgeAngleDegrees: modality == Modality.Photon
                    ? ScanDoseMatching.ScanWedge(scan.WedgeAngle, conditions.RawHeaders.GetValueOrDefault("WEDGE")).Angle ?? scan.WedgeAngle
                    : scan.WedgeAngle);

            CurveType curve = Diagonal(MapCurveType(scan.ScanCurvetype), scan.ScanDiagonal, scan.ScanAngle);

            var key = new ScanKey(
                curveType: curve,
                depth: Distance.FromMillimetres(scan.ScanDepth),
                offAxisInplane: Distance.FromMillimetres(scan.ScanOffaxisInplane),
                offAxisCrossplane: Distance.FromMillimetres(scan.ScanOffaxisCrossplane),
                scanAngleDegrees: scan.ScanAngle);

            ValueScale valueScale = MapValueScale(scan);
            // Absolute dose is gray throughout the library. The reference chamber keeps its own units.
            double perLibraryUnit = valueScale == ValueScale.AbsoluteGray && IsCentigray(scan) ? 100.0 : 1.0;
            var points = scan.Data
                .Select(d => new ProfilePoint(Distance.FromMillimetres(d.Position), d.Value / perLibraryUnit, d.ReferenceValue))
                .ToArray();

            return new Profile(
                beam,
                key,
                points,
                conditions,
                new Provenance(result.SourcePath, Vendor, ReaderName, scan.ScanNumber),
                NormalizationType.AsMeasured,
                DetectorGeometryCorrection.Unknown,
                correctionDescription: null,
                valueScale: valueScale);
        }

        /// <summary>
        /// What a scan's values mean, established from the file and never from the format.
        /// <para>
        /// Measured in the committed test file: <c>MEAS_UNIT=A.U.</c> with
        /// <c>DETECTOR_IS_CALIBRATED=0</c> and values from 0.4765 to 1.7474. An uncalibrated reading
        /// in arbitrary units is not a dose and cannot be made one without a calibration factor the
        /// file does not carry.
        /// </para>
        /// <para>
        /// <b>Absolute requires positive evidence.</b> A recognized dose unit is not enough on its own:
        /// if <c>DETECTOR_IS_CALIBRATED</c> says 0 the reading is uncalibrated whatever unit it is
        /// nominally in, so the result is arbitrary units. Claiming absolute wrongly is the dangerous
        /// direction - it would let an uncalibrated 1.7474 be compared against 1.0178 Gy - so
        /// anything unestablished falls back to <see cref="ValueScale.ArbitraryUnits"/>.
        /// </para>
        /// <para>
        /// <b>What takes the absolute branch:</b> PTW's LA48 array under imrtScan writes <c>MEAS_UNIT=GY</c> and no
        /// calibration flag (crcrewso's wedge scans, seen 2026-12-24). No file in <c>resources/</c> does.
        /// <see cref="MapScan"/> converts centigray to gray. It is the file's word only: users save relative scans as
        /// absolute, so no report calls a reading a dose.
        /// </para>
        /// </summary>
        internal static ValueScale MapValueScale(MCCScan scan)
        {
            if (scan.DetectorIsCalibrated == false)
                return ValueScale.ArbitraryUnits;

            return scan.MeasUnit.Trim().ToUpperInvariant() switch
            {
                "GY" => ValueScale.AbsoluteGray,
                "CGY" => ValueScale.AbsoluteGray,
                "%" => ValueScale.RelativePercent,
                _ => ValueScale.ArbitraryUnits      // "A.U." and anything unrecognised
            };
        }

        private static bool IsCentigray(MCCScan scan) =>
            string.Equals(scan.MeasUnit.Trim(), "cGy", StringComparison.OrdinalIgnoreCase);

        /// <summary>
        /// PTW writes X for photons and E for electrons; the TrueBeamA commissioning scans (2026-07) write EL for
        /// electrons (measured 2026-11-17). Anything else is left unknown rather than
        /// guessed, which makes the beam key incomplete and sends the profile to
        /// <see cref="MeasurementSet.Unresolved"/> where a caller can see it.
        /// </summary>
        internal static Modality MapModality(string modality) =>
            modality.Trim().ToUpperInvariant() switch
            {
                "X" => Modality.Photon,
                "P" => Modality.Photon,
                "E" => Modality.Electron,
                "EL" => Modality.Electron,
                _ => Modality.Unknown
            };

        /// <summary>FILTER is FF for a flattened beam and FFF for a flattening-filter-free one.</summary>
        internal static bool? MapFilter(string filter) =>
            filter.Trim().ToUpperInvariant() switch
            {
                "FFF" => true,
                "FF" => false,
                "" => null,
                _ => null
            };

        internal static CurveType MapCurveType(string curvetype) =>
            curvetype.Trim().ToUpperInvariant() switch
            {
                "PDD" => CurveType.Pdd,
                "DEPTH_DOSE" => CurveType.Pdd,
                "INPLANE_PROFILE" => CurveType.Inplane,
                "CROSSPLANE_PROFILE" => CurveType.Crossplane,
                "DIAGONAL_PROFILE" => CurveType.PositiveDiagonal,
                _ => CurveType.Unknown
            };

        /// <summary>
        /// A profile on a diagonal (MP6, 2026-12-02). PTW writes it two ways, both seen in our scans and both 40 × 40
        /// open fields: SCAN_DIAGONAL=FIRST_DIAGONAL with SCAN_ANGLE 0, or SCAN_ANGLE=45 with NOT_DIAGONAL. Either way
        /// the curve type still says crossplane or inplane, and the positions run along the diagonal. A crossplane label
        /// is <see cref="CurveType.PositiveDiagonal"/>, an inplane one the other; SECOND_DIAGONAL or an angle of -45°
        /// swaps them. Another angle is Unknown, so the scan goes unpaired rather than compared along the wrong line.
        /// </summary>
        internal static CurveType Diagonal(CurveType curve, string? diagonal, double? angleDegrees)
        {
            if (curve is not (CurveType.Crossplane or CurveType.Inplane)) return curve;
            string named = (diagonal ?? "").Trim().ToUpperInvariant();
            bool first = named == "FIRST_DIAGONAL", second = named == "SECOND_DIAGONAL";
            double angle = (((angleDegrees ?? 0) % 360) + 360) % 360;
            bool turned;
            if (Near(angle, 0) || Near(angle, 360))
            {
                if (!first && !second) return curve;
                turned = second;
            }
            else if (first || second) return CurveType.Unknown;   // both ways at once: no file seen does this
            else if (Near(angle, 45)) turned = false;
            else if (Near(angle, 315)) turned = true;
            else return CurveType.Unknown;
            return (curve == CurveType.Crossplane) != turned ? CurveType.PositiveDiagonal : CurveType.NegativeDiagonal;

            static bool Near(double a, double b) => Math.Abs(a - b) < 0.01;
        }

        /// <summary>
        /// A depth dose's direction of travel (crcrewso, 2026-12-01: "flag if a pdd was scanned surface down vs depth up"):
        /// SCAN_DIRECTION along DEPTH_AXIS_DIR. With the depth axis UP_DOWN, NEGATIVE travel is from depth up; DOWN_UP turns
        /// it round. The data are listed in depth order either way, so only the header says. Every PDD in our scan sets (1,433,
        /// 2026-12-01) is UP_DOWN and NEGATIVE.
        /// </summary>
        internal static DepthScanDirection DepthDirection(MCCScan scan)
        {
            if (MapCurveType(scan.ScanCurvetype) != CurveType.Pdd) return DepthScanDirection.NotRecorded;
            int axis = scan.DepthAxisDir.Trim().ToUpperInvariant() switch { "UP_DOWN" => 1, "DOWN_UP" => -1, _ => 0 };
            int travel = scan.ScanDirection.Trim().ToUpperInvariant() switch { "POSITIVE" => 1, "NEGATIVE" => -1, _ => 0 };
            return (axis * travel) switch
            {
                1 => DepthScanDirection.SurfaceDown,
                -1 => DepthScanDirection.DepthUp,
                _ => DepthScanDirection.NotRecorded
            };
        }

        private static MeasurementConditions MapConditions(MCCScan scan) => new(
            Detector: new DetectorConditions(
                Kind: scan.Detector,
                Name: scan.DetectorName,
                Subcode: scan.DetectorSubcode,
                SerialNumber: scan.DetectorSn,
                Radius: Distance.FromMillimetres(scan.DetectorRadius),
                HighVoltage: scan.DetectorHv,
                IsCalibrated: scan.DetectorIsCalibrated),
            ReferenceDetector: new DetectorConditions(
                Kind: scan.DetectorReference,
                Name: scan.DetectorReferenceName,
                Subcode: scan.DetectorReferenceSubcode,
                SerialNumber: scan.DetectorReferenceSn,
                Radius: Distance.FromMillimetres(scan.DetectorReferenceRadius),
                HighVoltage: scan.DetectorReferenceHv,
                IsCalibrated: scan.DetectorReferenceIsCalibrated),
            Environment: new EnvironmentConditions(
                TemperatureCelsius: scan.Temperature,
                PressureHectopascal: scan.Pressure,
                NormalizationTemperatureCelsius: scan.NormTemperature),
            Acquisition: new AcquisitionConditions(
                Mode: AcquisitionMode.Sequential,
                ScanDevice: scan.ScanDevice,
                ScanDeviceSetup: scan.ScanDeviceSetup,
                CorrectionFactor: scan.CorrectionFactor,
                DepthDirection: DepthDirection(scan)),
            Machine: new MachineIdentity(
                LinacName: scan.Linac,
                Electrometer: scan.Electrometer),
            MeasuredAt: MapMeasuredAt(scan.MeasDate, scan.MeasTime),
            RawHeaders: scan.Headers);

        /// <summary>
        /// MEAS_DATE is written like 06-Apr-2018 15:36:30 (sometimes without the seconds), or as the day alone with
        /// MEAS_TIME like 15:36:30. Both are parsed with
        /// invariant culture - the month abbreviation is English in the file whatever the machine's
        /// locale - and an unrecognised value gives null rather than an exception, because a date is
        /// not worth failing a parse over.
        /// </summary>
        internal static DateTime? MapMeasuredAt(string date, string time)
        {
            date = date.Trim();
            time = time.Trim();
            if (date.Length == 0) return null;

            string[] together = { "d-MMM-yyyy H:mm:ss", "d-MMM-yyyy H:mm" };
            if (DateTime.TryParseExact(date, together, CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime at))
                return at;

            string[] dateFormats = { "dd-MMM-yyyy", "d-MMM-yyyy", "yyyy-MM-dd", "dd.MM.yyyy" };
            if (!DateTime.TryParseExact(date, dateFormats, CultureInfo.InvariantCulture,
                    DateTimeStyles.None, out DateTime parsedDate))
                return null;

            if (time.Length > 0
                && TimeSpan.TryParseExact(time, new[] { @"hh\:mm\:ss", @"h\:mm\:ss", @"hh\:mm" },
                    CultureInfo.InvariantCulture, out TimeSpan parsedTime))
                return parsedDate.Add(parsedTime);

            return parsedDate;
        }
    }
}
