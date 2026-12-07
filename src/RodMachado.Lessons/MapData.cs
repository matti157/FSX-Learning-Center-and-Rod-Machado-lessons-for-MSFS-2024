using System.Text.Json;
using System.Text.Json.Serialization;

namespace RodMachado.Lessons;

/// <summary>
/// Airports, runways and navaids drawn on the flight analysis map, as MSFS 2024 has them (20/11: "the map data
/// must come from MSFS 2024, not from FSX"): read with the SimConnect facility API around the aircraft, and kept on
/// disk so the saved flights show them too. The same JSON is served to the command center page (/api/navdata).
/// </summary>
public sealed class MapData
{
    public List<MapNavaid> Navaids { get; init; } = [];
    public List<MapAirport> Airports { get; init; } = [];

    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    public string ToJson() => JsonSerializer.Serialize(this, Json);

    public static MapData? FromJson(string json)
    {
        try { return JsonSerializer.Deserialize<MapData>(json, Json); }
        catch (JsonException) { return null; }
    }

    /// <summary>Adds what is not there yet (same kind, ident and region, or same ICAO).</summary>
    public MapData Merge(MapData other)
    {
        var navaids = Navaids.ToDictionary(n => n.Key);
        foreach (var n in other.Navaids) navaids[n.Key] = n;
        var airports = Airports.ToDictionary(a => a.Icao);
        foreach (var a in other.Airports) airports[a.Icao] = a;
        return new MapData { Navaids = navaids.Values.ToList(), Airports = airports.Values.ToList() };
    }
}

/// <param name="Kind">VOR, ILS or NDB.</param>
/// <param name="Freq">MHz (VOR, ILS) or kHz (NDB).</param>
public sealed record MapNavaid(string Kind, string Ident, string Region, double Freq, double Lat, double Lon)
{
    public bool Dme { get; init; }
    /// <summary>ILS: inbound localizer course, true.</summary>
    public double? LocCourseTrue { get; init; }
    public double? LocWidth { get; init; }
    public string? Runway { get; init; }
    public double? GsLat { get; init; }
    public double? GsLon { get; init; }
    public double? GsAltM { get; init; }
    public double? GsPitch { get; init; }

    [JsonIgnore] public string Key => $"{Kind}:{Ident}:{Region}";
}

public sealed record MapAirport(string Icao, string? Name, double Lat, double Lon, List<MapRunway> Runways);

/// <param name="HeadingTrue">Of the primary end.</param>
/// <param name="Surface">MSFS surface code (water runways are not drawn).</param>
public sealed record MapRunway(string Primary, string Secondary, double Lat, double Lon, double LengthM, double WidthM, double HeadingTrue,
    int Surface, bool Water);
