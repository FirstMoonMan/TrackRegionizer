using System.Globalization;
using System.Runtime.InteropServices;

namespace TrackRegionizer;

internal static class Program
{
    [DllImport("kernel32.dll")]
    private static extern bool AttachConsole(int dwProcessId);
    private const int ATTACH_PARENT_PROCESS = -1;

    [STAThread]
    static int Main(string[] args)
    {
        if (args.Length > 0)
        {
            AttachConsole(ATTACH_PARENT_PROCESS);
            return RunCli(args);
        }

        ApplicationConfiguration.Initialize();
        Application.Run(new MainForm());
        return 0;
    }

    private static int RunCli(string[] args)
    {
        string regions = "", custom = "", cities = "", output = "output.csv";
        double tolerance = 3.0;
        int minPop = 0;
        bool prioritizeCustom = true;
        var inputs = new List<string>();

        for (int i = 0; i < args.Length; i++)
        {
            switch (args[i].ToLowerInvariant())
            {
                case "--regions" when i + 1 < args.Length: regions = args[++i]; break;
                case "--custom" when i + 1 < args.Length: custom = args[++i]; break;
                case "--cities" when i + 1 < args.Length: cities = args[++i]; break;
                case "--output" when i + 1 < args.Length: output = args[++i]; break;
                case "--tolerance" when i + 1 < args.Length:
                    tolerance = double.Parse(args[++i], CultureInfo.InvariantCulture); break;
                case "--min-pop" when i + 1 < args.Length:
                    minPop = int.Parse(args[++i], CultureInfo.InvariantCulture); break;
                case "--no-custom-priority": prioritizeCustom = false; break;
                default:
                    if (Directory.Exists(args[i]))
                    {
                        inputs.AddRange(Directory.EnumerateFiles(args[i], "*.*", SearchOption.TopDirectoryOnly)
                            .Where(f => f.EndsWith(".gpx", StringComparison.OrdinalIgnoreCase) ||
                                        f.EndsWith(".tcx", StringComparison.OrdinalIgnoreCase) ||
                                        f.EndsWith(".fit", StringComparison.OrdinalIgnoreCase)));
                    }
                    else if (File.Exists(args[i]))
                    {
                        inputs.Add(args[i]);
                    }
                    break;
            }
        }

        if (inputs.Count == 0)
        {
            Console.WriteLine("Usage: TrackRegionizer.exe --regions <file.geojson> [--custom <zones.geojson>] --cities <cities.txt> [--tolerance 3.0] [--min-pop 500] [--output out.csv] <file_or_folder...>");
            return 1;
        }

        var engine = new GeoEngine();
        engine.LoadRegions(regions, isCustom: false);
        engine.LoadRegions(custom, isCustom: true);
        engine.LoadGeoNamesCities(cities);

        var results = new List<AnalysisResult>();
        foreach (var file in inputs)
        {
            var pts = TrackParser.Parse(file);
            results.Add(engine.AnalyzeTrack(file, pts, tolerance, prioritizeCustom, minPop));
        }

        GeoEngine.WriteCsv(output, results);
        Console.WriteLine($"Processed {results.Count} track(s) -> {output}");
        return 0;
    }
}