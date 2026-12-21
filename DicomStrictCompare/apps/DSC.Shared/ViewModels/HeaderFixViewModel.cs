using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using DSC.Library;
using DSC.Library.Profiles;
using DSC.Shared.Graphs;

namespace DSC.Shared.ViewModels;

/// <summary>What the person chose in the header-fix form.</summary>
public enum HeaderFixOutcome { Cancel, Save, Remove }

/// <summary>
/// The form for fixing one scan's header (crcrewso, 2026-11-17: "lets users fix the metadata per profile"): filled from
/// the scan's fix if it has one, else from its file's header, so only what is wrong needs typing. Saved as a
/// <see cref="ScanHeaderFix"/> in the scans folder's fixes file; the scan file is never changed.
/// </summary>
public sealed partial class HeaderFixViewModel : ObservableObject
{
    public static IReadOnlyList<string> WedgeAngles { get; } = new[] { "open", "10", "15", "20", "25", "30", "45", "60" };
    public static IReadOnlyList<string> Directions { get; } = new[] { "IN", "OUT" };
    /// <summary>A profile's direction: as its file says, or set by hand (crcrewso, 2026-11-30: a scan that is "actually a
    /// diagonal scan").</summary>
    public const string CurveAsFile = "as the file says";
    public static IReadOnlyList<string> Curves { get; } = new[] { CurveAsFile, "Inplane", "Crossplane", "Diagonal" };

    /// <summary>The scan file, relative to the scans folder, and the scan's number in it.</summary>
    public required string File { get; init; }
    public required int ScanNumber { get; init; }
    /// <summary>How many scans the file holds, so the form can offer "every scan in this file".</summary>
    public required int ScansInFile { get; init; }
    /// <summary>"The file says: Photon 10MV 100 mm x 100 mm, no wedge".</summary>
    public required string FileSays { get; init; }
    /// <summary>What the header check found, or blank.</summary>
    public required string CheckSays { get; init; }
    /// <summary>The curve as the file says it, which names the diagonal a "Diagonal" fix means.</summary>
    public CurveType OriginalCurve { get; init; }
    /// <summary>Whether a fix is saved for this scan (or its file) already: Remove is offered then.</summary>
    public required bool HasFix { get; init; }
    /// <summary>The fixes file the form saves to.</summary>
    public required string FixesPath { get; init; }

    [ObservableProperty] private bool _wholeFile;
    [ObservableProperty] private string _energy = "";
    [ObservableProperty] private bool _fff;
    [ObservableProperty] private string _fieldCrossplaneMm = "";
    [ObservableProperty] private string _fieldInplaneMm = "";
    [ObservableProperty, NotifyPropertyChangedFor(nameof(IsWedged))] private string _wedgeAngle = "open";
    /// <summary>IN or OUT; null while the wedge is open, so the form shows it empty (crcrewso, 2026-12-01).</summary>
    [ObservableProperty] private string? _wedgeDirection;
    private string _lastDirection = "IN";

    /// <summary>A wedge is chosen, so its direction can be set; greyed out for an open field.</summary>
    public bool IsWedged => WedgeAngle != "open";

    partial void OnWedgeAngleChanged(string value)
    {
        if (value == "open") { if (WedgeDirection is { } d) _lastDirection = d; WedgeDirection = null; }
        else WedgeDirection ??= _lastDirection;
    }
    [ObservableProperty] private string _curve = CurveAsFile;
    /// <summary>Taken with the tank, or its software, the other way round along that axis (crcrewso, 2026-12-01).</summary>
    [ObservableProperty] private bool _mirrorInplane;
    [ObservableProperty] private bool _mirrorCrossplane;
    [ObservableProperty] private string _note = "";
    [ObservableProperty, NotifyPropertyChangedFor(nameof(HasProblem))] private string _problem = "";

    public bool HasProblem => Problem.Length > 0;

    /// <summary>
    /// Apply (crcrewso, 2026-12-21: "apply the change and let it recalculate but not close the popup"): saves the fix and
    /// recalculates the scans it touches, leaving the form open. Set by the tab that opened the form; null hides Apply.
    /// </summary>
    public Func<Task>? ApplyNow { get; set; }
    public bool CanApply => ApplyNow is not null;
    /// <summary>The fix the last Apply saved, so Save with nothing changed since closes without recalculating again.</summary>
    public ScanHeaderFix? Applied { get; private set; }
    [ObservableProperty] private bool _isApplying;
    /// <summary>What the last Apply did, shown under the form.</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(HasAppliedNote))] private string _appliedNote = "";
    public bool HasAppliedNote => AppliedNote.Length > 0;

