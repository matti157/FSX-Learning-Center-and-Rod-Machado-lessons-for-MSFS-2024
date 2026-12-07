using RodMachado.FsxAssets.Weather;

namespace RodMachado.FsxAssets.Tests;

public class FsxWeatherTests
{
    /// <summary>Synthetic 140-byte global weather with the values of Instrument Lesson 1 as shown by the
    /// FSX Advanced Weather dialog: cumulus 7/8 base 1500 ft, light rain, 3 mi, 15 C, 29.92.</summary>
    private static byte[] Lesson1Like()
    {
        var d = new byte[FsxWeather.GlobalFormatLength];
        void I(int o, int v) => BitConverter.GetBytes(v).CopyTo(d, o);
        void F(int o, float v) => BitConverter.GetBytes(v).CopyTo(d, o);
        I(4, 1); I(8, 1); I(12, 1);
        F(28, 609.3f); F(56, 4828f); F(60, 0.3048f); F(64, 3048f);
        I(68, 9); F(72, 457.2f); F(76, 1524f); I(84, 7); I(96, 1); F(100, 456.9f); I(104, 1);
        F(116, 15f); F(132, 1013.2f); F(136, 15f);
        return d;
    }

    [Fact]
    public void DecodesTheGlobalFormat()
    {
        var w = FsxWeather.TryParse(Lesson1Like())!;
        Assert.Equal(4828, w.VisibilityMeters, 0);
        Assert.Equal(FsxCloudType.Cumulus, w.Cloud!.Type);
        Assert.Equal(7, w.Cloud.CoverageOktas);
        Assert.Equal(1500, w.Cloud.BaseMeters / 0.3048, 0);
        Assert.Equal(FsxPrecipitation.Rain, w.Cloud.Precipitation);
        Assert.Equal(15, w.TemperatureCelsius, 1);
        Assert.Equal(1013.2, w.PressureHpa, 1);
    }

    [Fact]
    public void PrecipitationTypeIsAt104()
    {
        var d = Lesson1Like();
        BitConverter.GetBytes(0).CopyTo(d, 104);   // Instrument 3: 96 = 1, 104 = 0 -> FSX shows "None"
        Assert.Equal(FsxPrecipitation.None, FsxWeather.TryParse(d)!.Cloud!.Precipitation);
    }

    /// <summary>ATP checkride .wx (128 bytes, one "GLOB" station without cloud blocks).</summary>
    private const string AtpCheckrideWx =
        "019000fb010000fc01000000000000000100000000000000010000009d170e00474c4f4201000000e552184400000000000000000050cd3e" +
        "0000000000000000000000008075fb470000000000803e450000000000007041000040400000a04000000000cf4c7d4400007041020000fc" +
        "00000000040000fc0000000000000000";

    [Fact]
    public void DecodesTheAtpCheckrideFormat()
    {
        var w = FsxWeather.TryParse(Convert.FromHexString(AtpCheckrideWx))!;
        Assert.Null(w.Cloud);
        Assert.Equal(128747, w.VisibilityMeters, 0);
        Assert.Equal(15, w.TemperatureCelsius, 1);
        Assert.Equal(1013.2, w.PressureHpa, 1);
        Assert.Equal(609.3, w.SurfaceWindTopMeters, 1);
        Assert.Equal(0, w.WindSpeedKnots);
    }

    [Fact]
    public void OtherFormatsAreNotDecoded() => Assert.Null(FsxWeather.TryParse(new byte[93368]));

    [Fact]
    public void WritesAnMsfsPreset()
    {
        var xml = System.Xml.Linq.XDocument.Parse(FsxWeather.TryParse(Lesson1Like())!.ToWpr("Lesson 1").TrimStart('﻿'));
        var layer = xml.Descendants("CloudLayer").First();
        Assert.Equal("0.875", layer.Element("CloudLayerCoverage")!.Attribute("Value")!.Value);
        Assert.Equal("457.200", layer.Element("CloudLayerAltitudeBot")!.Attribute("Value")!.Value);
        Assert.Equal("False", xml.Descendants("IsAltitudeAMGL").Single().Value);
        Assert.Equal("101320.000", xml.Descendants("MSLPressure").Single().Attribute("Value")!.Value);
        Assert.Equal("1.500", xml.Descendants("Precipitations").Single().Attribute("Value")!.Value);
    }
}
