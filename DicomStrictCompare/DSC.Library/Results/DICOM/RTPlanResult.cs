using System;
using System.Collections.Generic;
using System.Linq;

namespace DSC.Library.Results.DICOM
{
    /// <summary>
    /// An RT Plan file, as the file has it.
    /// <para>
    /// It is read because a great deal of what identifies a dose is only in the plan beside it
    /// (crcrewso, 2026-11-08). An RT Dose carries its grid and its scaling, but the beam that produced it
    /// - energy, modality, gantry and collimator angles, field size, SSD, isocentre, monitor units -
    /// lives here. Measured: the 9 plans in <c>resources/</c> serve all 26 doses, so a handler reads
    /// plans first and then matches each dose to one.
    /// </para>
    /// </summary>
    public sealed class RTPlanResult
    {
        private readonly DicomDataset _dataset;
        private readonly Lazy<IReadOnlyList<RTPlanBeam>> _beams;
        private readonly Lazy<IReadOnlyDictionary<int, double>> _metersets;
        private readonly Lazy<IReadOnlyDictionary<int, RTPatientSetup>> _setups;

        public string SourcePath { get; }

        internal RTPlanResult(DicomFile file)
        {
            if (!file.IsRTPlan)
                throw new DicomFormatException(
                    $"Not an RT Plan: SOPClassUID is {file.SOPClassUID ?? "absent"}, expected {DicomTags.RTPlanStorage}.");
            _dataset = file.Dataset;
            SourcePath = file.SourcePath;
            _beams = new Lazy<IReadOnlyList<RTPlanBeam>>(ReadBeams);
            _metersets = new Lazy<IReadOnlyDictionary<int, double>>(ReadMetersets);
            _setups = new Lazy<IReadOnlyDictionary<int, RTPatientSetup>>(ReadSetups);
        }

        public static RTPlanResult ReadFile(string path) => new(DicomFileReader.ReadFile(path));

        public DicomDataset Dataset => _dataset;

        public string? SOPInstanceUID => _dataset.GetString(DicomTags.SOPInstanceUID);
        public string? FrameOfReferenceUID => _dataset.GetString(DicomTags.FrameOfReferenceUID);
        public string? PatientID => _dataset.GetString(DicomTags.PatientID);

        /// <summary>RTPlanLabel (300A,0002). "P5 Varied MU" in the varied-meterset plan.</summary>
        public string? RTPlanLabel => _dataset.GetString(DicomTags.RTPlanLabel);

        /// <summary>RTPlanName (300A,0003). "Many different MU's" in that same plan.</summary>
        public string? RTPlanName => _dataset.GetString(DicomTags.RTPlanName);

        public IReadOnlyList<RTPlanBeam> Beams => _beams.Value;

        /// <summary>
        /// Monitor units per beam number, from FractionGroupSequence -> ReferencedBeamSequence ->
        /// BeamMeterset. Separate from <see cref="Beams"/> because that is where the standard puts it:
        /// a beam describes the geometry and a fraction group says how much of it is delivered.
        /// </summary>
        public IReadOnlyDictionary<int, double> MonitorUnitsByBeamNumber => _metersets.Value;

        public RTPlanBeam? Beam(int beamNumber) => Beams.FirstOrDefault(b => b.BeamNumber == beamNumber);

        /// <summary>
        /// Patient setups by setup number, each giving a setup technique and a patient position. A
        /// beam names one through <see cref="RTPlanBeam.ReferencedPatientSetupNumber"/>.
        /// <para>
        /// This is the only thing in these plans that speaks to SSD at all. Measured across all nine:
        /// every photon beam is <c>ISOCENTRIC</c>, every electron beam is <c>FIXED_SSD</c>, and every
        /// setup is <c>HFS</c> - head first supine, which is the orientation the geometry convention
        /// in the 2026-10-02 review requires and which is now measured rather than assumed.
        /// <b>It names the regime and not the distance:</b> no SSD value accompanies it.
        /// </para>
        /// </summary>
        public IReadOnlyDictionary<int, RTPatientSetup> SetupsByNumber => _setups.Value;

