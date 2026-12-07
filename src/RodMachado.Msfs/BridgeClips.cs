using System.Reflection;

namespace RodMachado.Msfs;

/// <summary>
/// Rod's FSX voice clips known to the mission bridge (msfs/bridge/clips.txt, embedded).
/// Index (line number, from 1) = value written to L:RML_SAY. Names are case-insensitive and may omit ".wav".
/// </summary>
public static class BridgeClips
{
    public static readonly IReadOnlyList<string> All = Load();

    private static readonly Dictionary<string, int> Index = All
        .Select((name, i) => (Key: Path.GetFileNameWithoutExtension(name), Value: i + 1))
        .ToDictionary(e => e.Key, e => e.Value, StringComparer.OrdinalIgnoreCase);

    public static int? Find(string clip)
    {
        var key = Path.GetFileNameWithoutExtension(clip.Trim());
        return Index.TryGetValue(key, out var index) ? index : null;
    }

    private static List<string> Load()
    {
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("Bridge.clips.txt")
            ?? throw new InvalidOperationException("Embedded clips.txt missing.");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd().Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();
    }
}
