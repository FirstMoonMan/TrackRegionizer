using System.Globalization;
using System.IO.Compression;
using System.Text.Json;
using NetTopologySuite.Features;
using NetTopologySuite.Geometries;
using NetTopologySuite.Geometries.Prepared;
using NetTopologySuite.Index.Strtree;
using NetTopologySuite.IO.Converters;

namespace TrackRegionizer;

public class GeoEngine
{
    private readonly GeometryFactory _geoFactory = new(new PrecisionModel(), 4326);
    private readonly STRtree<RegionZone> _regionIndex = new();
    private readonly STRtree<CityPoint> _cityIndex = new();
    private bool _hasRegions;
    private bool _hasCities;

    public int LoadedRegionCount { get; private set; }
    public int LoadedCityCount { get; private set; }

    public int LoadRegions(string geoJsonPath, bool isCustom)
    {
        if (string.IsNullOrWhiteSpace(geoJsonPath) || !File.Exists(geoJsonPath)) return 0;

        var options = new JsonSerializerOptions();
        options.Converters.Add(new GeoJsonConverterFactory());
        var json = File.ReadAllText(geoJsonPath);
        var fc = JsonSerializer.Deserialize<FeatureCollection>(json, options);
        if (fc == null) return 0;

        int count = 0;
        foreach (var feature in fc)
        {
            if (feature.Geometry == null) continue;
            var zone = new RegionZone
            {
                Name = ExtractRegionName(feature.Attributes),
                Country = ExtractCountryName(feature.Attributes),
                IsCustom = isCustom,
                Geometry = feature.Geometry,
                Prepared = PreparedGeometryFactory.Prepare(feature.Geometry)
            };
            _regionIndex.Insert(feature.Geometry.EnvelopeInternal, zone);
            count++;
        }

        LoadedRegionCount += count;
        _hasRegions = LoadedRegionCount > 0;
        return count;
    }

