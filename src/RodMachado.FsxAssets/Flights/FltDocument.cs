using System.Text;
using RodMachado.Abl;

namespace RodMachado.FsxAssets.Flights;

/// <summary>
/// An FSX / MSFS flight file (.FLT): INI-like sections of key=value lines.
/// Keeps section and line order (and duplicate keys, which MSFS writes) so a
/// template can be edited without disturbing what we do not touch.
/// Files are Windows-1252 encoded (latitude/longitude use the degree sign 0xB0).
/// </summary>
public sealed class FltDocument
{
    private readonly List<FltSection> _sections = [];

    public IReadOnlyList<FltSection> Sections => _sections;

    public static FltDocument Load(string path) => Parse(AblSource.ReadFile(path));

    public static FltDocument Parse(string text)
    {
        var doc = new FltDocument();
        FltSection? current = null;
        foreach (var rawLine in text.Replace("\r\n", "\n").Split('\n'))
        {
            var line = rawLine.TrimEnd();
            if (line.StartsWith('[') && line.EndsWith(']'))
            {
                current = new FltSection(line[1..^1]);
                doc._sections.Add(current);
            }
            else if (current is not null && line.Length > 0)
            {
                current.Lines.Add(line);
            }
        }
        return doc;
    }

    public FltSection? Section(string name) =>
        _sections.FirstOrDefault(s => s.Name.Equals(name, StringComparison.OrdinalIgnoreCase));

    public FltSection GetOrAddSection(string name, string? after = null)
    {
        var section = Section(name);
        if (section is not null) return section;
        section = new FltSection(name);
        var anchor = after is null ? -1 : _sections.FindIndex(s => s.Name.Equals(after, StringComparison.OrdinalIgnoreCase));
        if (anchor >= 0) _sections.Insert(anchor + 1, section); else _sections.Add(section);
        return section;
    }

    public void RemoveSection(string name) =>
        _sections.RemoveAll(s => s.Name.Equals(name, StringComparison.OrdinalIgnoreCase));

    public string? Get(string section, string key) => Section(section)?.Get(key);

    public void Set(string section, string key, string value) => GetOrAddSection(section).Set(key, value);

    public override string ToString()
    {
        var sb = new StringBuilder();
        foreach (var section in _sections)
        {
            sb.Append('[').Append(section.Name).Append("]\r\n");
            foreach (var line in section.Lines) sb.Append(line).Append("\r\n");
            sb.Append("\r\n");
        }
        return sb.ToString();
    }

    public void Save(string path) => File.WriteAllText(path, ToString(), AblSource.FsxEncoding);
}

public sealed class FltSection(string name)
{
    public string Name { get; } = name;
    public List<string> Lines { get; } = [];

    private int IndexOf(string key) => Lines.FindIndex(l =>
    {
        var eq = l.IndexOf('=');
        return eq > 0 && l[..eq].Trim().Equals(key, StringComparison.OrdinalIgnoreCase);
    });

    public string? Get(string key)
    {
        var i = IndexOf(key);
        return i < 0 ? null : Lines[i][(Lines[i].IndexOf('=') + 1)..].Trim();
    }

    public bool Has(string key) => IndexOf(key) >= 0;

    /// <summary>Replaces the first occurrence of <paramref name="key"/>, or appends it.</summary>
    public void Set(string key, string value)
    {
        var i = IndexOf(key);
        if (i >= 0) Lines[i] = $"{key}={value}"; else Lines.Add($"{key}={value}");
    }

    /// <summary>Replaces every occurrence of <paramref name="key"/> (MSFS repeats some LocalVars); appends it if missing.</summary>
    public void SetAll(string key, string value)
    {
        var found = false;
        for (var i = 0; i < Lines.Count; i++)
        {
            var eq = Lines[i].IndexOf('=');
            if (eq <= 0 || !Lines[i][..eq].Trim().Equals(key, StringComparison.OrdinalIgnoreCase)) continue;
            Lines[i] = $"{key}={value}";
            found = true;
        }
        if (!found) Lines.Add($"{key}={value}");
    }

    public void Remove(string key) => Lines.RemoveAll(l =>
    {
        var eq = l.IndexOf('=');
        return eq > 0 && l[..eq].Trim().Equals(key, StringComparison.OrdinalIgnoreCase);
    });

    /// <summary>Copies a key from another section only when both have it (keeps the template's key set).</summary>
    public void CopyFrom(FltSection? source, string key, Func<string, string>? convert = null)
    {
        var value = source?.Get(key);
        if (value is not null && Has(key)) Set(key, convert is null ? value : convert(value));
    }
}