        public RTPatientSetup? SetupFor(RTPlanBeam beam) =>
            beam?.ReferencedPatientSetupNumber is { } n && SetupsByNumber.TryGetValue(n, out var s) ? s : null;

        public double? MonitorUnitsFor(int beamNumber) =>
            MonitorUnitsByBeamNumber.TryGetValue(beamNumber, out double mu) ? mu : null;

        private IReadOnlyList<RTPlanBeam> ReadBeams() =>
            _dataset.GetSequence(DicomTags.BeamSequence).Select(item => new RTPlanBeam(item)).ToArray();

        private IReadOnlyDictionary<int, double> ReadMetersets()
        {
            var byBeam = new Dictionary<int, double>();
            foreach (var group in _dataset.GetSequence(DicomTags.FractionGroupSequence))
                foreach (var reference in group.GetSequence(DicomTags.ReferencedBeamSequence))
                {
                    int? number = reference.GetInteger(DicomTags.ReferencedBeamNumber);
                    double? meterset = reference.GetDecimal(DicomTags.BeamMeterset);
                    if (number.HasValue && meterset.HasValue)
                        byBeam[number.Value] = meterset.Value;
                }
            return byBeam;
        }

        private IReadOnlyDictionary<int, RTPatientSetup> ReadSetups()
        {
            var setups = new Dictionary<int, RTPatientSetup>();
            foreach (var item in _dataset.GetSequence(DicomTags.PatientSetupSequence))
            {
                int? number = item.GetInteger(DicomTags.PatientSetupNumber);
                if (number.HasValue)
                    setups[number.Value] = new RTPatientSetup(
                        number.Value,
                        item.GetString(DicomTags.SetupTechnique),
                        item.GetString(DicomTags.PatientPosition),
                        item.GetString(DicomTags.SetupTechniqueDescription));
            }
            return setups;
        }

        public override string ToString() =>
            $"{System.IO.Path.GetFileName(SourcePath)}: {RTPlanLabel}, {Beams.Count} beam(s)";
    }

