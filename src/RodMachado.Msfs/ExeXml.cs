using System.Text;
using System.Xml;
using System.Xml.Linq;

namespace RodMachado.Msfs;

/// <summary>
/// The instructor in MSFS 2024's <c>exe.xml</c> (fasi finali, step 2, 7/12): MSFS starts it with the simulator and
/// the instructor closes when MSFS does. Only our <c>Launch.Addon</c> is touched (found by its name, or by the path of our
/// executable): the other add-ons, the document flags and the encoding of the file stay as they are. Before every change
/// the previous file is kept as <c>exe.xml.fsxlearningcenter-backup</c>. A file that is not valid XML is never rewritten.
/// </summary>
public static class ExeXml
{
    public const string AddonName = RodMachado.Lessons.ModInfo.LongName + " - instructor";
    public const string ExeName = RodMachado.Lessons.ModInfo.Id + ".Instructor.exe";
    public const string BackupSuffix = ".fsxlearningcenter-backup";
    /// <summary>The entry written before the new name (7/12): replaced by ours, never left beside it.</summary>
    public const string LegacyAddonName = "Rod Machado Lessons instructor";
    public const string LegacyExeName = RodMachado.Lessons.ModInfo.LegacyId + ".Instructor.exe";
    /// <summary>The command line MSFS starts the instructor with: no desktop window, no console, closes with MSFS.</summary>
    public const string AutoCommandLine = "--auto --nowindow --hidden";

    /// <summary>The installed instructor (%LOCALAPPDATA%\FsxLearningCenter\app).</summary>
    public static string InstalledExe => Path.Combine(RodMachado.Lessons.ModInfo.DataFolder, "app", ExeName);

