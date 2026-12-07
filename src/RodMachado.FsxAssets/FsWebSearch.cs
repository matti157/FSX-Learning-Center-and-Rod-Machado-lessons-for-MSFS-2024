using System.Globalization;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;

namespace RodMachado.FsxAssets;

/// <summary>
/// Search in the FSX Learning Center (step 4, 7/12): every page of FSWeb\LearningCenter, FSWeb\Lessons (Rod's
/// articles and briefings) and FSWeb\GettingStarted in the local copy, and every term of the FSX glossary as an entry of
/// its own. The pages are read once, as plain text, the first time someone searches; a hit needs every word of the query,
/// without regard to case or accents, and comes with the words around the first one.
/// </summary>
public sealed class FsWebSearch(string fsWebRoot)
{
    public sealed record Page(string Path, string Title, string Text, bool Glossary);
    public sealed record Hit(string Path, string Title, string Snippet, int Score);

    private static readonly string[] Folders = ["LearningCenter", "Lessons", "GettingStarted"];
    private List<Page>? _pages;
    private readonly object _gate = new();

    static FsWebSearch() => Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

    public IReadOnlyList<Page> Pages
    {
        get { lock (_gate) return _pages ??= Load(); }
    }

    /// <summary>The pages with every word of <paramref name="query"/>, best first (title hits count more).</summary>
    public IReadOnlyList<Hit> Find(string query, int max = 60)
    {
        var words = Fold(query).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Where(w => w.Length >= 2).Distinct().ToList();
        if (words.Count == 0) return [];
        var hits = new List<Hit>();
        foreach (var page in Pages)
        {
            var text = Fold(page.Text);
            var title = Fold(page.Title);
            var score = 0;
            var all = true;
            foreach (var w in words)
            {
                var inText = Count(text, w);
                var inTitle = Count(title, w);
                if (inText + inTitle == 0) { all = false; break; }
                score += inText + 20 * inTitle;
            }
            if (!all) continue;
            if (page.Glossary && words.All(w => title.Contains(w))) score += 30;
            hits.Add(new Hit(page.Path, page.Title, Snippet(page.Text, text, words[0]), score));
        }
        return hits.OrderByDescending(h => h.Score).ThenBy(h => h.Title, StringComparer.OrdinalIgnoreCase).Take(max).ToList();
    }

    private List<Page> Load()
    {
        var pages = new List<Page>();
        if (!Directory.Exists(fsWebRoot)) return pages;
        foreach (var name in Folders)
        {
            var folder = FsxInstallation.ResolveFolderCaseInsensitive(fsWebRoot, name);
            if (folder is null) continue;
            foreach (var file in Directory.EnumerateFiles(folder, "*.htm*", SearchOption.AllDirectories).OrderBy(f => f, StringComparer.OrdinalIgnoreCase))
            {
                var html = ReadHtml(file);
                var relative = Path.GetRelativePath(fsWebRoot, file).Replace('\\', '/');
                var fileName = Path.GetFileName(file);
                if (Regex.IsMatch(html, @"<frameset", RegexOptions.IgnoreCase)) continue;
                // the navigation pieces of the Learning Center (tabs, top bar, letters of the glossary) are not articles
                if (fileName.StartsWith("lc_index_", StringComparison.OrdinalIgnoreCase)
                    || fileName.Equals("Glossary_top.htm", StringComparison.OrdinalIgnoreCase)) continue;
                if (fileName.Equals("Glossary_bottom.htm", StringComparison.OrdinalIgnoreCase))
                {
                    pages.AddRange(GlossaryTerms(html, relative));
                    continue;
                }
                var text = Text(html);
                if (text.Length < 40) continue;
                var title = Title(html, fileName);
                // Rod's articles say "Lesson 3: VOR Navigation": the level from their folder (Lessons\Private\...)
                var parts = relative.Split('/');
                if (parts.Length == 3 && parts[0].Equals("Lessons", StringComparison.OrdinalIgnoreCase) && title.StartsWith("Lesson", StringComparison.OrdinalIgnoreCase))
                    title = Level(parts[1]) + " " + title + (fileName.StartsWith("briefing", StringComparison.OrdinalIgnoreCase) ? " (briefing)" : "");
                pages.Add(new Page(relative, title, text, false));
            }
        }
        return pages;
    }

    /// <summary>The terms of Glossary_bottom.htm: &lt;a name="term"&gt; then &lt;p&gt;&lt;strong&gt;term&lt;/strong&gt;&lt;br&gt;definition&lt;/p&gt;.</summary>
    public static IEnumerable<Page> GlossaryTerms(string html, string relative)
    {
        foreach (Match m in Regex.Matches(html, @"<a\s+name\s*=\s*""([^""]+)""\s*>\s*</a>\s*<p>\s*<strong>(.*?)</strong>(.*?)</p>",
                     RegexOptions.IgnoreCase | RegexOptions.Singleline))
        {
            var term = Text(m.Groups[2].Value);
            var definition = Text(m.Groups[3].Value);
            if (term.Length == 0) continue;
            yield return new Page(relative + "#" + Uri.EscapeDataString(m.Groups[1].Value), "Glossary: " + term, term + " " + definition, true);
        }
    }

