using System.Text.RegularExpressions;

namespace RodMachado.FsxAssets;

/// <summary>The FSX Learning Center pages as the panel shows them (step 4): no frames, the glossary with its letters.</summary>
public static class FsWebPages
{
    /// <summary>
    /// The page a frameset shows as its content (the frame named mainFrame or content, else the last one), or null when the
    /// page is not a frameset. Glossary.htm: its letters on top, the terms below, so the terms.
    /// </summary>
    public static string? MainFrame(string html)
    {
        if (!Regex.IsMatch(html, @"<frameset", RegexOptions.IgnoreCase)) return null;
        var frames = Regex.Matches(html, @"<frame\b[^>]*>", RegexOptions.IgnoreCase).Select(m => m.Value).ToList();
        string? Src(string tag) => Regex.Match(tag, @"\bsrc\s*=\s*""([^""]*)""", RegexOptions.IgnoreCase) is { Success: true } m ? m.Groups[1].Value : null;
        var main = frames.FirstOrDefault(f => Regex.IsMatch(f, @"\bname\s*=\s*""(mainFrame|content\w*|Glossarybottom)""", RegexOptions.IgnoreCase))
                   ?? frames.LastOrDefault();
        return main is null ? null : Src(main);
    }

    /// <summary>Glossary_bottom.htm with the A-Z letters of Glossary_top.htm on top (links to the anchors of the page).</summary>
    public static string WithGlossaryLetters(string html)
    {
        var letters = string.Join(" ", Enumerable.Range('A', 26).Select(c => $"<a href=\"#{(char)c}\" class=\"Glossary\">{(char)c}</a>"));
        var bar = $"<div class=\"rml-letters\" style=\"text-align:center;padding:4px 0 6px\">{letters}</div>";
        var body = Regex.Match(html, @"<body[^>]*>", RegexOptions.IgnoreCase);
        return body.Success ? html.Insert(body.Index + body.Length, bar) : bar + html;
    }
}
