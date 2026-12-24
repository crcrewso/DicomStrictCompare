using System;
using System.Collections.Generic;
using System.IO;

namespace DSC.Library.Results
{
    /// <summary>The files of a folder and its sub-folders, passing by the sub-folders DSC isn't allowed to open (FX27).</summary>
    public static class FolderFiles
    {
        /// <summary>
        /// Every file matching <paramref name="pattern"/>. A sub-folder this user may not open is passed by and added to
        /// <paramref name="skipped"/>. The folder itself, and any other failure (a network drive that goes away), still
        /// throws: a set read in part must not look whole.
        /// </summary>
        public static List<string> Find(string folder, string pattern, bool recursive, ICollection<(string Path, string Reason)> skipped)
        {
            var files = new List<string>();
            var folders = new Stack<string>();
            folders.Push(folder);
            while (folders.TryPop(out string? next))
            {
                try
                {
                    files.AddRange(Directory.GetFiles(next, pattern));
                    if (recursive) foreach (string sub in Directory.GetDirectories(next)) folders.Push(sub);
                }
                catch (UnauthorizedAccessException) when (!ReferenceEquals(next, folder))
                {
                    skipped.Add((next, "no permission to open this folder, so nothing in it was read"));
                }
            }
            return files;
        }
    }
}
