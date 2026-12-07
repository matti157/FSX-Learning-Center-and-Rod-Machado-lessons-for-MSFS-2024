using System.Text;
using System.Xml.Linq;
using RodMachado.Msfs;

namespace RodMachado.Msfs.Tests;

/// <summary>The instructor in exe.xml (step 2, 7/12): only our entry changes, the rest of the file stays.</summary>
public class ExeXmlTests
{
    private const string Other = """
        <?xml version="1.0" encoding="Windows-1252"?>
        <SimBase.Document Type="SimConnect" version="1,0">
          <Descr>Auto launch external applications on MSFS start</Descr>
          <Filename>exe.xml</Filename>
          <Disabled>False</Disabled>
          <Launch.ManualLoad>False</Launch.ManualLoad>
          <Launch.Addon>
            <Name>Altro add-on è</Name>
            <Disabled>False</Disabled>
            <Path>C:\Tools\Other.exe</Path>
          </Launch.Addon>
        </SimBase.Document>
        """;

    [Fact]
    public void OurEntryIsAddedUpdatedAndRemovedAndTheOtherAddOnsStay()
    {
        var folder = Path.Combine(Path.GetTempPath(), "rml-exexml-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        var path = Path.Combine(folder, "exe.xml");
        try
        {
            Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
            File.WriteAllText(path, Other, Encoding.GetEncoding(1252));
            Assert.Equal(false, ExeXml.IsRegistered(path));

            Assert.Equal("added", ExeXml.Register(path, @"C:\App\FsxLearningCenter.Instructor.exe", "--auto --nowindow --hidden"));
            Assert.True(File.Exists(path + ExeXml.BackupSuffix));
            Assert.Equal(true, ExeXml.IsRegistered(path));
            // updated, never duplicated
            Assert.Equal("updated", ExeXml.Register(path, @"D:\New\FsxLearningCenter.Instructor.exe", "--auto"));
            var doc = XDocument.Load(path);
            var addons = doc.Root!.Elements("Launch.Addon").ToList();
            Assert.Equal(2, addons.Count);
            Assert.Equal(@"D:\New\FsxLearningCenter.Instructor.exe", addons[1].Element("Path")!.Value);
            Assert.Equal("--auto", addons[1].Element("CommandLine")!.Value);
            // the other add-on and the encoding are kept
            Assert.Equal("Altro add-on è", addons[0].Element("Name")!.Value);
            Assert.Contains("Windows-1252", File.ReadAllText(path, Encoding.GetEncoding(1252)));

            Assert.Equal("removed", ExeXml.Unregister(path));
            Assert.Equal(false, ExeXml.IsRegistered(path));
            Assert.Single(XDocument.Load(path).Root!.Elements("Launch.Addon"));
            Assert.Equal("nothing to remove", ExeXml.Unregister(path));
        }
        finally { Directory.Delete(folder, true); }
    }

    [Fact]
    public void TheEntryOfTheOldNameIsReplacedNotLeftBeside()
    {
        var folder = Path.Combine(Path.GetTempPath(), "rml-exexml-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        var path = Path.Combine(folder, "exe.xml");
        try
        {
            File.WriteAllText(path, Other.Replace("</SimBase.Document>", """
                  <Launch.Addon>
                    <Name>Rod Machado Lessons instructor</Name>
                    <Disabled>False</Disabled>
                    <Path>C:\Users\x\AppData\Local\RodMachadoLessons\app\RodMachadoLessons.Instructor.exe</Path>
                    <CommandLine>--auto --nowindow --hidden</CommandLine>
                  </Launch.Addon>
                </SimBase.Document>
                """));
            Assert.Equal(true, ExeXml.IsRegistered(path));
            Assert.Equal("updated", ExeXml.Register(path, @"C:\New\FsxLearningCenter.Instructor.exe", ExeXml.AutoCommandLine));
            var addons = XDocument.Load(path).Root!.Elements("Launch.Addon").ToList();
            Assert.Equal(2, addons.Count);
            Assert.Equal(ExeXml.AddonName, addons[1].Element("Name")!.Value);
            Assert.Equal(@"C:\New\FsxLearningCenter.Instructor.exe", addons[1].Element("Path")!.Value);
        }
        finally { Directory.Delete(folder, true); }
    }

    [Fact]
    public void AMissingFileIsCreatedAndABrokenOneIsNeverTouched()
    {
        var folder = Path.Combine(Path.GetTempPath(), "rml-exexml-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            var missing = Path.Combine(folder, "a", "exe.xml");
            Assert.Equal("added", ExeXml.Register(missing, @"C:\App\FsxLearningCenter.Instructor.exe", "--auto"));
            Assert.Equal("SimBase.Document", XDocument.Load(missing).Root!.Name.LocalName);

            var broken = Path.Combine(folder, "exe.xml");
            File.WriteAllText(broken, "<SimBase.Document><Launch.Addon>");
            Assert.StartsWith("not changed", ExeXml.Register(broken, @"C:\App\FsxLearningCenter.Instructor.exe", "--auto"));
            Assert.Equal("<SimBase.Document><Launch.Addon>", File.ReadAllText(broken));
            Assert.Null(ExeXml.IsRegistered(broken));
        }
        finally { Directory.Delete(folder, true); }
    }
}
