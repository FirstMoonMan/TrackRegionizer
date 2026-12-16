using System.IO.Compression;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace TrackRegionizer;

public record RegionSourcePreset(string Label, string FileName, (string Iso3, string Level)[] Queries);
public record CitySourcePreset(string Label, string OutputFileName, (string ZipUrl, string EntryName)[] Sources);

public static class DataDownloader
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromMinutes(5) };

    public static string CacheDir => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "TrackRegionizer", "GeoData");

    public static readonly RegionSourcePreset[] RegionPresets =
    [
        new("All (CAN + USA + FRA) — Counties / MRCs (ADM2)", "ALL_CAN_USA_FRA_ADM2.geojson", [("CAN", "ADM2"), ("USA", "ADM2"), ("FRA", "ADM2")]),
        new("All (CAN + USA + FRA) — Provinces / States (ADM1)", "ALL_CAN_USA_FRA_ADM1.geojson", [("CAN", "ADM1"), ("USA", "ADM1"), ("FRA", "ADM1")]),
        new("Canada + USA — Counties / MRCs (ADM2)", "CAN_USA_ADM2.geojson", [("CAN", "ADM2"), ("USA", "ADM2")]),
        new("Canada + USA — Provinces / States (ADM1)", "CAN_USA_ADM1.geojson", [("CAN", "ADM1"), ("USA", "ADM1")]),
        new("Canada — Census Divisions / MRCs (ADM2)", "CAN_ADM2.geojson", [("CAN", "ADM2")]),
        new("USA — Counties (ADM2)", "USA_ADM2.geojson", [("USA", "ADM2")]),
        new("France — Départements (ADM2)", "FRA_ADM2.geojson", [("FRA", "ADM2")])
    ];

    public static readonly CitySourcePreset[] CityPresets =
    [
        new("All (CAN + USA + FRA) — All Places", "ALL_CAN_USA_FRA_cities.txt",
            [
                ("https://download.geonames.org/export/dump/CA.zip", "CA.txt"),
                ("https://download.geonames.org/export/dump/US.zip", "US.txt"),
                ("https://download.geonames.org/export/dump/FR.zip", "FR.txt")
            ]),
        new("Canada + USA — All Places", "CAN_USA_cities.txt",
            [
                ("https://download.geonames.org/export/dump/CA.zip", "CA.txt"),
                ("https://download.geonames.org/export/dump/US.zip", "US.txt")
            ]),
        new("Worldwide — Pop > 500 (cities500)", "cities500.txt",
            [("https://download.geonames.org/export/dump/cities500.zip", "cities500.txt")]),
        new("Canada — All Places (CA)", "CA.txt",
            [("https://download.geonames.org/export/dump/CA.zip", "CA.txt")]),
        new("USA — All Places (US)", "US.txt",
            [("https://download.geonames.org/export/dump/US.zip", "US.txt")])
    ];

    public static async Task<string> DownloadRegionsAsync(RegionSourcePreset preset, IProgress<string>? progress = null)
    {
        Directory.CreateDirectory(CacheDir);
        string destPath = Path.Combine(CacheDir, preset.FileName);

        var mergedFeatures = new JsonArray();

        foreach (var (iso3, level) in preset.Queries)
        {
            progress?.Report($"Querying geoBoundaries API for {iso3} ({level})...");
            string metaUrl = $"https://www.geoboundaries.org/api/current/gbOpen/{iso3}/{level}/";
            using var metaDoc = JsonDocument.Parse(await Http.GetStringAsync(metaUrl));

            string geoJsonUrl = metaDoc.RootElement.GetProperty("simplifiedGeometryGeoJSON").GetString()
                ?? throw new InvalidOperationException($"No GeoJSON URL returned for {iso3} {level}.");

            progress?.Report($"Downloading {iso3} ({level}) simplified GeoJSON...");
            string rawGeoJson = await Http.GetStringAsync(geoJsonUrl);

            if (preset.Queries.Length == 1)
            {
                await File.WriteAllTextAsync(destPath, rawGeoJson);
                progress?.Report($"Saved {preset.FileName}");
                return destPath;
            }

            var node = JsonNode.Parse(rawGeoJson);
            if (node?["features"] is JsonArray features)
            {
                foreach (var f in features)
                    mergedFeatures.Add(f?.DeepClone());
            }
        }

        progress?.Report($"Merging into {preset.FileName}...");
        var mergedCollection = new JsonObject
        {
            ["type"] = "FeatureCollection",
            ["features"] = mergedFeatures
        };

        await File.WriteAllTextAsync(destPath, mergedCollection.ToJsonString());
        progress?.Report($"Saved {preset.FileName}");
        return destPath;
    }

    public static async Task<string> DownloadCitiesAsync(CitySourcePreset preset, IProgress<string>? progress = null)
    {
        Directory.CreateDirectory(CacheDir);
        string destPath = Path.Combine(CacheDir, preset.OutputFileName);

        var seenIds = new HashSet<string>();
        using var writer = new StreamWriter(destPath, false, System.Text.Encoding.UTF8);

        foreach (var (zipUrl, entryName) in preset.Sources)
        {
            progress?.Report($"Downloading {entryName}...");
            using var zipStream = await Http.GetStreamAsync(zipUrl);
            using var ms = new MemoryStream();
            await zipStream.CopyToAsync(ms);
            ms.Position = 0;

            progress?.Report($"Extracting populated places from {entryName}...");
            using var archive = new ZipArchive(ms, ZipArchiveMode.Read);
            var entry = archive.GetEntry(entryName)
                ?? throw new FileNotFoundException($"{entryName} not found inside archive.");

            using var reader = new StreamReader(entry.Open());
            while (await reader.ReadLineAsync() is { } line)
            {
                if (string.IsNullOrWhiteSpace(line)) continue;
                var cols = line.Split('\t');
                // Keep only populated places ('P') and deduplicate by GeoName ID
                if (cols.Length >= 7 && cols[6] == "P" && seenIds.Add(cols[0]))
                {
                    await writer.WriteLineAsync(line);
                }
            }
        }

        progress?.Report($"Saved {seenIds.Count:N0} cities to {preset.OutputFileName}");
        return destPath;
    }
}