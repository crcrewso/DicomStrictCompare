using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace DSC.Shared.Tests;

[TestClass]
public class DroppedPathTests
{
    [TestMethod]
    public void AFolderBoxTakesAFolderOrAFilesFolderAndAFileBoxOnlyAFile()
    {
        string root = Directory.CreateTempSubdirectory("dsc-drop-").FullName;
        try
        {
            string folder = Directory.CreateDirectory(Path.Combine(root, "E15 doses, 6X")).FullName, file = Path.Combine(folder, "RD 1.dcm"), gone = Path.Combine(root, "gone");
            File.WriteAllText(file, "");
            Assert.AreEqual(folder, DroppedPath.Folder(new[] { folder, root }));
            Assert.AreEqual(folder, DroppedPath.Folder(new[] { file }));
            Assert.AreEqual(root, DroppedPath.Folder(new[] { gone, root }));
            Assert.IsNull(DroppedPath.Folder(new[] { gone }));
            Assert.AreEqual(file, DroppedPath.File(new[] { folder, file }));
            Assert.IsNull(DroppedPath.File(new[] { folder }));
            Assert.IsNull(DroppedPath.Folder(Array.Empty<string>()));
        }
        finally { Directory.Delete(root, recursive: true); }
    }
}
