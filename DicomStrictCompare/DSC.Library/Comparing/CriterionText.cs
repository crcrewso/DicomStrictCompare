using System.Globalization;

namespace DSC.Library.Comparing
{
    /// <summary>
    /// A criterion written one way everywhere: "Gamma 3%/2 mm/10%, global", "Strict 3%/2 mm/10%, local". The parts are
    /// the dose difference, the DTA and the low-dose threshold, as MPPG 5.b writes "3%/2 mm/10%" (RD16, L7).
    /// </summary>
    public static class CriterionText
    {
        public static string Format(bool gamma, double doseDifferencePercent, double dtaMm, double thresholdPercent, bool global) =>
            string.Create(CultureInfo.InvariantCulture,
                $"{(gamma ? "Gamma" : "Strict")} {doseDifferencePercent:0.###}%/{dtaMm:0.###} mm/{thresholdPercent:0.###}%, {(global ? "global" : "local")}");
    }
}
