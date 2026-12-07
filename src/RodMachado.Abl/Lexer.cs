using System.Globalization;
using System.Text;

namespace RodMachado.Abl;

public enum TokenKind { Identifier, Number, String, Symbol, End }

/// <summary>A token with its source position (file and line) for error messages.</summary>
public sealed record Token(TokenKind Kind, string Text, double Number, string File, int Line)
{
    public bool Is(string text) => Kind is TokenKind.Identifier or TokenKind.Symbol &&
                                   string.Equals(Text, text, StringComparison.OrdinalIgnoreCase);
    public override string ToString() => Kind == TokenKind.End ? "end of file" : $"'{Text}' ({File}:{Line})";
}

/// <summary>Resolves an #include path (as written in the script, FSX-root relative, extension optional).</summary>
public interface IIncludeResolver
{
    /// <summary>Returns the include's source text and a display name, or null when it does not exist.</summary>
    (string Text, string Name)? Resolve(string path);
}

/// <summary>Resolves includes under the FSX folder, ignoring case and adding ".abl" when missing.</summary>
public sealed class FolderIncludeResolver(string root) : IIncludeResolver
{
    public (string Text, string Name)? Resolve(string path)
    {
        foreach (var candidate in new[] { path, path + ".abl" })
            if (ResolveCaseInsensitive(root, candidate) is { } full)
                return (AblSource.ReadFile(full), candidate.Replace('\\', '/'));
        return null;
    }

    public static string? ResolveCaseInsensitive(string baseFolder, string relativePath)
    {
        var current = baseFolder;
        foreach (var part in relativePath.Split(['/', '\\'], StringSplitOptions.RemoveEmptyEntries))
        {
            var exact = Path.Combine(current, part);
            if (Directory.Exists(exact) || File.Exists(exact)) { current = exact; continue; }
            if (!Directory.Exists(current)) return null;
            var match = Directory.EnumerateFileSystemEntries(current)
                .FirstOrDefault(e => string.Equals(Path.GetFileName(e), part, StringComparison.OrdinalIgnoreCase));
            if (match is null) return null;
            current = match;
        }
        return File.Exists(current) ? current : null;
    }
}

/// <summary>
/// ABLScript tokenizer. Handles // and /* */ comments, "strings" with backslash escapes, numbers,
/// and the preprocessor: #include "file" is expanded in place (an optional ';' after it is dropped),
/// other directives (#debug_on, #print_on...) are ignored.
/// </summary>
public static class Lexer
{
    public static List<Token> Tokenize(string text, string file, IIncludeResolver? includes, int depth = 0)
    {
        if (depth > 16) throw new AblException($"#include nested too deeply in {file}");
        var tokens = new List<Token>();
        int i = 0, line = 1;
        while (i < text.Length)
        {
            var c = text[i];
            if (c == '\n') { line++; i++; continue; }
            if (char.IsWhiteSpace(c)) { i++; continue; }
            if (c == '/' && i + 1 < text.Length && text[i + 1] == '/')
            {
                while (i < text.Length && text[i] != '\n') i++;
                continue;
            }
            if (c == '/' && i + 1 < text.Length && text[i + 1] == '*')
            {
                i += 2;
                while (i < text.Length && !(text[i] == '*' && i + 1 < text.Length && text[i + 1] == '/'))
                {
                    if (text[i] == '\n') line++;
                    i++;
                }
                i += 2;
                continue;
            }
            if (c == '#')
            {
                var start = ++i;
                while (i < text.Length && (char.IsLetterOrDigit(text[i]) || text[i] == '_')) i++;
                var directive = text[start..i].ToLowerInvariant();
                if (directive == "include")
                {
                    while (i < text.Length && text[i] is ' ' or '\t') i++;
                    if (i >= text.Length || text[i] != '"') throw new AblException($"{file}:{line}: #include without a file name");
                    var end = text.IndexOf('"', i + 1);
                    var path = text[(i + 1)..end];
                    i = end + 1;
                    var resolved = includes?.Resolve(path) ?? throw new AblException($"{file}:{line}: #include \"{path}\" not found");
                    var inner = Tokenize(resolved.Text, resolved.Name, includes, depth + 1);
                    tokens.AddRange(inner);
                    // "#include "x.abl";" : the ';' belongs to the directive
                    var j = i;
                    while (j < text.Length && text[j] is ' ' or '\t') j++;
                    if (j < text.Length && text[j] == ';') i = j + 1;
                }
                else
                {
                    while (i < text.Length && text[i] != '\n') i++;
                }
                continue;
            }
            if (c == '"')
            {
                var sb = new StringBuilder();
                i++;
                while (i < text.Length && text[i] != '"')
                {
                    if (text[i] == '\\' && i + 1 < text.Length)
                    {
                        var e = text[i + 1];
                        sb.Append(e switch { 'n' => '\n', 't' => '\t', _ => e });
                        i += 2;
                        continue;
                    }
                    if (text[i] == '\n') line++;
                    sb.Append(text[i++]);
                }
                i++;
                tokens.Add(new Token(TokenKind.String, sb.ToString(), 0, file, line));
                continue;
            }
            if (char.IsDigit(c) || (c == '.' && i + 1 < text.Length && char.IsDigit(text[i + 1])))
            {
                var start = i;
                while (i < text.Length && (char.IsDigit(text[i]) || text[i] == '.')) i++;
                if (i < text.Length && text[i] is 'e' or 'E' && i + 1 < text.Length &&
                    (char.IsDigit(text[i + 1]) || (text[i + 1] is '-' or '+' && i + 2 < text.Length && char.IsDigit(text[i + 2]))))
                {
                    i += 2;
                    while (i < text.Length && char.IsDigit(text[i])) i++;
                }
                var s = text[start..i];
                tokens.Add(new Token(TokenKind.Number, s, double.Parse(s, CultureInfo.InvariantCulture), file, line));
                continue;
            }
            if (char.IsLetter(c) || c == '_')
            {
                var start = i;
                while (i < text.Length && (char.IsLetterOrDigit(text[i]) || text[i] == '_')) i++;
                tokens.Add(new Token(TokenKind.Identifier, text[start..i], 0, file, line));
                continue;
            }
            var two = i + 1 < text.Length ? text.Substring(i, 2) : "";
            if (two is "==" or "<>" or "!=" or "<=" or ">=")
            {
                tokens.Add(new Token(TokenKind.Symbol, two, 0, file, line));
                i += 2;
                continue;
            }
            if ("=<>+-*/()[],;:.".Contains(c))
            {
                tokens.Add(new Token(TokenKind.Symbol, c.ToString(), 0, file, line));
                i++;
                continue;
            }
            throw new AblException($"{file}:{line}: unexpected character '{c}'");
        }
        if (depth == 0) tokens.Add(new Token(TokenKind.End, "", 0, file, line));
        return tokens;
    }
}

public sealed class AblException(string message) : Exception(message);
