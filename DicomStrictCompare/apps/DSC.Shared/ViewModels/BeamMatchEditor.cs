using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using DSC.Library.Matching;

namespace DSC.Shared.ViewModels;

/// <summary>One parameter's row in the beam-parameter pop-up (DM2).</summary>
public sealed partial class BeamParameterRow : ObservableObject
{
    public BeamParameterRow(BeamParameterOption option)
    {
        Parameter = option.Parameter;
        _use = option.Use;
        _mustMatch = option.MustMatch;
        _toleranceText = option.Tolerance is { } t ? t.ToString("0.###", CultureInfo.InvariantCulture) : "";
        _loose = option.Loose;
    }

    public BeamParameter Parameter { get; }
    public string Name => char.ToUpperInvariant(BeamParameterMatcher.Name(Parameter)[0]) + BeamParameterMatcher.Name(Parameter)[1..];
    public string? Unit => BeamMatchSettings.Unit(Parameter);
    public bool HasTolerance => Unit is not null;
    /// <summary>What the tolerance column shows for a parameter that matches exactly.</summary>
    public string Exact => HasTolerance ? "" : "exact";
    public string Tip => HelpText.BeamParameter(Parameter);

    public bool HasLoose => BeamMatchSettings.HasLoose(Parameter);
    public string LooseLabel => Parameter == BeamParameter.Jaws ? "MLC field may match a jaw field (many to many)" : "Ignore trailing numbers on evaluated";

    [ObservableProperty] private bool _use;
    [ObservableProperty] private bool _mustMatch;
    [ObservableProperty] private string _toleranceText;
    [ObservableProperty] private bool _loose;

    /// <summary>The tolerance typed, or null when it isn't a number of zero or more.</summary>
    public double? Tolerance =>
        double.TryParse(ToleranceText.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out double t) && t >= 0 && double.IsFinite(t) ? t : null;

    public bool ToleranceIsValid => !HasTolerance || Tolerance is not null;
    partial void OnToleranceTextChanged(string value) => OnPropertyChanged(nameof(ToleranceIsValid));

    public BeamParameterOption ToOption() => new(Parameter, Use, MustMatch, HasTolerance ? Tolerance : null, HasLoose && Loose);
}

/// <summary>
/// The beam-parameter pop-up's contents (DM2, crcrewso 2026-12-04): every parameter in the fixed order with Use, Must
/// match and its tolerance, and the pairing. The window shows it; OK writes <see cref="ToSettings"/> back.
/// </summary>
public sealed partial class BeamMatchEditor : ObservableObject
{
    public BeamMatchEditor(BeamMatchSettings settings)
    {
        Rows = settings.Options.Select(o => new BeamParameterRow(o)).ToArray();
        _manyToMany = settings.Pairing == BeamPairing.ManyToMany;
        _scaleByMu = settings.ScaleByMu;
    }

    public IReadOnlyList<BeamParameterRow> Rows { get; }

    [ObservableProperty] private bool _manyToMany;

    /// <summary>DM3: scale the evaluated dose by reference MU / evaluated MU when they differ.</summary>
    [ObservableProperty] private bool _scaleByMu;
    public bool ManyToOne { get => !ManyToMany; set => ManyToMany = !value; }
    partial void OnManyToManyChanged(bool value) => OnPropertyChanged(nameof(ManyToOne));

    public bool IsValid => Rows.All(r => r.ToleranceIsValid);

    /// <summary>The rows that aren't valid, for the message beside OK.</summary>
    public string Problem => IsValid ? "" : "A tolerance must be a number, 0 or more: " + string.Join(", ", Rows.Where(r => !r.ToleranceIsValid).Select(r => r.Name));

    public BeamMatchSettings ToSettings() =>
        new(Rows.Select(r => r.ToOption())) { Pairing = ManyToMany ? BeamPairing.ManyToMany : BeamPairing.ManyToOne, ScaleByMu = ScaleByMu };

    /// <summary>Back to <see cref="BeamMatchSettings.Default"/>, in place.</summary>
    public void Reset()
    {
        var d = BeamMatchSettings.Default;
        foreach (var row in Rows)
        {
            var o = d[row.Parameter];
            row.Use = o.Use;
            row.MustMatch = o.MustMatch;
            row.ToleranceText = o.Tolerance is { } t ? t.ToString("0.###", CultureInfo.InvariantCulture) : "";
            row.Loose = o.Loose;
        }
        ManyToMany = d.Pairing == BeamPairing.ManyToMany;
        ScaleByMu = d.ScaleByMu;
    }
}
