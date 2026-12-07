using System.Text;
using RodMachado.FsxAssets;

namespace RodMachado.FsxAssets.Tests;

/// <summary>FSX Learning (step 4): search in the Learning Center, the glossary with its letters, no frames.</summary>
public class FsWebSearchTests
{
    private static string Fixture()
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        var root = Path.Combine(Path.GetTempPath(), "rml-fsweb-" + Guid.NewGuid().ToString("N"));
        var lc = Path.Combine(root, "LearningCenter", "KeyConcepts");
        Directory.CreateDirectory(lc);
        Directory.CreateDirectory(Path.Combine(root, "Lessons", "Private"));
        var latin = Encoding.GetEncoding(1252);
        File.WriteAllText(Path.Combine(lc, "Stalls.htm"),
            "<html><head><meta http-equiv=\"Content-Type\" content=\"text/html; charset=iso-8859-1\"><title>Stalls and Spins</title></head>" +
            "<body><p>A stall happens when the wing exceeds its critical angle of attack. Recovery: lower the nose. Café au lait.</p></body></html>", latin);
        File.WriteAllText(Path.Combine(root, "LearningCenter", "Glossary_bottom.htm"),
            "<html><head><title>Glossary</title></head><body class=\"altcolor\"><a name=\"A\"></a>" +
            "<a name=\"abeam\"></a><p><strong>abeam</strong><br>At right angles to the aircraft.</p>" +
            "<a name=\"stall\"></a><p><strong>stall</strong><br>Loss of lift at the critical angle of attack.</p></body></html>", latin);
        File.WriteAllText(Path.Combine(root, "LearningCenter", "lc_index_KeyTopicsTabs.htm"), "<html><body>stall stall stall tabs</body></html>", latin);
        File.WriteAllText(Path.Combine(root, "LearningCenter", "Glossary.htm"),
            "<html><frameset rows=\"25,*\"><frame src=\"Glossary_top.htm\" name=\"GlossaryTop\"><frame src=\"Glossary_bottom.htm\" name=\"Glossarybottom\"></frameset></html>", latin);
        File.WriteAllText(Path.Combine(root, "Lessons", "Private", "PrivateLessons04.htm"),
            "<html><head><title>Untitled</title></head><body><span class=\"GSH1\">Steep Turns</span><p>Watch for the stall warning in a steep turn.</p></body></html>", latin);
        return root;
    }

    [Fact]
    public void FindsPagesAndGlossaryTermsWithEveryWord()
    {
        var root = Fixture();
        try
        {
            var search = new FsWebSearch(root);
            var hits = search.Find("STALL");
            Assert.Contains(hits, h => h.Title == "Glossary: stall" && h.Path == "LearningCenter/Glossary_bottom.htm#stall");
            Assert.Contains(hits, h => h.Title == "Stalls and Spins" && h.Snippet.Contains("critical angle"));
            Assert.Contains(hits, h => h.Title == "Steep Turns");                 // the heading when the title says nothing
            Assert.DoesNotContain(hits, h => h.Path.Contains("lc_index_"));      // navigation pieces are not articles
            Assert.DoesNotContain(hits, h => h.Path.EndsWith("Glossary.htm"));   // the frameset
            Assert.Equal("Glossary: stall", hits[0].Title);                      // the term itself first
            Assert.Single(search.Find("stall nose"));                            // every word
            Assert.Single(search.Find("cafe"));                                  // accents and the page's own charset
            Assert.Empty(search.Find("x"));
        }
        finally { Directory.Delete(root, true); }
    }

    [Fact]
    public void FramesetsLeadToTheirMainFrameAndTheGlossaryGetsItsLetters()
    {
        Assert.Equal("Glossary_bottom.htm", FsWebPages.MainFrame(
            "<frameset rows=\"25,*\"><frame src=\"Glossary_top.htm\" name=\"GlossaryTop\"><frame src=\"Glossary_bottom.htm\" name=\"Glossarybottom\"></frameset>"));
        Assert.Equal("../FSWeb/LearningCenter/ImportantSkills/UsingTheKeyboard.htm#Changing Key Assignments", FsWebPages.MainFrame(
            "<frameset rows=\"80,*\"><frame src=\"../FSWeb/LearningCenter/lc_index_nav.htm\" name=\"topFrame\">" +
            "<frame src=\"../FSWeb/LearningCenter/ImportantSkills/UsingTheKeyboard.htm#Changing Key Assignments\" name=\"mainFrame\"></frameset>"));
        Assert.Null(FsWebPages.MainFrame("<html><body>no frames</body></html>"));
        var glossary = FsWebPages.WithGlossaryLetters("<html><body class=\"altcolor\"><p>terms</p></body></html>");
        Assert.Contains("<body class=\"altcolor\"><div class=\"rml-letters\"", glossary);
        Assert.Contains("<a href=\"#Z\" class=\"Glossary\">Z</a>", glossary);
    }
}
