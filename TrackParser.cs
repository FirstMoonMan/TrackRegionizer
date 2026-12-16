using System.Globalization;
using System.Xml.Linq;
using Dynastream.Fit;

namespace TrackRegionizer;

public static class TrackParser
{
    private const double SemicirclesToDegrees = 180.0 / 2147483648.0; // 180 / 2^31

    public static List<TrackPoint> Parse(string filePath)
    {
        var ext = Path.GetExtension(filePath).ToLowerInvariant();
        return ext switch
        {
            ".gpx" => ParseGpx(filePath),
            ".tcx" => ParseTcx(filePath),
            ".fit" => ParseFit(filePath),
            _ => throw new NotSupportedException($"Unsupported file format: {ext}")
        };
    }

    private static List<TrackPoint> ParseGpx(string path)
    {
        var points = new List<TrackPoint>();
        var doc = XDocument.Load(path);
        foreach (var pt in doc.Descendants().Where(e => e.Name.LocalName == "trkpt"))
        {
            if (double.TryParse(pt.Attribute("lat")?.Value, CultureInfo.InvariantCulture, out var lat) &&
                double.TryParse(pt.Attribute("lon")?.Value, CultureInfo.InvariantCulture, out var lon))
            {
                points.Add(new TrackPoint(lat, lon));
            }
        }
        return points;
    }

    private static List<TrackPoint> ParseTcx(string path)
    {
        var points = new List<TrackPoint>();
        var doc = XDocument.Load(path);
        foreach (var pos in doc.Descendants().Where(e => e.Name.LocalName == "Position"))
        {
            var latEl = pos.Elements().FirstOrDefault(e => e.Name.LocalName == "LatitudeDegrees");
            var lonEl = pos.Elements().FirstOrDefault(e => e.Name.LocalName == "LongitudeDegrees");
            if (double.TryParse(latEl?.Value, CultureInfo.InvariantCulture, out var lat) &&
                double.TryParse(lonEl?.Value, CultureInfo.InvariantCulture, out var lon))
            {
                points.Add(new TrackPoint(lat, lon));
            }
        }
        return points;
    }

    private static List<TrackPoint> ParseFit(string path)
    {
        var points = new List<TrackPoint>();
        using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        var decode = new Decode();
        var mesgBroadcaster = new MesgBroadcaster();
        decode.MesgEvent += mesgBroadcaster.OnMesg;

        mesgBroadcaster.RecordMesgEvent += (_, e) =>
        {
            var rec = (RecordMesg)e.mesg;
            var latSemi = rec.GetPositionLat();
            var lonSemi = rec.GetPositionLong();
            if (latSemi.HasValue && lonSemi.HasValue)
            {
                points.Add(new TrackPoint(
                    latSemi.Value * SemicirclesToDegrees,
                    lonSemi.Value * SemicirclesToDegrees));
            }
        };

        decode.Read(fs);
        return points;
    }
}