    /// <summary>Saves and recalculates, as Save does, but stays open; nothing when a value can't be used (Problem says why).</summary>
    public async Task ApplyAsync()
    {
        if (ApplyNow is null || IsApplying || ToFix() is not { } fix) return;
        IsApplying = true;
        try
        {
            await ApplyNow();
            Applied = fix;
            AppliedNote = $"Applied at {DateTime.Now:HH:mm:ss}: {fix.Describe()}. Save closes; Cancel closes and keeps it.";
        }
        finally { IsApplying = false; }
    }

    /// <summary>Whether Save would save what Apply already did: then it only closes.</summary>
    public bool AlreadyApplied => Applied is not null && ToFix() is { } now && now with { Changed = null } == Applied with { Changed = null };
    public bool HasCheck => CheckSays.Length > 0;
    public bool CanFixWholeFile => ScansInFile > 1;

    public bool IsElectron { get; init; }

    /// <summary>The scan is a profile, so its direction can be set; a depth dose's can't.</summary>
    public bool CanSetCurve { get; init; }

    /// <summary>The form for a row's scan, filled from its fix if it has one, else from its header.</summary>
    public static HeaderFixViewModel For(ScanPairRow row, string scansFolder, ScanHeaderFixes fixes, int scansInFile)
    {
        ArgumentNullException.ThrowIfNull(row);
        return For(row.Pair.Scan, row.Pair.HeaderCheck, scansFolder, fixes, scansInFile);
    }