    /// <summary>An FSX page with its own charset (iso-8859-1 in the meta of the FSX pages; windows-1252 when none).</summary>
    public static string ReadHtml(string file)
    {
        var bytes = File.ReadAllBytes(file);
        var head = Encoding.ASCII.GetString(bytes, 0, Math.Min(bytes.Length, 2048));
        var m = Regex.Match(head, @"charset\s*=\s*[""']?([A-Za-z0-9_-]+)", RegexOptions.IgnoreCase);
        Encoding encoding;
        try { encoding = m.Success ? Encoding.GetEncoding(m.Groups[1].Value) : Encoding.GetEncoding(1252); }
        catch (ArgumentException) { encoding = Encoding.GetEncoding(1252); }
        if (encoding.CodePage == 28591) encoding = Encoding.GetEncoding(1252);   // iso-8859-1 pages written on Windows
        return encoding.GetString(bytes);
    }

    /// <summary>The visible text of a page: no scripts, styles, comments or tags, entities decoded, one space between words.</summary>
    public static string Text(string html)
    {
        var s = Regex.Replace(html, @"<(script|style)\b.*?</\1\s*>", " ", RegexOptions.IgnoreCase | RegexOptions.Singleline);
        s = Regex.Replace(s, @"<!--.*?-->", " ", RegexOptions.Singleline);
        s = Regex.Replace(s, @"<head\b.*?</head\s*>", " ", RegexOptions.IgnoreCase | RegexOptions.Singleline);
        s = Regex.Replace(s, @"<[^>]*>", " ");
        s = WebUtility.HtmlDecode(s);
        return Regex.Replace(s, @"\s+", " ").Trim();
    }

    private static string Title(string html, string fileName)
    {
        var t = Regex.Match(html, @"<title>(.*?)</title>", RegexOptions.IgnoreCase | RegexOptions.Singleline);
        var title = t.Success ? Text(t.Groups[1].Value) : "";
        // Rod's articles: "Lesson 1:" "Stalls" in the title cell, the level from the folder ("Private Pilot Lesson 1: Stalls")
        var lesson = Regex.Match(html, @"class\s*=\s*""?LessonHead1""?[^>]*>(.*?)</span>\s*<span[^>]*class\s*=\s*""?LessonHead2""?[^>]*>(.*?)</span>",
            RegexOptions.IgnoreCase | RegexOptions.Singleline);
        if (lesson.Success) return (Text(lesson.Groups[1].Value) + " " + Text(lesson.Groups[2].Value)).Trim();
        if (title.Length == 0 || title.Equals("Untitled", StringComparison.OrdinalIgnoreCase) || title.Equals("Learning Center", StringComparison.OrdinalIgnoreCase)
            || title.Equals("Flying Lessons", StringComparison.OrdinalIgnoreCase))
        {
            // the heading of the article (FSX: span class="GSH1" or "ArticleTitle", or an h1)
            var h = Regex.Match(html, @"<(?:h1|h2)[^>]*>(.*?)</(?:h1|h2)>|class\s*=\s*""?(?:GSH1|ArticleTitle|articleTitle)""?[^>]*>(.*?)</",
                RegexOptions.IgnoreCase | RegexOptions.Singleline);
            if (h.Success) title = Text(h.Groups[1].Success && h.Groups[1].Value.Length > 0 ? h.Groups[1].Value : h.Groups[2].Value);
        }
        return title.Length > 0 ? title : Path.GetFileNameWithoutExtension(fileName);
    }

    private static string Level(string folder) => folder.ToLowerInvariant() switch
    {
        "student" => "Student Pilot",
        "private" => "Private Pilot",
        "instrument" => "Instrument Rating",
        "commercial" => "Commercial Pilot",
        "atp" => "Airline Transport Pilot",
        _ => folder,
    };

    /// <summary>Lower case without accents: "Élévation" and "elevation" match.</summary>
    public static string Fold(string s)
    {
        var d = s.ToLowerInvariant().Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder(d.Length);
        foreach (var c in d)
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark) sb.Append(c);
        return sb.ToString().Normalize(NormalizationForm.FormC);
    }

    // a word of the query matches a word of the page, or the same word with an ending ("stall": stalls, stalled, stalling;
    // "vor": VORs, but not vortices)
    private static readonly string[] Endings = ["", "s", "es", "ed", "ing", "'s", "\u2019s"];

    private static int Count(string text, string word)
    {
        var n = 0;
        for (var i = text.IndexOf(word, StringComparison.Ordinal); i >= 0; i = text.IndexOf(word, i + 1, StringComparison.Ordinal))
        {
            if (i > 0 && char.IsLetterOrDigit(text[i - 1])) continue;
            var end = i + word.Length;
            while (end < text.Length && (char.IsLetterOrDigit(text[end]) || text[end] is '\'' or '\u2019')) end++;
            if (Array.IndexOf(Endings, text[(i + word.Length)..end]) >= 0) n++;
        }
        return n;
    }

    // folding keeps the length of the Latin pages (one letter, one letter), so the place found in the folded text is the
    // place in the original
    private static string Snippet(string original, string folded, string word)
    {
        var m = Regex.Match(folded, @"(?<![\p{L}\p{N}])" + Regex.Escape(word));
        var i = m.Success ? m.Index : 0;
        if (folded.Length != original.Length) return original.Length <= 180 ? original : original[..180] + " ...";
        var start = Math.Max(0, i - 80);
        var end = Math.Min(original.Length, i + word.Length + 100);
        if (start > 0) { var sp = original.IndexOf(' ', start); if (sp > 0 && sp < i) start = sp + 1; }
        if (end < original.Length) { var sp = original.LastIndexOf(' ', end); if (sp > i + word.Length) end = sp; }
        return (start > 0 ? "... " : "") + original[start..end] + (end < original.Length ? " ..." : "");
    }
}
