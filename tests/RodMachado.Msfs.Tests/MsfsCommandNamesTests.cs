using System.Globalization;
using RodMachado.Msfs;

namespace RodMachado.Msfs.Tests;

public class MsfsCommandNamesTests
{
    [Fact]
    public void ReadsTheControlNamesOfALocPak()
    {
        var names = MsfsCommandNames.Read("""
            {
                "LocalisationPackage": {
                    "Language": "it-IT",
                    "Strings": {
                        "INPUT.KEY_FLAPS_INCR": "AUMENTA IPERSOSTENTATORI",
                        "INPUT.KEY_FLAPS_INCR_DESC": "Aumenta gli ipersostentatori di un livello.",
                        "SPEAKER.NARRATOR": "Narratore"
                    }
                }
            }
            """);
        Assert.Equal("AUMENTA IPERSOSTENTATORI", names["INPUT.KEY_FLAPS_INCR"]);
        Assert.Single(names);
    }

    [Fact]
    public void PicksTheLanguageOfWindowsThenTheSameLanguageThenEnglish()
    {
        var folder = Directory.CreateTempSubdirectory().FullName;
        try
        {
            foreach (var name in new[] { "en-US", "es-MX", "it-IT" }) File.WriteAllText(Path.Combine(folder, name + ".locPak"), "{}");
            string? Pick(string culture) => Path.GetFileNameWithoutExtension(MsfsCommandNames.PickFile(folder, new CultureInfo(culture)));
            Assert.Equal("it-IT", Pick("it-IT"));
            Assert.Equal("es-MX", Pick("es-ES"));
            Assert.Equal("en-US", Pick("de-DE"));
        }
        finally { Directory.Delete(folder, true); }
    }
}
