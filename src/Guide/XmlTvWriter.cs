using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;

namespace Jellyfin.Plugin.HdHomeRunGuide.Guide;

/// <summary>
/// Converts SiliconDust guide data to XMLTV (https://github.com/XMLTV/xmltv/blob/master/xmltv.dtd).
/// </summary>
public static partial class XmlTvWriter
{
    // Jellyfin's XMLTV provider flags programs by category. Its defaults are
    // "movie", "kids"/"children", "news" and "sports", so map SiliconDust's plural tags onto those.
    private static readonly Dictionary<string, string> CategoryAliases = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Movies"] = "Movie",
        ["Sports"] = "Sports",
        ["Kids"] = "Kids",
        ["News"] = "News",
    };

    /// <param name="guide">Channels and programs from the guide service.</param>
    /// <param name="lineup">The tuner's own lineup. Its names (e.g. "KATU") match what Jellyfin shows for the tuner's channels.</param>
    public static void Write(Stream output, IReadOnlyList<GuideChannel> guide, IReadOnlyList<LineupChannel> lineup)
    {
        var lineupNames = lineup
            .Where(c => !string.IsNullOrWhiteSpace(c.GuideName))
            .GroupBy(c => c.GuideNumber)
            .ToDictionary(g => g.Key, g => g.First().GuideName!, StringComparer.Ordinal);

        var settings = new XmlWriterSettings
        {
            Encoding = new UTF8Encoding(false),
            Indent = true,
        };

        using var xml = XmlWriter.Create(output, settings);
        xml.WriteStartDocument();
        xml.WriteDocType("tv", null, "xmltv.dtd", null);
        xml.WriteStartElement("tv");
        xml.WriteAttributeString("source-info-name", "SiliconDust HDHomeRun");
        xml.WriteAttributeString("generator-info-name", "jellyfin-plugin-hdhomerun-guide");

        var ordered = guide.OrderBy(c => ChannelSortKey(c.GuideNumber)).ToList();

        // XMLTV requires every <channel> before any <programme>.
        foreach (var ch in ordered)
        {
            xml.WriteStartElement("channel");
            xml.WriteAttributeString("id", ch.GuideNumber);

            var names = new List<string>();
            if (lineupNames.TryGetValue(ch.GuideNumber, out var lineupName))
            {
                names.Add(lineupName);
            }

            if (!string.IsNullOrWhiteSpace(ch.GuideName))
            {
                names.Add(ch.GuideName);
            }

            if (!string.IsNullOrWhiteSpace(ch.Affiliate))
            {
                names.Add(ch.GuideNumber + " " + ch.Affiliate);
            }

            names.Add(ch.GuideNumber);
            foreach (var name in names.Distinct(StringComparer.OrdinalIgnoreCase))
            {
                xml.WriteElementString("display-name", name);
            }

            if (!string.IsNullOrWhiteSpace(ch.ImageURL))
            {
                xml.WriteStartElement("icon");
                xml.WriteAttributeString("src", ch.ImageURL);
                xml.WriteEndElement();
            }

            xml.WriteElementString("lcn", ch.GuideNumber);
            xml.WriteEndElement();
        }

        foreach (var ch in ordered)
        {
            foreach (var p in ch.Guide)
            {
                WriteProgramme(xml, ch.GuideNumber, p);
            }
        }

        xml.WriteEndElement();
        xml.WriteEndDocument();
    }

    private static void WriteProgramme(XmlWriter xml, string channelId, GuideProgram p)
    {
        xml.WriteStartElement("programme");
        xml.WriteAttributeString("start", XmlTvTime(p.StartTime));
        xml.WriteAttributeString("stop", XmlTvTime(p.EndTime));
        xml.WriteAttributeString("channel", channelId);

        xml.WriteElementString("title", p.Title);
        if (!string.IsNullOrWhiteSpace(p.EpisodeTitle))
        {
            xml.WriteElementString("sub-title", p.EpisodeTitle);
        }

        if (!string.IsNullOrWhiteSpace(p.Synopsis))
        {
            xml.WriteElementString("desc", p.Synopsis);
        }

        if (p.OriginalAirdate is { } airdate)
        {
            xml.WriteElementString(
                "date",
                DateTimeOffset.FromUnixTimeSeconds(airdate).UtcDateTime.ToString("yyyyMMdd", CultureInfo.InvariantCulture));
        }

        foreach (var category in Categories(p))
        {
            xml.WriteElementString("category", category);
        }

        var image = p.PosterURL ?? p.ImageURL;
        if (!string.IsNullOrWhiteSpace(image))
        {
            xml.WriteStartElement("icon");
            xml.WriteAttributeString("src", image);
            xml.WriteEndElement();
        }

        if (!string.IsNullOrWhiteSpace(p.EpisodeNumber))
        {
            var m = SeasonEpisode().Match(p.EpisodeNumber);
            if (m.Success)
            {
                // xmltv_ns is zero-based: "season.episode.part".
                var season = int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture) - 1;
                var episode = int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture) - 1;
                WriteEpisodeNum(xml, "xmltv_ns", string.Format(CultureInfo.InvariantCulture, "{0}.{1}.", season, episode));
            }

            WriteEpisodeNum(xml, "onscreen", p.EpisodeNumber);
        }

        if (p.First == 1)
        {
            xml.WriteElementString("new", string.Empty);
        }
        else if (p.OriginalAirdate is { } original && original < p.StartTime - 86400)
        {
            xml.WriteStartElement("previously-shown");
            xml.WriteAttributeString(
                "start",
                DateTimeOffset.FromUnixTimeSeconds(original).UtcDateTime.ToString("yyyyMMdd", CultureInfo.InvariantCulture));
            xml.WriteEndElement();
        }

        xml.WriteEndElement();
    }

    private static IEnumerable<string> Categories(GuideProgram p)
    {
        var result = new List<string>();
        foreach (var tag in p.Filter ?? [])
        {
            if (CategoryAliases.TryGetValue(tag, out var alias))
            {
                result.Add(alias);
            }

            result.Add(tag);
        }

        if (p.SeriesID?.StartsWith("MV", StringComparison.Ordinal) == true)
        {
            result.Add("Movie");
        }

        return result.Distinct(StringComparer.OrdinalIgnoreCase);
    }

    private static void WriteEpisodeNum(XmlWriter xml, string system, string value)
    {
        xml.WriteStartElement("episode-num");
        xml.WriteAttributeString("system", system);
        xml.WriteString(value);
        xml.WriteEndElement();
    }

    private static string XmlTvTime(long unixSeconds)
        => DateTimeOffset.FromUnixTimeSeconds(unixSeconds).UtcDateTime.ToString("yyyyMMddHHmmss", CultureInfo.InvariantCulture) + " +0000";

    // Sort "2.1" < "2.3" < "10.1" < "41.10" numerically rather than as text.
    private static (int, int) ChannelSortKey(string number)
    {
        var parts = number.Split('.');
        var major = int.TryParse(parts[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out var a) ? a : int.MaxValue;
        var minor = parts.Length > 1 && int.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out var b) ? b : 0;
        return (major, minor);
    }

    [GeneratedRegex(@"^S(\d+)E(\d+)$", RegexOptions.IgnoreCase)]
    private static partial Regex SeasonEpisode();
}
