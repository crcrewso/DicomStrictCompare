using System.IO;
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

        /// <summary>Writes the file whole or not at all: an export writes its results twice, and stopping mid-write must not cost the first.</summary>
        public static void Write(string path, string text)
        {
            string part = path + ".part";
            try { File.WriteAllText(part, text, Encoding); File.Move(part, path, overwrite: true); }
            catch { try { File.Delete(part); } catch (IOException) { } catch (System.UnauthorizedAccessException) { } throw; }
        }
    }
}
