using System.ComponentModel;
using NetTopologySuite.Geometries;
using NetTopologySuite.Geometries.Prepared;

namespace TrackRegionizer;

public record TrackPoint(double Lat, double Lon);

public class RegionZone
{
    public string Name { get; init; } = "";
    public string Country { get; init; } = "";
    public bool IsCustom { get; init; }
    public Geometry Geometry { get; init; } = null!;
    public IPreparedGeometry Prepared { get; init; } = null!;
}

public record CityPoint(string Name, string CountryCode, string AdminCode, double Lat, double Lon, long Population);

public class AnalysisResult
{
    public string Filename { get; set; } = "";
    public string Country { get; set; } = "";
    public string MainRegion { get; set; } = "";
    public string AllRegionsCrossed { get; set; } = "";
    public string StartingCity { get; set; } = "";
    public double DistanceFromStartCityKm { get; set; }
    public string NearbyCities { get; set; } = "";

    [Browsable(false)] public string FullPath { get; set; } = "";
    [Browsable(false)] public List<TrackPoint> MapTrackPoints { get; set; } = [];
    [Browsable(false)] public List<CityPoint> AllNearbyCities { get; set; } = [];
    [Browsable(false)] public List<CityPoint> MapNearbyCities { get; set; } = [];
    [Browsable(false)] public CityPoint? MapStartCity { get; set; }
    [Browsable(false)] public string MapRegionsGeoJson { get; set; } = "";

    public void ApplyPopulationFilter(int minPopulation)
    {
        var filtered = AllNearbyCities
            .Where(c => c.Population >= minPopulation)
            .OrderBy(c => c.Name)
            .ToList();

        MapNearbyCities = filtered;
        NearbyCities = string.Join("; ", filtered.Select(c => c.Name));
    }
}

public class AppPreferences
{
    public string OfficialRegionsGeoJson { get; set; } = "";
    public string CustomZonesGeoJson { get; set; } = "";
    public string CitiesGeoNamesFile { get; set; } = "";
    public double CityToleranceKm { get; set; } = 3.0;
    public int MinCityPopulation { get; set; } = 300;
    public bool PrioritizeCustomZones { get; set; } = true;
    public string Language { get; set; } = "en";
}