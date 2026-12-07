namespace RodMachado.FsxAssets;

/// <summary>Deleting folders whose files may be read-only (files taken from an FSX disc keep the read-only attribute).</summary>
public static class Folders
{
    /// <summary>Deletes <paramref name="folder"/> and everything in it, read-only files too. Nothing if it is not there.</summary>
    public static void Delete(string folder)
    {
        if (!Directory.Exists(folder)) return;
        foreach (var file in Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories))
            File.SetAttributes(file, FileAttributes.Normal);
        Directory.Delete(folder, recursive: true);
    }

    /// <summary>The same, without errors: for temporary folders.</summary>
    public static void TryDelete(string folder)
    {
        try { Delete(folder); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }
}
