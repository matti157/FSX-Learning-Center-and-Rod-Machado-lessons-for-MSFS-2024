using System.Text;

namespace RodMachado.Abl;

/// <summary>
/// Loads ABLScript source files as shipped with FSX.
/// The original files are Windows-1252 encoded with CRLF line endings
/// (some lesson comments contain typographic quotes, e.g. "we’re").
/// </summary>
public static class AblSource
{
    static AblSource() => Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

    /// <summary>The code page used by FSX for .abl and .msg files.</summary>
    public static Encoding FsxEncoding => Encoding.GetEncoding(1252);

    /// <summary>Reads a file and returns its text with normalized (LF) line endings.</summary>
    public static string ReadFile(string path) => Normalize(File.ReadAllText(path, FsxEncoding));

    /// <summary>Decodes raw bytes from an FSX file and normalizes line endings.</summary>
    public static string Decode(ReadOnlySpan<byte> bytes) => Normalize(FsxEncoding.GetString(bytes));

    private static string Normalize(string text) => text.Replace("\r\n", "\n").Replace('\r', '\n');
}
