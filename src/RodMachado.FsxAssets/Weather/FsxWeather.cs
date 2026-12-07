using System.Globalization;
using System.Text;

namespace RodMachado.FsxAssets.Weather;

/// <summary>
/// Weather saved by FSX next to a lesson flight (.wx). Two formats exist in the lessons:
/// <list type="bullet">
/// <item>140 bytes, "global weather" (all stations): the Instrument lessons. Decoded field by field and
/// checked against the FSX Advanced Weather dialog (Instrument lessons 1, 2 and 3, 16/11/2026).</item>
/// <item>~85-93 KB, per-station weather: Student and Private lessons, clear sky (GLOB: 60 mi visibility,
/// no cloud layer). Not decoded: the activity keeps the clear-sky preset. The same file (byte for byte) is used by
/// Commercial 1, 3, its checkride and ATP 1-3; Commercial 2 has a 385 KB one (15 kt wind down runway 7, not decoded).</item>
/// <item>128 bytes, a global variant without cloud blocks: ATP checkride only (20/11/2026). Same tail as the 140-byte
/// format shifted (temperature at 84, pressure at 100), the surface wind layer top at 40, visibility at 68 (its top at
/// 76). Decoded: 609.3 m wind layer, 128 747 m (80 mi) visibility, no cloud, 15 °C, 1013.2 hPa. The wind fields are not
/// certain (0 and 0.4 at 44..52): taken as calm, as the briefing says "light".</item>
/// </list>
/// </summary>
public sealed record FsxWeather(
    double SurfaceWindTopMeters,
    double WindSpeedKnots,
    double WindDirectionDegrees,
    double VisibilityMeters,
    FsxCloudLayer? Cloud,
    double TemperatureCelsius,
    double PressureHpa)
{
    public const int GlobalFormatLength = 140;
    public const int GlobalNoCloudFormatLength = 128;

    /// <summary>Decodes the 140-byte global format; null for any other file (per-station weather).</summary>
    public static FsxWeather? TryParse(byte[] data)
    {
        if (data.Length == GlobalNoCloudFormatLength) return TryParseNoCloud(data);
        if (data.Length != GlobalFormatLength) return null;
        int I(int offset) => BitConverter.ToInt32(data, offset);
        float F(int offset) => BitConverter.ToSingle(data, offset);
        if (I(4) != 1 || I(8) != 1 || I(12) != 1) return null;

        // Offsets (metres, MSL): 28 surface wind layer top, 32 wind speed, 36 gusts, 40 direction,
        // 56 visibility (60/64 its base/top), 68 cloud type, 72 base, 76 top, 84 coverage (oktas),
        // 88 turbulence, 92 icing, 96 precipitation rate, 100 its base, 104 precipitation type
        // (Instrument 3: 96 = 1 but 104 = 0 and FSX shows no precipitation; lesson 1: 104 = 1, rain),
        // 116 temperature (C), 132 sea-level pressure (hPa). Wind is 0 in every lesson: unit assumed m/s.
        var coverage = I(84);
        var cloud = coverage > 0
            ? new FsxCloudLayer((FsxCloudType)I(68), F(72), F(76), coverage, (FsxPrecipitation)I(104), F(100), I(96))
            : null;
        return new FsxWeather(F(28), F(32) * 1.943844, F(40), F(56), cloud, F(116), F(132));
    }

    /// <summary>
    /// The global weather of a per-station file: its "GLOB" block (solo flights, 4/12/2026). The block is the 140-byte
    /// global format shifted by 12 bytes (wind layer top at +8 from the tag, speed +12, direction +20, visibility +36,
    /// the cloud layer +48), except that a sky without clouds has a single 0 where the 48-byte cloud record would be.
    /// Checked on the solo flights: Private Xwind 8 kt from 300 ("an 8 knot crosswind from the West": knots, not m/s as
    /// assumed for the 140-byte files, where the wind is always 0), Instrument Scan 1/4 mi with an overcast cumulus layer
    /// 1500-3328 m and light rain, the others clear (150 mi), 15 C, 1013.2 hPa. The stations of the file are not read.
    /// </summary>
    public static FsxWeather? TryParseStations(byte[] data)
    {
        var tag = System.Text.Encoding.ASCII.GetBytes("GLOB");
        var g = data.AsSpan().IndexOf(tag);
        if (g < 0 || g + 120 > data.Length) return null;
        int I(int offset) => BitConverter.ToInt32(data, g + offset);
        float F(int offset) => BitConverter.ToSingle(data, g + offset);
        var visibility = F(36);
        FsxCloudLayer? cloud = null;
        var tail = 52;
        if (I(48) != 0)
        {
            if (g + 160 > data.Length) return null;
            cloud = new FsxCloudLayer((FsxCloudType)I(48), F(52), F(56), I(64), (FsxPrecipitation)I(84), F(80), I(76));
            tail = 96;
            if (cloud.CoverageOktas is < 0 or > 8) return null;
        }
        var temperature = F(tail);
        var pressure = F(tail + 16);
        if (visibility is <= 0 or > 500_000 || pressure is < 900 or > 1100) return null;
        return new FsxWeather(F(8), F(12), F(20), visibility, cloud is { CoverageOktas: > 0 } ? cloud : null, temperature, pressure);
    }

    private static FsxWeather? TryParseNoCloud(byte[] data)
    {
        float F(int offset) => BitConverter.ToSingle(data, offset);
        int I(int offset) => BitConverter.ToInt32(data, offset);
        if (I(8) != 1 || I(16) != 1 || I(24) != 1) return null;
        var visibility = F(68);
        var pressure = F(100);
        if (visibility is <= 0 or > 500_000 || pressure is < 900 or > 1100) return null;
        return new FsxWeather(F(40), 0, 0, visibility, null, F(84), pressure);
    }

    /// <summary>MSFS 2024 weather preset (WeatherPreset XML, altitudes above mean sea level as in FSX).</summary>
    public string ToWpr(string name)
    {
        var inv = CultureInfo.InvariantCulture;
        string V(double value) => value.ToString("0.000", inv);
        var sb = new StringBuilder();
        sb.Append("﻿<?xml version=\"1.0\" encoding=\"UTF-8\"?>\r\n\r\n");
        sb.Append("<SimBase.Document Type=\"WeatherPreset\" version=\"1,4\">\r\n");
        sb.Append("    <Descr>Converted from the FSX lesson weather by the FSX Learning Center</Descr>\r\n");
        sb.Append("    <WeatherPreset.Preset>\r\n");
        sb.Append($"        <Name>{System.Security.SecurityElement.Escape(name)}</Name>\r\n");
        sb.Append("        <Image>weather/presets/clear_sky.jpg</Image>\r\n");
        sb.Append("        <Icon>weather/presets/clear_sky.svg</Icon>\r\n");
        sb.Append("        <LayeredImage>weather/presets/clear_sky_layer.png</LayeredImage>\r\n");
        sb.Append("        <IsAltitudeAMGL>False</IsAltitudeAMGL>\r\n");

        void Layer(double density, double coverage, double bottom, double top, double scattering)
        {
            sb.Append("        <CloudLayer>\r\n");
            sb.Append($"            <CloudLayerDensity Value=\"{V(density)}\" Unit=\"(0 - 1)\">\r\n            </CloudLayerDensity>\r\n");
            sb.Append($"            <CloudLayerCoverage Value=\"{V(coverage)}\" Unit=\"(0 - 1)\">\r\n            </CloudLayerCoverage>\r\n");
            sb.Append($"            <CloudLayerAltitudeBot Value=\"{V(bottom)}\" Unit=\"m\">\r\n            </CloudLayerAltitudeBot>\r\n");
            sb.Append($"            <CloudLayerAltitudeTop Value=\"{V(top)}\" Unit=\"m\">\r\n            </CloudLayerAltitudeTop>\r\n");
            sb.Append($"            <CloudLayerScattering Value=\"{V(scattering)}\" Unit=\"(0 - 1)\">\r\n            </CloudLayerScattering>\r\n");
            sb.Append("        </CloudLayer>\r\n");
        }

        // Always three layers, as in every preset saved by MSFS (Navigraph Academy included); the unused ones
        // have coverage 0. Density as in the Navigraph overcast lessons (1.7-3.3): 1.0 is a thin veil.
        if (Cloud is { } c)
            Layer(2.5, c.CoverageOktas / 8.0, c.BaseMeters, Math.Max(c.TopMeters, c.BaseMeters + 150),
                  c.Type == FsxCloudType.Cumulus ? 0.4 : 0.1); // 0.8 grouped 5/8 cumulus into one distant mass (Instrument 3)
        else
            Layer(1.0, 0.0, 2500, 2500, 0.0);
        // FSX applied low visibility at every altitude, so above a low overcast the sky stayed milky; MSFS shows a
        // clear blue sky there (Instrument 2 test, 17/11). Under 5 mi: a veil just above the low layer (a first veil
        // at 7500 m left a blue band at the horizon). Layers stay in altitude order.
        if (VisibilityMeters < 5 * 1609.344)
        {
            // 300 m above the low layer (3rd test: with 600 m a thin blue line was left at the horizon). No lesson
            // flies above it: Instrument 2 cruises at 2200 ft (veil at ~2500 ft), Instrument 1 and the checkride
            // fly inside or below their thick layers.
            var veilBase = Math.Max((Cloud?.TopMeters ?? 0) + 300, 600);
            Layer(0.8, 1.0, veilBase, veilBase + 1500, 0.0);
        }
        else
            Layer(1.0, 0.0, 7000, 7000, 0.0);
        Layer(1.0, 0.0, 10000, 10250, 0.5);

        sb.Append("        <WindLayer>\r\n");
        sb.Append("            <WindLayerAltitude Value=\"0.000\" Unit=\"m\">\r\n            </WindLayerAltitude>\r\n");
        sb.Append($"            <WindLayerAngle Value=\"{V(WindDirectionDegrees)}\" Unit=\"degrees\">\r\n            </WindLayerAngle>\r\n");
        sb.Append($"            <WindLayerSpeed Value=\"{V(WindSpeedKnots)}\" Unit=\"knts\">\r\n            </WindLayerSpeed>\r\n");
        sb.Append("        </WindLayer>\r\n");
        sb.Append($"        <MSLPressure Value=\"{V(Math.Round(PressureHpa * 100))}\" Unit=\"pa\">\r\n        </MSLPressure>\r\n");
        sb.Append($"        <MSLTemperature Value=\"{V(TemperatureCelsius + 273.15)}\" Unit=\"k\">\r\n        </MSLTemperature>\r\n");
        sb.Append($"        <AerosolDensity Value=\"{V(AerosolDensity)}\" Unit=\"m\">\r\n        </AerosolDensity>\r\n");
        sb.Append("        <Pollution Value=\"0.000\" Unit=\"(0 - 1)\">\r\n        </Pollution>\r\n");
        sb.Append($"        <Precipitations Value=\"{V(PrecipitationMmPerHour)}\" Unit=\"mm/h\">\r\n        </Precipitations>\r\n");
        sb.Append("        <SnowCover Value=\"0.000\" Unit=\"m\">\r\n        </SnowCover>\r\n");
        sb.Append("        <ThunderstormIntensity Value=\"0.000\" Unit=\"(0 - 1)\">\r\n        </ThunderstormIntensity>\r\n");
        sb.Append("    </WeatherPreset.Preset>\r\n");
        sb.Append("</SimBase.Document>\r\n");
        return sb.ToString();
    }

    /// <summary>
    /// MSFS has no visibility value in presets: haze comes from AerosolDensity. Rough mapping, to tune
    /// in the sim: 2 mi -> ~8, 3 mi -> ~5.4, 10 mi -> ~1.6, 60 mi -> ~0.3. The first mapping (2 mi -> 3.1)
    /// looked like clear air in Instrument 2 (17/11).
    /// </summary>
    public double AerosolDensity => Math.Clamp(26_000 / Math.Max(VisibilityMeters, 1), 0.1, 15);

    /// <summary>FSX rate 1 (very low) .. 5 (very high) to mm/h.</summary>
    public double PrecipitationMmPerHour => Cloud is { Precipitation: FsxPrecipitation.Rain or FsxPrecipitation.Snow } c
        ? c.PrecipitationRate switch { <= 1 => 1.5, 2 => 3, 3 => 6, 4 => 10, _ => 20 }
        : 0;

    public override string ToString()
    {
        var inv = CultureInfo.InvariantCulture;
        var cloud = Cloud is { } c
            ? $"{c.Type} {c.CoverageOktas}/8 base {c.BaseMeters / 0.3048:0} ft top {c.TopMeters / 0.3048:0} ft, {c.Precipitation}" + (c.Precipitation != FsxPrecipitation.None ? $" rate {c.PrecipitationRate}" : "")
            : "no clouds";
        return string.Create(inv, $"visibility {VisibilityMeters / 1609.344:0.#} mi, {cloud}, wind {WindDirectionDegrees:0}/{WindSpeedKnots:0} kt, {TemperatureCelsius:0} C, {PressureHpa:0.0} hPa");
    }
}

public sealed record FsxCloudLayer(
    FsxCloudType Type, double BaseMeters, double TopMeters, int CoverageOktas,
    FsxPrecipitation Precipitation, double PrecipitationBaseMeters, int PrecipitationRate);

/// <summary>FSX cloud types (verified: 8 = Stratus, 9 = Cumulus in the Advanced Weather dialog).</summary>
public enum FsxCloudType { Cirrus = 1, Stratus = 8, Cumulus = 9, Cumulonimbus = 10 }

public enum FsxPrecipitation { None = 0, Rain = 1, Snow = 2 }
