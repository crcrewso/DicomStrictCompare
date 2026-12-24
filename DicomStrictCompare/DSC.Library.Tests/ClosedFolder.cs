using System;
using System.Diagnostics;
using System.IO;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace DSC.Library.Tests
{
    /// <summary>A folder this user may not open, until disposed; the test is inconclusive where that can't be arranged (root).</summary>
    public sealed class ClosedFolder : IDisposable
    {
        private readonly string _path;

        public ClosedFolder(string path)
        {
            _path = Directory.CreateDirectory(path).FullName;
            if (OperatingSystem.IsWindows()) Icacls("/deny", "*S-1-1-0:(RD)");
            else File.SetUnixFileMode(_path, UnixFileMode.None);
            try { Directory.GetFiles(_path); }
            catch (UnauthorizedAccessException) { return; }
            Dispose();
            Assert.Inconclusive("this user can open every folder");
        }

        public void Dispose()
        {
            if (OperatingSystem.IsWindows()) Icacls("/remove:d", "*S-1-1-0");
            else File.SetUnixFileMode(_path, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }

        private void Icacls(string verb, string who)
        {
            using var p = Process.Start(new ProcessStartInfo("icacls", new[] { _path, verb, who }) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true })!;
            p.StandardOutput.ReadToEnd();
            p.WaitForExit();
        }
    }
}