    /// <summary>The form for one scan, from Doses vs scans or either set of Scans vs scans (crcrewso, 2026-12-01).</summary>
    public static HeaderFixViewModel For(ScanRef scan, ScanHeaderCheckResult check, string scansFolder, ScanHeaderFixes fixes, int scansInFile)
    {
        ArgumentNullException.ThrowIfNull(scan);
        ArgumentNullException.ThrowIfNull(check);
        ArgumentNullException.ThrowIfNull(fixes);
        string key = ScanHeaderFixes.KeyOf(scansFolder, scan.File);
        var fix = fixes.For(key, scan.ScanNumber);
        var original = scan.OriginalBeam ?? scan.Profile.Beam;   // the file's own header
        var now = scan.Profile.Beam;                              // as the last run used it, fixed or not
        var ci = CultureInfo.InvariantCulture;
        scan.Profile.Conditions.RawHeaders.TryGetValue("WEDGE", out string? wedgeText);
        var (angle, direction) = ScanDoseMatching.ScanWedge(now.WedgeAngleDegrees, wedgeText);
        string? originalWedgeText = null;
        if (scan.OriginalBeam is null) originalWedgeText = wedgeText;
        var originalCurve = (scan.OriginalScan ?? scan.Profile.Scan).CurveType;
        var form = new HeaderFixViewModel
        {
            ExistingFileFix = fixes.Fixes.FirstOrDefault(f => f.Scan is null && string.Equals(f.File, key, StringComparison.OrdinalIgnoreCase)),
            File = key,
            ScanNumber = scan.ScanNumber,
            ScansInFile = scansInFile,
            FileSays = $"The file says: {original}"
                + (original.WedgeAngleDegrees is > 0 || originalWedgeText is { Length: > 0 } ? $", wedge {originalWedgeText ?? original.WedgeAngleDegrees?.ToString("0.#", ci)}" : ", no wedge")
                + $", {ScanHeaderFix.CurveWords(originalCurve)}",
            CheckSays = check.Summary is { } s ? "The header check says: " + s : "",
            HasFix = fix is not null,
            FixesPath = fixes.SourcePath ?? ScanHeaderFixes.DefaultPath(scansFolder),
            IsElectron = now.Modality == Modality.Electron,
            WholeFile = fix is { Scan: null } && scansInFile > 1,
            Energy = now.Energy?.ToString("0.##", ci) ?? "",
            Fff = now.IsFff == true,
            FieldCrossplaneMm = now.FieldCrossplane?.Millimetres.ToString("0.#", ci) ?? "",
            FieldInplaneMm = now.FieldInplane?.Millimetres.ToString("0.#", ci) ?? "",
            WedgeAngle = angle is > 0 ? angle.Value.ToString("0.#", ci) : "open",
            WedgeDirection = angle is > 0 ? direction ?? "IN" : null,
            CanSetCurve = originalCurve != CurveType.Pdd,
            OriginalCurve = originalCurve,
            Curve = fix?.Curve switch
            {
                CurveType.Inplane => "Inplane",
                CurveType.Crossplane => "Crossplane",
                CurveType.PositiveDiagonal or CurveType.NegativeDiagonal => "Diagonal",
                _ => CurveAsFile,
            },
            Note = fix?.Note ?? "",
            MirrorInplane = fix?.MirrorInplane == true,
            MirrorCrossplane = fix?.MirrorCrossplane == true,
        };
        form.RememberStart();
        return form;
    }

    /// <summary>The file's fix for every scan, if it has one: a whole-file fix keeps what it set unless changed here.</summary>
    public ScanHeaderFix? ExistingFileFix { get; init; }

    /// <summary>The form's values as it opened, so a whole-file fix carries only what was changed.</summary>
    private (string Energy, bool Fff, string Cross, string In, string Wedge, string? Direction, string Curve, bool MirrorIn, bool MirrorCross)? _start;

    /// <summary>Notes the values as filled, so <see cref="ToFix"/> can tell what the person changed.</summary>
    public void RememberStart()
    {
        _start = (Energy, Fff, FieldCrossplaneMm, FieldInplaneMm, WedgeAngle, WedgeDirection, Curve, MirrorInplane, MirrorCrossplane);
        RaiseChanged();
    }

    // Each value changed since the form opened, which the form highlights, subtly (crcrewso, 2026-12-21: "the changes
    // should be highlighted, subtly"): what a fix for every scan in the file carries.
    public bool EnergyChanged => _start is { } s && Energy != s.Energy;
    public bool FffChanged => _start is { } s && Fff != s.Fff;
    public bool FieldCrossplaneChanged => _start is { } s && FieldCrossplaneMm != s.Cross;
    public bool FieldInplaneChanged => _start is { } s && FieldInplaneMm != s.In;
    public bool WedgeChanged => _start is { } s && (WedgeAngle != s.Wedge || WedgeDirection != s.Direction);
    public bool CurveChanged => _start is { } s && Curve != s.Curve;
    public bool MirrorInplaneChanged => _start is { } s && MirrorInplane != s.MirrorIn;
    public bool MirrorCrossplaneChanged => _start is { } s && MirrorCrossplane != s.MirrorCross;

    private static readonly string[] Watched =
    {
        nameof(Energy), nameof(Fff), nameof(FieldCrossplaneMm), nameof(FieldInplaneMm), nameof(WedgeAngle), nameof(WedgeDirection),
        nameof(Curve), nameof(MirrorInplane), nameof(MirrorCrossplane),
    };

    protected override void OnPropertyChanged(System.ComponentModel.PropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (_start is not null && Array.IndexOf(Watched, e.PropertyName) >= 0) RaiseChanged();
    }

    private void RaiseChanged()
    {
        foreach (var name in new[] { nameof(EnergyChanged), nameof(FffChanged), nameof(FieldCrossplaneChanged), nameof(FieldInplaneChanged),
            nameof(WedgeChanged), nameof(CurveChanged), nameof(MirrorInplaneChanged), nameof(MirrorCrossplaneChanged) })
            OnPropertyChanged(name);
    }

    /// <summary>The fix the form describes, or null with <see cref="Problem"/> set when a value can't be used.</summary>
    public ScanHeaderFix? ToFix()
    {
        var ci = CultureInfo.InvariantCulture;
        double? Number(string text, string what)
        {
            if (double.TryParse(text.Trim(), NumberStyles.Float, ci, out double v) && v > 0) return v;
            Problem = $"{what} must be a number above 0.";
            return null;
        }
        Problem = "";
        if (WholeFile && _start is { } start) return ChangedForEveryScan(start, Number);
        if (Number(Energy, "The energy") is not { } energy) return null;
        if (Number(FieldCrossplaneMm, "The crossplane field") is not { } cross) return null;
        if (Number(FieldInplaneMm, "The inplane field") is not { } inplane) return null;
        double wedge = WedgeAngle == "open" ? 0 : double.Parse(WedgeAngle, ci);
        // A diagonal keeps the file's label: crossplane is the positive diagonal, inplane the negative (MP6).
        CurveType? curve = !CanSetCurve ? null : Curve switch
        {
            "Inplane" => CurveType.Inplane,
            "Crossplane" => CurveType.Crossplane,
            "Diagonal" => OriginalCurve is CurveType.Inplane or CurveType.NegativeDiagonal ? CurveType.NegativeDiagonal : CurveType.PositiveDiagonal,
            _ => null,
        };
        var fix = new ScanHeaderFix(File, WholeFile ? null : ScanNumber, energy, IsElectron ? null : Fff, inplane, cross, wedge,
            wedge > 0 ? WedgeDirection : null, string.IsNullOrWhiteSpace(Note) ? null : Note.Trim(), DateTime.UtcNow, curve,
            MirrorInplane ? true : null, MirrorCrossplane ? true : null);
        if (fix.Refusal() is { } why) { Problem = why; return null; }
        return fix;
    }

    /// <summary>The curve the form names, or null for as the file says (and for a depth dose, whose curve isn't set).</summary>
    private CurveType? CurveChosen() => !CanSetCurve ? null : Curve switch
    {
        "Inplane" => CurveType.Inplane,
        "Crossplane" => CurveType.Crossplane,
        "Diagonal" => OriginalCurve is CurveType.Inplane or CurveType.NegativeDiagonal ? CurveType.NegativeDiagonal : CurveType.PositiveDiagonal,
        _ => null,
    };

    /// <summary>
    /// "Every scan in this file" (crcrewso, 2026-12-21: "should only fix the change made with that table"): only the
    /// values changed in the form, and what the file's fix already set, go to every scan; each scan keeps its own header
    /// for the rest, since the form was filled from this one scan.
    /// </summary>
    private ScanHeaderFix? ChangedForEveryScan(
        (string Energy, bool Fff, string Cross, string In, string Wedge, string? Direction, string Curve, bool MirrorIn, bool MirrorCross) start,
        Func<string, string, double?> number)
    {
        var ci = CultureInfo.InvariantCulture;
        var was = ExistingFileFix;
        double? energy = was?.Energy, cross = was?.FieldCrossplaneMm, inplane = was?.FieldInplaneMm, wedge = was?.WedgeAngle;
        string? direction = was?.WedgeDirection;
        bool? fff = was?.Fff, mirrorIn = was?.MirrorInplane, mirrorCross = was?.MirrorCrossplane;
        CurveType? curve = was?.Curve;
        if (Energy != start.Energy && (energy = number(Energy, "The energy")) is null) return null;
        if (FieldCrossplaneMm != start.Cross && (cross = number(FieldCrossplaneMm, "The crossplane field")) is null) return null;
        if (FieldInplaneMm != start.In && (inplane = number(FieldInplaneMm, "The inplane field")) is null) return null;
        if (!IsElectron && Fff != start.Fff) fff = Fff;
        if (WedgeAngle != start.Wedge || WedgeDirection != start.Direction)
        {
            wedge = WedgeAngle == "open" ? 0 : double.Parse(WedgeAngle, ci);
            direction = wedge > 0 ? WedgeDirection : null;
        }
        if (Curve != start.Curve) curve = CurveChosen();
        if (MirrorInplane != start.MirrorIn) mirrorIn = MirrorInplane ? true : null;
        if (MirrorCrossplane != start.MirrorCross) mirrorCross = MirrorCrossplane ? true : null;
        string? note = string.IsNullOrWhiteSpace(Note) ? null : Note.Trim();
        if (energy is null && cross is null && inplane is null && fff is null && wedge is null && curve is null
            && mirrorIn is null && mirrorCross is null)
        {
            Problem = "Nothing is changed for every scan in this file: change a value first, or untick it to fix this scan only.";
            return null;
        }
        var fix = new ScanHeaderFix(File, null, energy, fff, inplane, cross, wedge, direction, note, DateTime.UtcNow, curve, mirrorIn, mirrorCross);
        if (fix.Refusal() is { } why) { Problem = why; return null; }
        return fix;
    }
}
