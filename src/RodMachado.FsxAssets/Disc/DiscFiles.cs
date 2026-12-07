using DiscUtils.Iso9660;
using DiscUtils.Udf;

namespace RodMachado.FsxAssets.Disc;

/// <summary>
/// The files at the root of an FSX disc: a DVD in a drive, or a disc image read directly, without mounting it in Windows
/// (5/12). Tools that need a real file (msi.dll, expand.exe) get a path: the file itself on a drive, a temporary copy
/// from an image.
/// </summary>
public interface IDiscFiles : IDisposable
{
    /// <summary>"E:\" or the image file name, for the messages.</summary>
    string Name { get; }

    /// <summary>The names of the files at the root of the disc.</summary>
    IReadOnlyList<string> RootFiles();

    /// <summary>A path to a root file that tools can open; give it back with <see cref="Release"/>.</summary>
    string LocalPath(string fileName);

    void Release(string localPath);
}

/// <summary>A disc in a drive (or any folder with the disc's files).</summary>
public sealed class DriveFiles(string root) : IDiscFiles
{
    public string Name => root;
    public IReadOnlyList<string> RootFiles() => Directory.GetFiles(root).Select(f => Path.GetFileName(f)).ToList();
    public string LocalPath(string fileName) => Path.Combine(root, fileName);
    public void Release(string localPath) { }
    public void Dispose() { }
}

/// <summary>
/// A disc image (.iso) read with DiscUtils: UDF (the FSX DVDs are UDF), else ISO 9660 with Joliet names. The files tools
/// need are copied to a temporary folder, removed when released or when the image is closed.
/// </summary>
public sealed class IsoFiles : IDiscFiles
{
    private readonly FileStream _stream;
    private readonly DiscUtils.DiscFileSystem _fileSystem;
    private readonly string _temp = Path.Combine(Path.GetTempPath(), "rml-iso-" + Guid.NewGuid().ToString("N"));

    public IsoFiles(string isoPath)
    {
        Name = Path.GetFileName(isoPath);
        _stream = File.OpenRead(isoPath);
        try
        {
            _fileSystem = UdfReader.Detect(_stream) ? new UdfReader(_stream)
                : CDReader.Detect(_stream) ? new CDReader(_stream, joliet: true)
                : throw new InvalidDataException($"{Name} is not a disc image (UDF or ISO 9660)");
        }
        catch
        {
            _stream.Dispose();
            throw;
        }
    }

    public string Name { get; }

    public IReadOnlyList<string> RootFiles() =>
        _fileSystem.GetFiles("").Select(f => Path.GetFileName(f.TrimEnd('/', '\\')).Split(';')[0]).Where(n => n.Length > 0).ToList();

    public string LocalPath(string fileName)
    {
        var name = _fileSystem.GetFiles("").FirstOrDefault(f =>
            string.Equals(Path.GetFileName(f.TrimEnd('/', '\\')).Split(';')[0], fileName, StringComparison.OrdinalIgnoreCase))
            ?? throw new FileNotFoundException($"{fileName} is not in {Name}");
        Directory.CreateDirectory(_temp);
        var copy = Path.Combine(_temp, fileName);
        using (var from = _fileSystem.OpenFile(name, FileMode.Open, FileAccess.Read))
        using (var to = File.Create(copy))
            from.CopyTo(to, 1 << 20);
        return copy;
    }

    public void Release(string localPath)
    {
        try { if (localPath.StartsWith(_temp, StringComparison.Ordinal)) File.Delete(localPath); }
        catch (IOException) { }
    }

    public void Dispose()
    {
        _fileSystem.Dispose();
        _stream.Dispose();
        Folders.TryDelete(_temp);
    }
}