    /// <summary>Our entry in the exe.xml of every MSFS 2024 installation: added (on) or removed (off). One line per file.</summary>
    public static IReadOnlyList<string> SetAutoStart(IEnumerable<MsfsInstallation> msfs2024, bool on, string exePath)
    {
        var lines = new List<string>();
        foreach (var msfs in msfs2024)
        {
            try { lines.Add($"exe.xml ({msfs.Edition}): " + (on ? Register(msfs.ExeXmlPath, exePath, AutoCommandLine) : Unregister(msfs.ExeXmlPath))); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { lines.Add($"exe.xml ({msfs.Edition}): not changed ({ex.Message})"); }
        }
        return lines;
    }

    static ExeXml() => Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

    /// <summary>Adds or updates our entry. Returns what was done, for the installer's log.</summary>
    public static string Register(string exeXmlPath, string exePath, string commandLine)
    {
        var doc = Load(exeXmlPath, out var problem);
        if (doc is null) return problem!;
        var root = doc.Root!;
        var entries = Ours(root).ToList();
        var entry = entries.FirstOrDefault();
        foreach (var extra in entries.Skip(1))
        {
            if (extra.PreviousNode is XText space && string.IsNullOrWhiteSpace(space.Value)) space.Remove();
            extra.Remove();
        }
        var created = entry is null;
        if (entry is null)
        {
            // laid out as MSFS writes it: after the last element, two spaces of indent
            entry = new XElement("Launch.Addon",
                new XText("\r\n    "), new XElement("Name", AddonName),
                new XText("\r\n    "), new XElement("Disabled", "False"),
                new XText("\r\n    "), new XElement("Path", exePath),
                new XText("\r\n    "), new XElement("CommandLine", commandLine),
                new XText("\r\n  "));
            if (root.Elements().LastOrDefault() is { } last) last.AddAfterSelf(new XText("\r\n  "), entry);
            else root.Add(new XText("\r\n  "), entry, new XText("\r\n"));
        }
        Set(entry, "Name", AddonName);
        Set(entry, "Disabled", "False");
        Set(entry, "Path", exePath);
        Set(entry, "CommandLine", commandLine);
        Save(doc, exeXmlPath);
        var globallyOff = string.Equals(root.Element("Disabled")?.Value.Trim(), "True", StringComparison.OrdinalIgnoreCase);
        return (created ? "added" : "updated") + (globallyOff ? " (but exe.xml is disabled as a whole: <Disabled>True</Disabled>)" : "");
    }

    /// <summary>Removes our entry (the file is left alone when it has none).</summary>
    public static string Unregister(string exeXmlPath)
    {
        if (!File.Exists(exeXmlPath)) return "nothing to remove";
        var doc = Load(exeXmlPath, out var problem);
        if (doc is null) return problem!;
        var entries = Ours(doc.Root!).ToList();
        if (entries.Count == 0) return "nothing to remove";
        foreach (var e in entries)
        {
            if (e.PreviousNode is XText space && string.IsNullOrWhiteSpace(space.Value)) space.Remove();
            e.Remove();
        }
        Save(doc, exeXmlPath);
        return "removed";
    }

    /// <summary>True when the file starts our instructor, false when it does not, null when it cannot be read.</summary>
    public static bool? IsRegistered(string exeXmlPath)
    {
        if (!File.Exists(exeXmlPath)) return false;
        try
        {
            return Ours(XDocument.Load(exeXmlPath).Root!).Any(e =>
                !string.Equals(e.Element("Disabled")?.Value.Trim(), "True", StringComparison.OrdinalIgnoreCase));
        }
        catch (Exception ex) when (ex is XmlException or IOException or UnauthorizedAccessException) { return null; }
    }

    private static IEnumerable<XElement> Ours(XElement root) => root.Elements("Launch.Addon").Where(e =>
    {
        var name = e.Element("Name")?.Value.Trim();
        var path = e.Element("Path")?.Value.Trim() ?? "";
        return string.Equals(name, AddonName, StringComparison.OrdinalIgnoreCase)
            || string.Equals(name, LegacyAddonName, StringComparison.OrdinalIgnoreCase)
            || path.EndsWith(ExeName, StringComparison.OrdinalIgnoreCase)
            || path.EndsWith(LegacyExeName, StringComparison.OrdinalIgnoreCase);
    });

    private static XDocument? Load(string path, out string? problem)
    {
        problem = null;
        if (!File.Exists(path))
            return new XDocument(new XDeclaration("1.0", "Windows-1252", null),
                new XElement("SimBase.Document", new XAttribute("Type", "SimConnect"), new XAttribute("version", "1,0"),
                    new XText("\r\n  "), new XElement("Descr", "Auto launch external applications on MSFS start"),
                    new XText("\r\n  "), new XElement("Filename", "exe.xml"),
                    new XText("\r\n  "), new XElement("Disabled", "False"),
                    new XText("\r\n  "), new XElement("Launch.ManualLoad", "False"),
                    new XText("\r\n")));
        try
        {
            var doc = XDocument.Load(path, LoadOptions.PreserveWhitespace);
            if (doc.Root is null || doc.Root.Name.LocalName != "SimBase.Document")
            {
                problem = "not changed: it is not an MSFS exe.xml (no SimBase.Document)";
                return null;
            }
            return doc;
        }
        catch (Exception ex) when (ex is XmlException or IOException or UnauthorizedAccessException)
        {
            problem = $"not changed: it cannot be read ({ex.Message})";
            return null;
        }
    }

    private static void Set(XElement entry, string name, string value)
    {
        var element = entry.Element(name);
        if (element is null)
        {
            if (entry.LastNode is XText closing) closing.AddBeforeSelf(new XText("\r\n    "), new XElement(name, value));
            else entry.Add(new XElement(name, value));
        }
        else element.Value = value;
    }

    private static void Save(XDocument doc, string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        if (File.Exists(path)) File.Copy(path, path + BackupSuffix, overwrite: true);
        var encodingName = doc.Declaration?.Encoding;
        Encoding encoding;
        try { encoding = string.IsNullOrEmpty(encodingName) ? Encoding.UTF8 : Encoding.GetEncoding(encodingName); }
        catch (ArgumentException) { encoding = Encoding.UTF8; }
        var temp = path + ".tmp";
        using (var text = new StreamWriter(temp, false, encoding))
        {
            // the declaration as MSFS writes it ("Windows-1252"), not as .NET would name the encoding
            if (doc.Declaration is { } declaration) text.Write(declaration + "\r\n");
            using var writer = XmlWriter.Create(text, new XmlWriterSettings { OmitXmlDeclaration = true, Indent = true });
            doc.Root!.WriteTo(writer);
        }
        File.Move(temp, path, overwrite: true);
    }

}
