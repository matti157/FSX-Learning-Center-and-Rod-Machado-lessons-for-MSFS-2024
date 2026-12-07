using System.Text.Json;
using System.Text.Json.Nodes;

namespace RodMachado.FsxAssets;

/// <summary>
/// Writes an MSFS Community package folder: copies files into it and generates
/// layout.json (list of files) and manifest.json (package metadata).
/// </summary>
public sealed class CommunityPackageWriter(string packageFolder)
{
    public const string PackageFolderName = RodMachado.Lessons.ModInfo.Id + "_by_matti157";
    /// <summary>The package folder before the new name (7/12): the installer removes it.</summary>
    public const string LegacyPackageFolderName = RodMachado.Lessons.ModInfo.LegacyId + "_by_matti157";

    private static readonly JsonSerializerOptions Indented = new() { WriteIndented = true };

    public string PackageFolder { get; } = Path.GetFullPath(packageFolder);

    /// <summary>
    /// Deletes a previous installation of this package so every run starts clean.
    /// Refuses to delete a folder that was not written by this tool (manifest creator other than matti157).
    /// </summary>
    public void RemovePrevious()
    {
        if (!Directory.Exists(PackageFolder)) return;

        var manifest = Path.Combine(PackageFolder, "manifest.json");
        if (File.Exists(manifest))
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(manifest));
            var creator = doc.RootElement.TryGetProperty("creator", out var c) ? c.GetString() : null;
            if (creator != "matti157")
                throw new InvalidOperationException($"'{PackageFolder}' was not created by this installer (creator '{creator}'). Not deleting it.");
        }
        else if (Directory.EnumerateFileSystemEntries(PackageFolder).Any())
        {
            throw new InvalidOperationException($"'{PackageFolder}' exists without a manifest.json. Not deleting it.");
        }

        Folders.Delete(PackageFolder);
    }

    /// <summary>Copies a file into the package (relative path uses '/' or '\').</summary>
    public void AddFile(string sourcePath, string relativePath)
    {
        var target = Path.Combine(PackageFolder, relativePath.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        if (File.Exists(target)) File.SetAttributes(target, FileAttributes.Normal);
        File.Copy(sourcePath, target, overwrite: true);
        File.SetAttributes(target, FileAttributes.Normal);   // files taken from a disc can be read-only
    }

    /// <summary>Writes a text file into the package (UTF-8, no BOM).</summary>
    public void AddText(string relativePath, string content)
    {
        var target = Path.Combine(PackageFolder, relativePath.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        File.WriteAllText(target, content, new System.Text.UTF8Encoding(false));
    }

    /// <summary>Generates layout.json and manifest.json for everything currently in the package folder.</summary>
    public void WriteMetadata(string title, string version)
    {
        var files = Directory.EnumerateFiles(PackageFolder, "*", SearchOption.AllDirectories)
            .Select(path => new FileInfo(path))
            .Where(file => file.Name is not ("layout.json" or "manifest.json"))
            .OrderBy(file => file.FullName, StringComparer.Ordinal)
            .ToList();

        var content = new JsonArray(files.Select(file => (JsonNode)new JsonObject
        {
            ["path"] = Path.GetRelativePath(PackageFolder, file.FullName).Replace('\\', '/'),
            ["size"] = file.Length,
            ["date"] = file.LastWriteTimeUtc.ToFileTimeUtc(),
        }).ToArray());
        File.WriteAllText(Path.Combine(PackageFolder, "layout.json"),
            new JsonObject { ["content"] = content }.ToJsonString(Indented));

        var totalSize = files.Sum(file => file.Length);
        var manifest = new JsonObject
        {
            ["dependencies"] = new JsonArray(),
            ["content_type"] = "MISC",
            ["title"] = title,
            ["manufacturer"] = "",
            ["creator"] = "matti157",
            ["package_version"] = version,
            ["minimum_game_version"] = "1.0.0",
            ["release_notes"] = new JsonObject
            {
                ["neutral"] = new JsonObject { ["LastUpdate"] = "", ["OlderHistory"] = "" },
            },
            ["total_package_size"] = totalSize.ToString("D20"),
        };
        File.WriteAllText(Path.Combine(PackageFolder, "manifest.json"), manifest.ToJsonString(Indented));
    }
}
