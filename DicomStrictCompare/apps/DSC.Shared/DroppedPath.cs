namespace DSC.Shared;

/// <summary>What a location box takes from files and folders dropped on it (crcrewso, 2026-12-30: "is it possible to drag folder into the location box").</summary>
public static class DroppedPath
{
    /// <summary>The first dropped folder, or the folder the first dropped file is in; null for neither. Asks the disk, so call it off the window's thread.</summary>
    public static string? Folder(IEnumerable<string> dropped) =>
        dropped.Select(p => Directory.Exists(p) ? p : System.IO.File.Exists(p) ? Path.GetDirectoryName(p) : null).FirstOrDefault(p => p is not null);

    /// <summary>The first dropped file; null when there is none.</summary>
    public static string? File(IEnumerable<string> dropped) => dropped.FirstOrDefault(System.IO.File.Exists);
}