    /// <summary>
    /// One item of PatientSetupSequence: how a beam was set up.
    /// <para>
    /// <see cref="SetupTechnique"/> is <c>ISOCENTRIC</c> or <c>FIXED_SSD</c> in these plans - the
    /// closest thing they contain to a statement about SSD, and it gives the regime without the
    /// distance.
    /// </para>
    /// </summary>
    /// <param name="Number">PatientSetupNumber (300A,0182).</param>
    /// <param name="SetupTechnique">SetupTechnique (300A,01B0): ISOCENTRIC or FIXED_SSD here.</param>
    /// <param name="PatientPosition">PatientPosition (0018,5100): HFS in all nine plans.</param>
    /// <param name="Description">SetupTechniqueDescription (300A,01B2), where present.</param>
    public sealed record RTPatientSetup(
        int Number,
        string? SetupTechnique,
        string? PatientPosition,
        string? Description)
    {
        public bool IsFixedSsd =>
            string.Equals(SetupTechnique, "FIXED_SSD", StringComparison.OrdinalIgnoreCase);

        public bool IsIsocentric =>
            string.Equals(SetupTechnique, "ISOCENTRIC", StringComparison.OrdinalIgnoreCase);

        /// <summary>True for head first supine, which the geometry convention requires.</summary>
        public bool IsHeadFirstSupine =>
            string.Equals(PatientPosition, "HFS", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>One WedgeSequence item: WedgeID (300A,00D4), WedgeType (300A,00D3), WedgeAngle (300A,00D5) in degrees and
    /// WedgeOrientation (300A,00D8) in degrees, as the plan states them.</summary>
    /// <summary>One control point of a beam, as far as matching by beam parameters reads it.</summary>
    public sealed record RTPlanControlPoint(double? CumulativeMetersetWeight, double? GantryAngle,
        IReadOnlyDictionary<string, IReadOnlyList<double>> Positions);

    public sealed record RTPlanWedge(string? Id, string? Type, double? AngleDegrees, double? OrientationDegrees)
    {
        public bool IsDynamic => string.Equals(Type, "DYNAMIC", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// One item of an RT Plan's BeamSequence, in DICOM's own names and units.
    /// <para>
    /// Angles, energy and the jaw positions that give field size live on the first control point, not
    /// on the beam, because the standard allows them to vary along the delivery. For the static beams
    /// this project compares they are constant, so the first control point is the beam's geometry -
    /// <i>which is a reading, and would be wrong for an arc.</i>
    /// </para>
    /// </summary>
    public sealed class RTPlanBeam
    {
        private readonly DicomDataset _beam;
        private readonly DicomDataset? _firstControlPoint;

        internal RTPlanBeam(DicomDataset beam)
        {
            _beam = beam;
            _firstControlPoint = beam.GetSequence(DicomTags.ControlPointSequence).FirstOrDefault();
        }

        public int? BeamNumber => _beam.GetInteger(DicomTags.BeamNumber);

        /// <summary>
        /// Every control point as written: its cumulative meterset weight, its gantry angle if it states one, and the jaw
        /// and leaf positions it states (a later control point gives only what changes). For matching by beam parameters.
        /// </summary>
        public IReadOnlyList<RTPlanControlPoint> ControlPoints =>
            _beam.GetSequence(DicomTags.ControlPointSequence).Select(cp => new RTPlanControlPoint(
                cp.GetDecimal(DicomTags.CumulativeMetersetWeight),
                cp.GetDecimal(DicomTags.GantryAngle),
                (IReadOnlyDictionary<string, IReadOnlyList<double>>)cp.GetSequence(DicomTags.BeamLimitingDevicePositionSequence)
                    .Where(d => d.GetString(DicomTags.RTBeamLimitingDeviceType) is { Length: > 0 })
                    .GroupBy(d => d.GetString(DicomTags.RTBeamLimitingDeviceType)!)
                    .ToDictionary(g => g.Key, g => g.First().GetDecimals(DicomTags.LeafJawPositions))))
            .ToArray();

        /// <summary>BeamName (300A,00C2). "X-095A-10.0-1" in the varied-meterset plan.</summary>
        public string? BeamName => _beam.GetString(DicomTags.BeamName);

        public string? BeamType => _beam.GetString(DicomTags.BeamType);

        /// <summary>RadiationType (300A,00C6): PHOTON or ELECTRON in the reference plans.</summary>
        public string? RadiationType => _beam.GetString(DicomTags.RadiationType);

        public string? TreatmentMachineName => _beam.GetString(DicomTags.TreatmentMachineName);

        /// <summary>SourceAxisDistance (300A,00B4), millimetres. 1000 in the reference plans.</summary>
        public double? SourceAxisDistance => _beam.GetDecimal(DicomTags.SourceAxisDistance);

        public int? NumberOfControlPoints => _beam.GetInteger(DicomTags.NumberOfControlPoints);

        /// <summary>ReferencedPatientSetupNumber (300C,006A): which setup this beam used.</summary>
        public int? ReferencedPatientSetupNumber => _beam.GetInteger(DicomTags.ReferencedPatientSetupNumber);

        /// <summary>True when the beam has more than two control points, so its geometry may vary.</summary>
        public bool MayBeDynamic => (NumberOfControlPoints ?? 0) > 2;

        /// <summary>GantryRotationDirection (300A,011F) at the first control point: CW, CC or NONE.</summary>
        public string? GantryRotationDirection => _firstControlPoint?.GetString(DicomTags.GantryRotationDirection);

        /// <summary>True for an arc: the gantry rotates (CW or CC) during the beam.</summary>
        public bool IsArc => GantryRotationDirection is "CW" or "CC";

        // ---- electron applicator ----

        /// <summary>ApplicatorID (300A,0108) from the first item of ApplicatorSequence: "A10" in the reference plans. Null when absent.</summary>
        public string? ApplicatorID => _beam.GetFirstItem(DicomTags.ApplicatorSequence)?.GetString(DicomTags.ApplicatorID);

        /// <summary>ApplicatorType (300A,0109): ELECTRON_SQUARE in the reference plans.</summary>
        public string? ApplicatorType => _beam.GetFirstItem(DicomTags.ApplicatorSequence)?.GetString(DicomTags.ApplicatorType);

        /// <summary>
        /// The applicator's nominal opening in millimetres, read from its ID the way Varian names
        /// them: <c>A10</c> is a 10 x 10 cm square, <c>A6x10</c> would be 6 by 10. Null when there is
        /// no applicator or the ID is not in that form - <i>a reading of a naming convention, not a
        /// DICOM attribute</i>; the standard has no applicator size, only the ID and type.
        /// </summary>
        public (double? CrossplaneMm, double? InplaneMm) ApplicatorSizeMm
        {
            get
            {
                string? id = ApplicatorID?.Trim();
                if (string.IsNullOrEmpty(id)) return (null, null);
                var square = System.Text.RegularExpressions.Regex.Match(id, @"^[A-Za-z]*0*(\d+(?:\.\d+)?)$");
                if (square.Success && double.TryParse(square.Groups[1].Value, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double side))
                    return (side * 10, side * 10);
                var rect = System.Text.RegularExpressions.Regex.Match(id, @"^[A-Za-z]*0*(\d+(?:\.\d+)?)[xX]0*(\d+(?:\.\d+)?)$");
                if (rect.Success
                    && double.TryParse(rect.Groups[1].Value, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double a)
                    && double.TryParse(rect.Groups[2].Value, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double b))
                    return (a * 10, b * 10);
                return (null, null);
            }
        }

        // ---- wedges and blocks ----

        /// <summary>WedgeID (300A,00D4) of each WedgeSequence item: "EDW30OUT" for an Eclipse EDW. Empty when there are none.</summary>
        public IReadOnlyList<string> WedgeIDs =>
            _beam.GetSequence(DicomTags.WedgeSequence)
                .Select(w => w.GetString(DicomTags.WedgeID))
                .Where(id => !string.IsNullOrEmpty(id))
                .Select(id => id!)
                .ToArray();

        /// <summary>
        /// Each WedgeSequence item's ID, type, angle and orientation. Measured on QAtpsPTW's OtherFields
        /// (2026-11-17): Eclipse writes an EDW as type DYNAMIC with orientation 0 for IN and 180 for OUT, and the
        /// angle in degrees. Empty when there are none.
        /// </summary>
        public IReadOnlyList<RTPlanWedge> Wedges =>
            _beam.GetSequence(DicomTags.WedgeSequence)
                .Select(w => new RTPlanWedge(
                    w.GetString(DicomTags.WedgeID),
                    w.GetString(DicomTags.WedgeType),
                    w.GetDecimal(DicomTags.WedgeAngle),
                    w.GetDecimal(DicomTags.WedgeOrientation)))
                .ToArray();

        /// <summary>NumberOfBlocks (300A,00F0): an electron cutout is a block. Null when absent.</summary>
        public int? NumberOfBlocks => _beam.GetInteger(DicomTags.NumberOfBlocks);

        /// <summary>
        /// Each block's outline, BlockData (300A,0106), as x, y pairs in millimetres at the isocentre
        /// plane. Compared point for point by the plan check: two cutouts are the same only if their
        /// outlines are.
        /// </summary>
        public IReadOnlyList<IReadOnlyList<double>> BlockOutlines =>
            _beam.GetSequence(DicomTags.BlockSequence).Select(b => b.GetDecimals(DicomTags.BlockData)).ToArray();

        /// <summary>Each block's BlockType (300A,00F8), APERTURE or SHIELDING, and its outline (x, y pairs in mm at the
        /// isocentre plane), in the order BlockOutlines gives them.</summary>
        public IReadOnlyList<(string? Type, IReadOnlyList<double> Outline)> Blocks =>
            _beam.GetSequence(DicomTags.BlockSequence)
                .Select(b => (b.GetString(DicomTags.BlockType)?.Trim().ToUpperInvariant(), (IReadOnlyList<double>)b.GetDecimals(DicomTags.BlockData)))
                .ToArray();

        // ---- from the first control point ----

        public double? NominalBeamEnergy => _firstControlPoint?.GetDecimal(DicomTags.NominalBeamEnergy);
        public double? GantryAngle => _firstControlPoint?.GetDecimal(DicomTags.GantryAngle);
        public double? BeamLimitingDeviceAngle => _firstControlPoint?.GetDecimal(DicomTags.BeamLimitingDeviceAngle);
        public double? PatientSupportAngle => _firstControlPoint?.GetDecimal(DicomTags.PatientSupportAngle);

        /// <summary>
        /// Table top positions from the first control point, millimetres. Measured as vertical 0,
        /// longitudinal 1000 and lateral 0 in all nine plans. Distances, but not an SSD - the
        /// longitudinal value coinciding with SourceAxisDistance is noted and not relied upon.
        /// </summary>
        public double? TableTopVerticalPosition => _firstControlPoint?.GetDecimal(DicomTags.TableTopVerticalPosition);

        public double? TableTopLongitudinalPosition =>
            _firstControlPoint?.GetDecimal(DicomTags.TableTopLongitudinalPosition);

        public double? TableTopLateralPosition => _firstControlPoint?.GetDecimal(DicomTags.TableTopLateralPosition);

        /// <summary>SourceToSurfaceDistance (300A,0130), millimetres. The SSD a scan's header also states.</summary>
        public double? SourceToSurfaceDistance => _firstControlPoint?.GetDecimal(DicomTags.SourceToSurfaceDistance);

        /// <summary>
        /// IsocenterPosition (300A,012C): x, y, z in the patient coordinate system. Measured as
        /// <c>0, -100.00931966449, ~0</c> in every one of the nine plans - so with SSD taken as equal
        /// to <see cref="SourceAxisDistance"/>, which places the water surface at the isocentre plane,
        /// this y is the surface position. <i>That chain rests on the SSD assumption and must be
        /// revisited.</i>
        /// </summary>
        public IReadOnlyList<double> IsocenterPosition =>
            _firstControlPoint?.GetDecimals(DicomTags.IsocenterPosition) ?? Array.Empty<double>();

        /// <summary>
        /// SurfaceEntryPoint (300A,012E), where present. This is what pymedphys's geometry convention
        /// uses to locate the phantom surface, so it is the preferred origin for sampling a scan line
        /// out of a dose - see the review of 2026-10-02.
        /// </summary>
        public IReadOnlyList<double> SurfaceEntryPoint =>
            _firstControlPoint?.GetDecimals(DicomTags.SurfaceEntryPoint) ?? Array.Empty<double>();

        /// <summary>
        /// Whether the beam is flattening-filter-free, from PrimaryFluenceModeSequence. Null when the
        /// sequence is absent, which is not the same as flattened - an older plan simply does not say.
        /// </summary>
        public bool? IsFluenceModeFff
        {
            get
            {
                var fluence = _beam.GetFirstItem(DicomTags.PrimaryFluenceModeSequence);
                if (fluence is null) return null;
                string? mode = fluence.GetString(DicomTags.FluenceMode);
                if (string.Equals(mode, "STANDARD", StringComparison.OrdinalIgnoreCase)) return false;
                if (!string.Equals(mode, "NON_STANDARD", StringComparison.OrdinalIgnoreCase)) return null;
                string? id = fluence.GetString(DicomTags.FluenceModeID);
                return id is not null && id.Contains("FFF", StringComparison.OrdinalIgnoreCase);
            }
        }

        /// <summary>
        /// Jaw positions by device type - ASYMX, ASYMY, X, Y, MLCX, MLCY - from the first control
        /// point's BeamLimitingDevicePositionSequence. Millimetres, and for a jaw pair two values.
        /// </summary>
        public IReadOnlyDictionary<string, IReadOnlyList<double>> LeafJawPositions
        {
            get
            {
                var positions = new Dictionary<string, IReadOnlyList<double>>(StringComparer.OrdinalIgnoreCase);
                if (_firstControlPoint is null) return positions;
                foreach (var device in _firstControlPoint.GetSequence(DicomTags.BeamLimitingDevicePositionSequence))
                {
                    string? type = device.GetString(DicomTags.RTBeamLimitingDeviceType);
                    if (!string.IsNullOrEmpty(type))
                        positions[type] = device.GetDecimals(DicomTags.LeafJawPositions);
                }
                return positions;
            }
        }

        /// <summary>
        /// Field size at the isocentre from the jaw positions: crossplane from the X jaws, inplane from
        /// the Y jaws, in millimetres. Null for either axis whose jaws are absent.
        /// <para>
        /// <i>A reading, not a standard definition:</i> field size is taken as the separation of the
        /// jaw pair, which is right for an open rectangular field and is what the mcc header's
        /// FIELD_CROSSPLANE and FIELD_INPLANE describe. An MLC-shaped field has no single field size
        /// and this will report the jaw opening around it.
        /// </para>
        /// </summary>
        public (double? CrossplaneMm, double? InplaneMm) FieldSizeAtIsocentre
        {
            get
            {
                var jaws = LeafJawPositions;
                return (Separation(jaws, "ASYMX") ?? Separation(jaws, "X"),
                        Separation(jaws, "ASYMY") ?? Separation(jaws, "Y"));

                static double? Separation(IReadOnlyDictionary<string, IReadOnlyList<double>> all, string type) =>
                    all.TryGetValue(type, out var p) && p.Count == 2 ? Math.Abs(p[1] - p[0]) : null;
            }
        }

        /// <summary>
        /// The field an X MLC leaves open at the isocentre, inside the jaws: crossplane from the open leaves' tips,
        /// inplane from their boundaries, each clipped to its jaws. Null without an MLCX at the first control point or its
        /// leaf boundaries, or with no leaf pair open. For the Graphs tab's field size (FX12: crcrewso, 2026-12-02, "why
        /// aren't the mlc defined fields visible"), where the jaws, 1 cm back, filed a 10 cm MLC field as 12 x 10.
        /// </summary>
        public (double CrossplaneMm, double InplaneMm)? MlcOpeningAtIsocentre => MlcOpening(LeafJawPositions, MlcxLeafBoundaries);

        /// <summary>The MLCX's LeafPositionBoundaries (300A,00BE), in mm at the isocentre; null without an MLCX.</summary>
        public IReadOnlyList<double>? MlcxLeafBoundaries =>
            _beam.GetSequence(DicomTags.BeamLimitingDeviceSequence)
                .FirstOrDefault(d => string.Equals(d.GetString(DicomTags.RTBeamLimitingDeviceType), "MLCX", StringComparison.OrdinalIgnoreCase))
                ?.GetDecimals(DicomTags.LeafPositionBoundaries);

        /// <summary><see cref="MlcOpeningAtIsocentre"/> from the positions by device type and the MLCX leaf boundaries.</summary>
        public static (double CrossplaneMm, double InplaneMm)? MlcOpening(IReadOnlyDictionary<string, IReadOnlyList<double>> positions,
            IReadOnlyList<double>? boundaries)
        {
            if (positions is null || !positions.TryGetValue("MLCX", out var leaves) || leaves.Count < 2 || leaves.Count % 2 != 0) return null;
            int pairs = leaves.Count / 2;
            if (boundaries is null || boundaries.Count != pairs + 1) return null;
            var (x1, x2) = Pair(positions, "ASYMX") ?? Pair(positions, "X") ?? (double.NegativeInfinity, double.PositiveInfinity);
            var (y1, y2) = Pair(positions, "ASYMY") ?? Pair(positions, "Y") ?? (double.NegativeInfinity, double.PositiveInfinity);
            double left = double.PositiveInfinity, right = double.NegativeInfinity, low = double.PositiveInfinity, high = double.NegativeInfinity;
            for (int i = 0; i < pairs; i++)
            {
                double a = Math.Max(leaves[i], x1), b = Math.Min(leaves[pairs + i], x2);
                double lo = Math.Max(Math.Min(boundaries[i], boundaries[i + 1]), y1), hi = Math.Min(Math.Max(boundaries[i], boundaries[i + 1]), y2);
                if (b - a <= 0.1 || hi - lo <= 0.1) continue;   // closed, or behind a jaw
                left = Math.Min(left, a); right = Math.Max(right, b); low = Math.Min(low, lo); high = Math.Max(high, hi);
            }
            return right > left ? (right - left, high - low) : null;

            static (double, double)? Pair(IReadOnlyDictionary<string, IReadOnlyList<double>> jaws, string type) =>
                jaws.TryGetValue(type, out var p) && p.Count == 2 ? (Math.Min(p[0], p[1]), Math.Max(p[0], p[1])) : null;
        }

        public override string ToString() => $"#{BeamNumber} {BeamName} ({RadiationType})";
    }
}
