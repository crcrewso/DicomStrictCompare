using System.Text;

namespace DSC.Library
{
    /// <summary>What every CSV file DSC writes has in common.</summary>
    public static class CsvFile
    {
        /// <summary>
        /// UTF-8 with a byte-order mark. Without the mark, Excel reads a double-clicked file in the computer's own code
        /// page and shows "60°" as "60Â°".
        /// </summary>
        public static Encoding Encoding { get; } = new UTF8Encoding(encoderShouldEmitUTF8Identifier: true);
    }
}
