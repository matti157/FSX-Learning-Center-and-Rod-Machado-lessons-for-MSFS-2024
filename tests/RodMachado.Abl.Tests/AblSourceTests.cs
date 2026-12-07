using RodMachado.Abl;

namespace RodMachado.Abl.Tests;

public class AblSourceTests
{
    [Fact]
    public void Decode_UsesWindows1252_AndNormalizesLineEndings()
    {
        // "we" + 0x92 (right single quotation mark in Windows-1252) + "re" + CRLF
        byte[] bytes = [0x77, 0x65, 0x92, 0x72, 0x65, 0x0D, 0x0A, 0x6F, 0x6B];

        var text = AblSource.Decode(bytes);

        Assert.Equal("we’re\nok", text);
    }
}