    public int LoadGeoNamesCities(string filePath)
    {
        if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath)) return 0;

        IEnumerable<string> ReadLines()
        {
            if (filePath.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
            {
                using var archive = ZipFile.OpenRead(filePath);
                var entry = archive.Entries.FirstOrDefault(e =>
                    e.Name.EndsWith(".txt", StringComparison.OrdinalIgnoreCase) &&
                    !e.Name.Equals("readme.txt", StringComparison.OrdinalIgnoreCase));
                if (entry == null) yield break;

                using var reader = new StreamReader(entry.Open());
                while (reader.ReadLine() is { } line) yield return line;
            }
            else
            {
                foreach (var line in File.ReadLines(filePath)) yield return line;
            }
        }

        int count = 0;
        foreach (var line in ReadLines())
        {
            if (string.IsNullOrWhiteSpace(line)) continue;
            var cols = line.Split('\t');
            if (cols.Length < 7) continue;

            // GeoNames: 1=name, 4=lat, 5=lon, 6=featureClass ('P'), 8=country, 10=admin1, 14=population
            if (!cols[6].Trim().Equals("P", StringComparison.OrdinalIgnoreCase)) continue;
            if (!double.TryParse(cols[4], CultureInfo.InvariantCulture, out var lat) ||
                !double.TryParse(cols[5], CultureInfo.InvariantCulture, out var lon))
                continue;

            string countryCode = cols.Length > 8 ? cols[8].Trim() : "";
            string admin1 = cols.Length > 10 ? cols[10].Trim() : "";
            long population = cols.Length > 14 && long.TryParse(cols[14].Trim(), out var pop) ? pop : 0;

            var city = new CityPoint(cols[1].Trim(), countryCode, admin1, lat, lon, population);
            _cityIndex.Insert(new Envelope(lon, lon, lat, lat), city);
            count++;
        }

        LoadedCityCount += count;
        _hasCities = LoadedCityCount > 0;
        if (_hasCities) _cityIndex.Build();
        return count;
    }

    public AnalysisResult AnalyzeTrack(string filePath, List<TrackPoint> points, double toleranceKm, bool prioritizeCustom, int minPopulation = 0)
    {
        var result = new AnalysisResult { Filename = Path.GetFileName(filePath), FullPath = filePath };
        if (points.Count == 0) return result;

        result.MapTrackPoints = DownsampleTrack(points, 0.1);

        // 1. Distance-weighted region & country classification
        if (_hasRegions)
        {
            var regionDistances = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
            var countryDistances = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
            var matchedZones = new Dictionary<string, RegionZone>(StringComparer.OrdinalIgnoreCase);

            for (int i = 0; i < points.Count; i++)
            {
                double segDist = i == 0 ? 0.01 : HaversineKm(points[i - 1], points[i]);
                var pt = _geoFactory.CreatePoint(new Coordinate(points[i].Lon, points[i].Lat));
                var candidates = _regionIndex.Query(pt.EnvelopeInternal);

                var matched = candidates.Where(z => z.Prepared.Covers(pt)).ToList();
                if (prioritizeCustom && matched.Any(z => z.IsCustom))
                    matched = matched.Where(z => z.IsCustom).ToList();

                foreach (var z in matched)
                {
                    regionDistances[z.Name] = regionDistances.GetValueOrDefault(z.Name) + segDist;
                    matchedZones.TryAdd(z.Name, z);
                    if (!string.IsNullOrWhiteSpace(z.Country))
                        countryDistances[z.Country] = countryDistances.GetValueOrDefault(z.Country) + segDist;
                }
            }

            if (regionDistances.Count > 0)
            {
                var ordered = regionDistances.OrderByDescending(kv => kv.Value).Select(kv => kv.Key).ToList();
                result.MainRegion = ordered[0];
                result.AllRegionsCrossed = string.Join("; ", ordered);

                var fc = new FeatureCollection();
                foreach (var name in ordered)
                {
                    var zone = matchedZones[name];
                    var attrs = new AttributesTable
                    {
                        { "name", zone.Name },
                        { "isMain", name.Equals(result.MainRegion, StringComparison.OrdinalIgnoreCase) }
                    };
                    fc.Add(new Feature(zone.Geometry, attrs));
                }
                var jsonOpts = new JsonSerializerOptions();
                jsonOpts.Converters.Add(new GeoJsonConverterFactory());
                result.MapRegionsGeoJson = JsonSerializer.Serialize(fc, jsonOpts);
            }

            if (countryDistances.Count > 0)
            {
                result.Country = string.Join("; ",
                    countryDistances.OrderByDescending(kv => kv.Value).Select(kv => kv.Key));
            }
        }

        // 2. Starting city & distance from its center
        if (_hasCities)
        {
            var start = points[0];
            var (startCity, startDist) = FindClosestCity(start);
            if (startCity != null)
            {
                result.StartingCity = startCity.Name;
                result.DistanceFromStartCityKm = Math.Round(startDist, 2);
                result.MapStartCity = startCity;

                if (string.IsNullOrWhiteSpace(result.Country) && !string.IsNullOrWhiteSpace(startCity.CountryCode))
                    result.Country = IsoToCountryName(startCity.CountryCode);
            }

            // 3. All cities within toleranceKm of the path (filtered by minPopulation)
            double minLat = points.Min(p => p.Lat), maxLat = points.Max(p => p.Lat);
            double minLon = points.Min(p => p.Lon), maxLon = points.Max(p => p.Lon);
            double midLatRad = ((minLat + maxLat) / 2.0) * Math.PI / 180.0;
            double padLat = (toleranceKm / 111.0) + 0.05;
            double padLon = (toleranceKm / (111.0 * Math.Cos(midLatRad))) + 0.05;

            var candidateCities = _cityIndex.Query(new Envelope(
                minLon - padLon, maxLon + padLon, minLat - padLat, maxLat + padLat));

            var sampled = DownsampleTrack(points, 0.2);
            var nearbyByName = new Dictionary<string, CityPoint>(StringComparer.OrdinalIgnoreCase);

            foreach (var city in candidateCities)
            {
                var cityPt = new TrackPoint(city.Lat, city.Lon);
                if (sampled.Any(p => HaversineKm(p, cityPt) <= toleranceKm))
                    nearbyByName.TryAdd(city.Name, city);
            }

            result.AllNearbyCities = nearbyByName.Values.OrderBy(c => c.Name).ToList();
            result.ApplyPopulationFilter(minPopulation);
        }

        return result;
    }

    private (CityPoint? city, double distKm) FindClosestCity(TrackPoint pt)
    {
        double searchDeg = 0.25;
        for (int attempt = 0; attempt < 5; attempt++)
        {
            var candidates = _cityIndex.Query(new Envelope(
                pt.Lon - searchDeg, pt.Lon + searchDeg, pt.Lat - searchDeg, pt.Lat + searchDeg));

            if (candidates.Count > 0)
            {
                CityPoint? best = null;
                double bestDist = double.MaxValue;
                foreach (var c in candidates)
                {
                    double d = HaversineKm(pt, new TrackPoint(c.Lat, c.Lon));
                    if (d < bestDist) { bestDist = d; best = c; }
                }
                return (best, bestDist);
            }
            searchDeg *= 2;
        }
        return (null, 0);
    }

    private static List<TrackPoint> DownsampleTrack(List<TrackPoint> points, double minStepKm)
    {
        var list = new List<TrackPoint> { points[0] };
        var last = points[0];
        for (int i = 1; i < points.Count; i++)
        {
            if (HaversineKm(last, points[i]) >= minStepKm)
            {
                list.Add(points[i]);
                last = points[i];
            }
        }
        if (list[^1] != points[^1]) list.Add(points[^1]);
        return list;
    }

    private static string ExtractRegionName(IAttributesTable attrs)
    {
        string[] keys = ["name", "NAME", "Name", "shapeName", "RES_NM_REG", "MRC_NM_MRC", "NAME_2", "NAME_1", "NOM"];
        foreach (var k in keys)
        {
            if (attrs.Exists(k) && attrs[k] != null)
                return attrs[k].ToString()!;
        }
        return "Unknown Region";
    }

    private static string ExtractCountryName(IAttributesTable attrs)
    {
        string[] keys = ["COUNTRY", "country", "shapeGroup", "GID_0", "ISO_A3", "ISO_A2"];
        foreach (var k in keys)
        {
            if (attrs.Exists(k) && attrs[k] != null)
                return IsoToCountryName(attrs[k].ToString()!.Trim());
        }
        return "";
    }

    private static string IsoToCountryName(string code) => code.ToUpperInvariant() switch
    {
        "CAN" or "CA" => "Canada",
        "USA" or "US" => "United States",
        "FRA" or "FR" => "France",
        "ITA" or "IT" => "Italy",
        "MCO" or "MC" => "Monaco",
        "CHE" or "CH" => "Switzerland",
        "ESP" or "ES" => "Spain",
        "GBR" or "GB" => "United Kingdom",
        _ => TryRegionInfo(code)
    };

    private static string TryRegionInfo(string code)
    {
        if (code.Length == 2)
        {
            try { return new RegionInfo(code).EnglishName; } catch { }
        }
        return code;
    }

    public static double HaversineKm(TrackPoint a, TrackPoint b)
    {
        const double R = 6371.0;
        double dLat = (b.Lat - a.Lat) * Math.PI / 180.0;
        double dLon = (b.Lon - a.Lon) * Math.PI / 180.0;
        double lat1 = a.Lat * Math.PI / 180.0;
        double lat2 = b.Lat * Math.PI / 180.0;

        double h = Math.Sin(dLat / 2) * Math.Sin(dLat / 2) +
                   Math.Cos(lat1) * Math.Cos(lat2) * Math.Sin(dLon / 2) * Math.Sin(dLon / 2);
        return 2 * R * Math.Asin(Math.Min(1.0, Math.Sqrt(h)));
    }

    public static void WriteCsv(string path, IEnumerable<AnalysisResult> results)
    {
        using var sw = new StreamWriter(path, false, System.Text.Encoding.UTF8);
        sw.WriteLine("Filename,Country,MainRegion,AllRegionsCrossed,StartingCity,DistanceFromStartCityKm,NearbyCities");
        foreach (var r in results)
        {
            sw.WriteLine(string.Join(",",
                CsvEscape(r.Filename),
                CsvEscape(r.Country),
                CsvEscape(r.MainRegion),
                CsvEscape(r.AllRegionsCrossed),
                CsvEscape(r.StartingCity),
                r.DistanceFromStartCityKm.ToString("0.00", CultureInfo.InvariantCulture),
                CsvEscape(r.NearbyCities)));
        }
    }

    private static string CsvEscape(string s) =>
        s.Contains(',') || s.Contains('"') || s.Contains('\n')
            ? $"\"{s.Replace("\"", "\"\"")}\""
            : s;
}