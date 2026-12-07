using System.Net;
using System.Text;
using System.Text.RegularExpressions;

namespace RodMachado.FsxAssets.Activities;

/// <summary>
/// Turns an FSX lesson briefing page (FSWeb\Lessons\...\briefing*.htm) into the simple
/// HTML accepted by an MSFS activity briefing: headings, paragraphs and bullet lines only.
/// </summary>
public static partial class BriefingConverter
{
    public sealed record Briefing(string Title, string Html, string Summary);

    public static Briefing Convert(string pageHtml)
    {
        var title = string.Join(" ", LessonHeadRegex().Matches(pageHtml).Select(m => Clean(m.Groups[1].Value)));

        var body = BodyCopy(pageHtml) ?? pageHtml;
        body = Regex.Replace(body, @"<div\s+class=""LessonSubHead""\s*>(.*?)</div>", "<h2>$1</h2>",
                             RegexOptions.Singleline | RegexOptions.IgnoreCase);
        body = Regex.Replace(body, @"<p\s+class=""SubHead""\s*>(.*?)</p>", "<h2>$1</h2>",
                             RegexOptions.Singleline | RegexOptions.IgnoreCase);
        body = Regex.Replace(body, @"<a\b[^>]*>(.*?)</a>", "$1", RegexOptions.Singleline | RegexOptions.IgnoreCase);
        body = Regex.Replace(body, @"<img\b[^>]*>", "", RegexOptions.IgnoreCase);
        // Keep only simple tags, without attributes.
        body = Regex.Replace(body, @"<(/?)(\w+)[^>]*>", tag =>
        {
            var name = tag.Groups[2].Value.ToLowerInvariant();
            return name is "p" or "h2" or "ul" or "ol" or "li" or "b" or "i" or "br" ? $"<{tag.Groups[1].Value}{name}>" : "";
        });
        body = Regex.Replace(body, @"\s+", " ").Replace("> <", "><").Trim();

        var firstParagraph = Regex.Match(body, "<p>(.*?)</p>");
        var summary = firstParagraph.Success ? Clean(firstParagraph.Groups[1].Value) : title;
        return new Briefing(title, Layout(body), summary);
    }

    /// <summary>
    /// The blocks laid out as the MSFS briefing panel shows them (8/12): it does not break the line after a heading or
    /// around a list, so the text ran into the headings ("REQUIRED KNOWLEDGE/SKILLSReading..."). As in the Navigraph
    /// Academy briefings: a heading is followed by &lt;br /&gt;, the block before a heading ends with &lt;br /&gt;, a
    /// list item is a paragraph starting with "• " (or "1. "), loose text is a paragraph, blocks are separated by a blank line.
    /// </summary>
    private static string Layout(string body)
    {
        var blocks = new List<(bool Heading, string Html)>();
        void Loose(string text)
        {
            if (text.Trim().Length > 0) blocks.Add((false, $"<p>{text.Trim()}</p>"));
        }
        var at = 0;
        foreach (Match block in BlockRegex().Matches(body))
        {
            Loose(body[at..block.Index]);
            at = block.Index + block.Length;
            var tag = block.Groups[1].Value;
            var inner = block.Groups[2].Value.Trim();
            if (tag == "h2") blocks.Add((true, $"<h2>{inner}</h2><br />"));
            else if (tag == "p") { if (inner.Length > 0) blocks.Add((false, $"<p>{inner}</p>")); }
            else
            {
                var number = 0;
                foreach (Match item in ItemRegex().Matches(inner))
                {
                    var text = item.Groups[1].Value.Trim();
                    if (text.Length == 0) continue;
                    number++;
                    blocks.Add((false, $"<p>{(tag == "ol" ? number + "." : "\u2022")} {text}</p>"));
                }
            }
        }
        Loose(body[at..]);

        var html = new StringBuilder();
        for (var i = 0; i < blocks.Count; i++)
        {
            if (i > 0) html.Append("\r\n\r\n");
            html.Append(blocks[i].Html);
            if (!blocks[i].Heading && i + 1 < blocks.Count && blocks[i + 1].Heading) html.Append("<br />");
        }
        return html.ToString();
    }

    [GeneratedRegex(@"<(p|h2|ul|ol)>(.*?)</\1>", RegexOptions.Singleline)]
    private static partial Regex BlockRegex();

    [GeneratedRegex(@"<li>(.*?)</li>", RegexOptions.Singleline)]
    private static partial Regex ItemRegex();

    /// <summary>
    /// The length of the lesson in minutes, from its briefing page: the first number of the paragraph after the first
    /// heading (class "SubHead"), whatever the language ("About 20 minutes", "Circa 20 minuti", "30 minuti"; 25 of 25
    /// pages checked on the Italian DVD and English Steam, note-fasi-finali.md §1). Null when the page has none.
    /// </summary>
    public static int? DurationMinutes(string pageHtml)
    {
        var head = Regex.Match(pageHtml, @"<(p|div)\b[^>]*class=""[^""]*SubHead[^""]*""[^>]*>.*?</\1>", RegexOptions.Singleline | RegexOptions.IgnoreCase);
        if (!head.Success) return null;
        var next = Regex.Match(pageHtml[(head.Index + head.Length)..], @"<p\b[^>]*>(.*?)</p>", RegexOptions.Singleline | RegexOptions.IgnoreCase);
        if (!next.Success) return null;
        var number = Regex.Match(Clean(next.Groups[1].Value), @"\d+");
        return number.Success && int.TryParse(number.Value, out var minutes) && minutes > 0 ? minutes : null;
    }

    private static string Clean(string html) =>
        WebUtility.HtmlDecode(Regex.Replace(Regex.Replace(html, "<[^>]+>", ""), @"\s+", " ")).Trim();

    [GeneratedRegex(@"<span\s+class=""LessonHead[12]""\s*>(.*?)</span>", RegexOptions.Singleline | RegexOptions.IgnoreCase)]
    private static partial Regex LessonHeadRegex();

    /// <summary>The content of the article-bodycopy div, nested divs included (Rod's articles have the sub-headings
    /// in divs: the first &lt;/div&gt; is not the end of the article).</summary>
    private static string? BodyCopy(string pageHtml)
    {
        var start = BodyCopyStartRegex().Match(pageHtml);
        if (!start.Success) return null;
        var depth = 1;
        foreach (Match tag in DivTagRegex().Matches(pageHtml, start.Index + start.Length))
        {
            depth += tag.Groups[1].Value.Length == 0 ? 1 : -1;
            if (depth == 0) return pageHtml[(start.Index + start.Length)..tag.Index];
        }
        return pageHtml[(start.Index + start.Length)..];
    }

    [GeneratedRegex(@"<div\s+class=""article-bodycopy""\s*>", RegexOptions.IgnoreCase)]
    private static partial Regex BodyCopyStartRegex();

    [GeneratedRegex(@"<(/?)div\b[^>]*>", RegexOptions.IgnoreCase)]
    private static partial Regex DivTagRegex();
}
