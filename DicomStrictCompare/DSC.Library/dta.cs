using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace DSC.Library
{
    /// <summary>
    /// Holds all information needed for a single comparison set
    /// </summary>
    public class Dta
    {

        /// <summary>
        /// Distance unit for the DTA test. Should be true: Distance is in mm.
        /// If false (reserved for a future voxel-based mode), the dose difference alone decides pass or fail
        /// and Distance is ignored.
        /// </summary>
        public bool UseMM { get; }

        /// <summary>
        /// Low-dose threshold: the fraction of the global reference dose below which a point is not evaluated.
        /// Only the reference dose is tested against it.
        /// </summary>
        public double Threshold { get; }

        /// <summary>
        /// Dose-difference criterion, as a fraction
        /// </summary>
        public double Tolerance { get; }

        /// <summary>
        /// Distance to agreement (DTA), in mm
        /// </summary>
        public double Distance { get; }

        /// <summary>
        /// Global: the dose difference is a fraction of the global reference dose.
        /// Local: a fraction of the reference dose at each point.
        /// </summary>
        public CalcType Type { get; }

        /// <summary>
        /// Algorithm of use, DTA being simple, Gamma being weighted complex and expensive but more commonly used
        /// </summary>
        public ComparisonTest Algorithm { get; }

        /// <summary>
        /// skin depth removed from source phantom before matching
        /// </summary>
        //TODO: verify if this is source, target, or both
        public int TrimWidth { get; }

        /// <summary>
        /// Backwards compatable placeholder for logic
        /// </summary>
        public bool Global => (Type == CalcType.Global) ? true : false;

        /// <summary>
        /// lists the possible scope limit techniques for voxel to voxel comparison. 
        /// </summary>
        public enum CalcType { 
            /// <summary>
            /// perccent difference is taken to mean that pass or fail is based on the difference between source and target based on the fraction of source dmax 
            /// </summary>
            Global,
            /// <summary>
            /// percent difference conditions are based solely on the source and target doses at the point of inspection
            /// </summary>
            Local };

        /// <summary>
        /// list of supported comparison algorithms 
        /// </summary>
        //TODO: future features here, adding penumbra detection percent difference dta complex andrew analysis
        public enum ComparisonTest { 
            /// <summary>
            /// The strict test (TG-218's composite test): the dose difference, global or local, then whether the evaluated
            /// dose lies between the reference doses at the DTA distance.
            /// </summary>
            strict, 
            /// <summary>
            /// impliments gamma evaluation function
            /// </summary>
            //TODO: get references 
            gamma };

        /// <summary>
        /// Results summary
        /// </summary>
        List<string> Summary => new List<string> { (Tolerance * 100).ToString("0.0"), Distance.ToString("0.00"), (Threshold * 100).ToString("0.0"), Type.ToString(), UseMM ? "mm" : "voxel" };

        /// <summary>
        /// Constructor
        /// </summary>
        /// <param name="useMM">if true trim is mm defined, if false trim is voxel defined</param>
        /// <param name="threshold">minimum percent of Dmax for the dose to be calculated</param>
        /// <param name="tolerance">fractional diference from source that will return a pass</param>
        /// <param name="distance">distance for dta algorithm</param>
        /// <param name="relative">dose comparison tolerance condition</param>
        /// <param name="gamma">dose comparison algorithm</param>
        /// <param name="trim">depth of voxels to remove from surface of phantoms</param>
        public Dta(bool useMM, double threshold, double tolerance, double distance = 0, bool relative = true, bool gamma = false, int trim = 0)
        {
            UseMM = useMM;
            Threshold = threshold;
            Tolerance = tolerance;
            Distance = distance;
            TrimWidth = trim;
            Type = relative ? CalcType.Global : CalcType.Local;
            Algorithm = gamma ? ComparisonTest.gamma : ComparisonTest.strict;
        }

        /// <summary>
        /// Reads what <see cref="ToString"/> writes: tolerance and threshold in percent, then Global or Local, then the
        /// unit. Algorithm and trim aren't in that text, so they take their defaults (dta, 0).
        /// </summary>
        /// <param name="fromDtaToString"></param>
        public Dta(string fromDtaToString)
        {
            if (fromDtaToString == null) throw new ArgumentNullException(nameof(fromDtaToString));
            string[] values = fromDtaToString.Replace(", ", "|").Split('|');
            if (values.Length != 5) throw new FormatException($"Expected 5 values as Dta.ToString writes them, got {values.Length}: '{fromDtaToString}'.");
            Tolerance = Convert.ToDouble(values[0]) / 100;
            Distance = Convert.ToDouble(values[1]);
            Threshold = Convert.ToDouble(values[2]) / 100;
            Type = Enum.Parse<CalcType>(values[3], ignoreCase: true);
            UseMM = values[4] == "mm";
        }

        /// <summary>
        /// Shorter Summary 
        /// </summary>
        /// <returns></returns>
        public string ShortToString() => (Tolerance * 100.0).ToString("0.0") + "% " + Distance.ToString() + (Global? " Global": " Local") +  (UseMM ? " mm" : " voxels");

        /// <summary>
        /// Impliments standard tostring with comma. old way of reporting results
        /// </summary>
        /// <returns></returns>
        public override string ToString() => String.Join(", ", Summary);
        
        /// <summary>
        /// Returns the header for the ToString() function
        /// </summary>
        /// <returns>String</returns> 
        static public string Titles()
        {
            string[] titles = new string[] { "Dose difference", "DTA", "Threshold", "Global?", "Unit" };
            return String.Join(", ", titles);
        }

        /// <summary>
        /// Tests equivalency 
        /// </summary>
        /// <param name="dta"></param>
        /// <returns></returns>
        public bool Equals(Dta dta)
        {
            if (dta == null) throw new ArgumentNullException(nameof(dta));
            bool ret = true;
            if (Distance != dta.Distance)
                ret = false;
            else if (Type != dta.Type)
                ret = false;
            else if (Threshold != dta.Threshold)
                ret = false;
            else if (Tolerance != dta.Tolerance)
                ret = false;
            else if (TrimWidth != dta.TrimWidth)
                ret = false;
            else if (UseMM != dta.UseMM)
                ret = false;
            return ret;
        }
    }


}
