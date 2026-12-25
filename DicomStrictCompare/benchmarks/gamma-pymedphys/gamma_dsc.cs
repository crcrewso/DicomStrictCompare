#:project ../../DSC.Library/DSC.Library.csproj
// DicomStrictCompare's gamma on its own test doses, to compare with pymedphys' (gamma_pymedphys.py).
//   dotnet run -c Release gamma_dsc.cs -- <doses folder> pairs.tsv dsc.tsv 0.1g,0.5g,1g,2g,3g,5g,10g,1l,3l,10l
using DSC.Library.Gamma;
using DSC.Library.Results.DICOM;
var criteria = args[3].Split(',').Select(c => (double.Parse(c[..^1], System.Globalization.CultureInfo.InvariantCulture), c[^1] == 'l')).ToArray();
using var w = new StreamWriter(args[2]);
foreach (var l in File.ReadLines(args[1]).Skip(1).Select(l => l.Split('\t')))
{
    var reference = DoseGridReader.Read(Path.Combine(args[0], l[1]));
    var evaluated = DoseGridReader.Read(Path.Combine(args[0], l[2]));
    foreach (var (d, local) in criteria)
    {
        var g = GammaShell.Compare(reference, evaluated, new GammaOptions(d, d, LowDoseThresholdPercent: 10, InterpFraction: 10, MaxGamma: 1.1, LocalGamma: local, SkipOncePassed: true));
        w.WriteLine(FormattableString.Invariant($"{l[0]}\t{d}\t{(local ? "local" : "global")}\t{g.Analyzed}\t{g.Passed}")); w.Flush();
    }
    Console.WriteLine(l[0]);
}
