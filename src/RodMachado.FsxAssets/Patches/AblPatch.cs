using System.Text.RegularExpressions;

namespace RodMachado.FsxAssets.Patches;

/// <summary>
/// A targeted fix for a known bug in an original FSX lesson script, applied by the
/// installer while porting. Each edit matches a small regular expression; if any edit
/// no longer matches (different FSX build, already-edited file) the patch is skipped
/// as a whole and reported, so a file is never left half-patched.
/// </summary>
public sealed record AblPatch(string Id, string File, string Description, string Source, IReadOnlyList<AblEdit> Edits)
{
    /// <summary>Applies the patch. Returns the patched text, or null if the file does not match.</summary>
    public string? TryApply(string text)
    {
        foreach (var edit in Edits)
        {
            var regex = new Regex(edit.Pattern, RegexOptions.CultureInvariant);
            if (regex.Matches(text).Count != 1) return null;
            text = regex.Replace(text, edit.Replacement, 1);
        }
        return text;
    }
}

/// <param name="Pattern">Regular expression that must match exactly once in the file.</param>
/// <param name="Replacement">Replacement text ($1 etc. allowed).</param>
public sealed record AblEdit(string Pattern, string Replacement);

/// <summary>Outcome of patching one lesson file.</summary>
public sealed record AblPatchResult(AblPatch Patch, bool Applied);

public static class AblPatcher
{
    /// <summary>Applies every known patch that targets <paramref name="relativeFile"/> (e.g. "priv/lesson 5.abl").</summary>
    public static (string Text, IReadOnlyList<AblPatchResult> Results) Apply(string relativeFile, string text)
    {
        var results = new List<AblPatchResult>();
        foreach (var patch in KnownPatches.All.Where(p => p.File.Equals(relativeFile.Replace('\\', '/'), StringComparison.OrdinalIgnoreCase)))
        {
            var patched = patch.TryApply(text);
            results.Add(new AblPatchResult(patch, patched is not null));
            if (patched is not null) text = patched;
        }
        return (text, results);
    }
}
