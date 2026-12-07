namespace RodMachado.FsxAssets.Weather;

/// <summary>
/// Lesson weather that replaces the FSX .wx file (decided on 20/11/2026: the weather the briefing describes,
/// where FSX shipped the clear-sky file instead). Values are a first guess, to tune in the sim:
/// <list type="bullet">
/// <item>ATP 2 "the skies have layered clouds": a broken stratus layer below the cruise, the descent goes through it.</item>
/// <item>ATP 3 "mostly cloudy conditions with some rain, low ceilings ... referring only to the instruments": overcast
/// from 1200 ft to 6000 ft MSL with light rain and 4 mi visibility (KBFI elevation 21 ft; the ILS minimum is 200 ft).</item>
/// <item>ATP checkride "expect to encounter changing weather, from clear skies to cloudy conditions. The winds are light today"
/// (7/12/2026: as the briefing, not the clear .wx). A preset is the same everywhere, so the change is a scattered to
/// broken cumulus layer from 4000 to 7000 ft MSL: Portland sees sky through it, the cruise at FL280 is clear above, the
/// descent to Paine goes through it, well above the ILS minimum. Light wind, 6 kt from 170 true (Paine runway 16R).</item>
/// <item>Commercial 2 "15 knots wind blowing straight down the runway" (8S2 runway 7): FSX has it in a 385 KB
/// per-station file that is not decoded; 15 kt from 086 true (runway 07 magnetic, ~16 deg east variation).</item>
/// </list>
/// </summary>
public static class WeatherOverrides
{
    private const double Feet = 0.3048;

    private static readonly Dictionary<string, FsxWeather> ByLesson = new(StringComparer.OrdinalIgnoreCase)
    {
        ["atp/lesson 2"] = new(609.3, 0, 0, 48_280,
            new FsxCloudLayer(FsxCloudType.Stratus, 9000 * Feet, 11000 * Feet, 6, FsxPrecipitation.None, 0, 0), 15, 1013.2),
        ["atp/lesson 3"] = new(609.3, 0, 0, 6_437,
            new FsxCloudLayer(FsxCloudType.Stratus, 1200 * Feet, 6000 * Feet, 7, FsxPrecipitation.Rain, 1200 * Feet, 2), 12, 1009.0),
        ["atp/atp checkride"] = new(609.3, 6, 170, 48_280,
            new FsxCloudLayer(FsxCloudType.Cumulus, 4000 * Feet, 7000 * Feet, 5, FsxPrecipitation.None, 0, 0), 12, 1015.0),
        ["comm/lesson 2"] = new(609.3, 15, 86, 96_560, null, 15, 1013.2),
    };

    /// <summary>The weather for a lesson flight ("lessons" relative path, extension ignored), or null to use its .wx.</summary>
    public static FsxWeather? For(string relativeFlight) =>
        ByLesson.TryGetValue(Path.ChangeExtension(relativeFlight.Replace('\\', '/'), null)!, out var w) ? w : null;
}
