namespace LyricOverlay.Core.Infrastructure;

/// <summary>
/// Writes a file atomically: content goes to a sibling ".tmp" file first, then moves
/// over the target, so a crash mid-write never leaves a truncated file at the target.
/// </summary>
internal static class AtomicFileWriter
{
    public static void Write(string path, string content)
    {
        var directory = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        var tempPath = path + ".tmp";
        File.WriteAllText(tempPath, content);
        File.Move(tempPath, path, overwrite: true);
    }
}
