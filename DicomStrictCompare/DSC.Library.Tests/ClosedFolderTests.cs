using System;
using System.IO;
using System.Linq;
using DSC.Library.Profiles;
using DSC.Library.Results.DICOM;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace DSC.Library.Tests
{
    /// <summary>FX27: a sub-folder DSC may not open is listed and passed by; the chosen folder itself still throws.</summary>
    [TestClass]
    public class ClosedFolderTests
    {
        private string _root = "";

        [TestInitialize]
        public void Make()
        {
            _root = Path.Combine(Path.GetTempPath(), "dsc-closed-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Path.Combine(_root, "a", "deeper"));
        }

        [TestCleanup]
        public void Clear() => Directory.Delete(_root, true);

        [TestMethod]
        public void DosesInTheOtherFoldersAreStillRead()
        {
            string dose = TestData.DoseFiles.First();
            File.Copy(dose, Path.Combine(_root, "a", "deeper", "RD.dcm"));
            using var closed = new ClosedFolder(Path.Combine(_root, "closed"));
            var contents = RTFolderReader.Read(_root, recursive: true, headersOnly: true);
            Assert.AreEqual(1, contents.Doses.Count);
            var (path, reason) = contents.Unreadable.Single();
            Assert.AreEqual(Path.Combine(_root, "closed"), path);
            StringAssert.Contains(reason, "no permission to open this folder");
        }

        [TestMethod]
        public void ScansInTheOtherFoldersAreStillRead()
        {
            File.Copy(Directory.GetFiles(Path.Combine(TestData.ResourcesDirectory!, "ptw scans"), "*.mcc").Single(), Path.Combine(_root, "a", "deeper", "scan.mcc"));
            using var closed = new ClosedFolder(Path.Combine(_root, "closed"));
            var (scans, files, unreadable) = ProfileBatch.ReadScans(_root);
            Assert.AreEqual(1, files);
            Assert.AreNotEqual(0, scans.Count);
            Assert.AreEqual(Path.Combine(_root, "closed"), unreadable.Single().Path);
            Assert.AreEqual(0, ProfileBatch.ReadScans(_root, "^closed$").Unreadable.Count, "a folder left out on purpose isn't listed");
        }

        [TestMethod]
        public void TheChosenFolderItselfStillThrows()
        {
            using var closed = new ClosedFolder(Path.Combine(_root, "closed"));
            Assert.ThrowsExactly<UnauthorizedAccessException>(() => RTFolderReader.Read(Path.Combine(_root, "closed"), recursive: true));
        }
    }
}
