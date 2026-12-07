using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace RodMachado.FsxAssets.Activities;

/// <summary>
/// Writes an MSFS localization package (&lt;lang&gt;.locPak, plain JSON) at the package root.
/// Activity .FLT files reference its strings as "@package,TT:KEY".
/// </summary>
public sealed class LocPakWriter(string language = "en-US")
{
    private readonly JsonObject _strings = new();

    public void Add(string key, string value) => _strings[key] = value;

    public void Save(string packageFolder) => Save(packageFolder, language);

    /// <summary>Writes the same strings as &lt;language&gt;.locPak (the FSX lessons are monolingual).</summary>
    public void Save(string packageFolder, string language)
    {
        var root = new JsonObject
        {
            ["LocalisationPackage"] = new JsonObject
            {
                ["Language"] = language,
                ["Strings"] = _strings.DeepClone(), // a node can have one parent: one copy per language
            },
        };
        File.WriteAllText(Path.Combine(packageFolder, $"{language}.locPak"),
            root.ToJsonString(new JsonSerializerOptions { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping }));
    }
}
