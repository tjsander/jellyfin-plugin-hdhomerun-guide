using System.Net;
using System.Text;
using System.Text.Json;
using System.Xml.Linq;
using Jellyfin.Plugin.HdHomeRunGuide.Guide;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace Jellyfin.Plugin.HdHomeRunGuide.Tests;

public class GuideTests
{
    private static List<GuideChannel> LoadGuide()
        => JsonSerializer.Deserialize(File.ReadAllText("Fixtures/guide.json"), GuideJsonContext.Default.ListGuideChannel)!;

    private static List<LineupChannel> LoadLineup()
        => JsonSerializer.Deserialize(File.ReadAllText("Fixtures/lineup.json"), GuideJsonContext.Default.ListLineupChannel)!;

    private static XDocument Render(List<GuideChannel> guide, List<LineupChannel> lineup)
    {
        using var ms = new MemoryStream();
        XmlTvWriter.Write(ms, guide, lineup);
        ms.Position = 0;
        return XDocument.Load(ms);
    }

    [Fact]
    public void WritesEveryChannelAndProgramme()
    {
        var guide = LoadGuide();
        var doc = Render(guide, LoadLineup());

        Assert.Equal(guide.Count, doc.Root!.Elements("channel").Count());
        Assert.Equal(guide.Sum(c => c.Guide.Count), doc.Root.Elements("programme").Count());

        // XMLTV requires all channels before any programme.
        var names = doc.Root.Elements().Select(e => e.Name.LocalName).ToList();
        Assert.True(names.LastIndexOf("channel") < names.IndexOf("programme"));
    }

    [Fact]
    public void ChannelUsesGuideNumberAsIdAndLineupNameFirst()
    {
        var doc = Render(LoadGuide(), LoadLineup());
        var katu = doc.Root!.Elements("channel").Single(c => (string?)c.Attribute("id") == "2.1");

        Assert.Equal("KATU", katu.Elements("display-name").First().Value);
        Assert.Contains(katu.Elements("display-name"), e => e.Value == "2.1");
        Assert.Equal("2.1", katu.Element("lcn")!.Value);
    }

    [Fact]
    public void ProgrammeHasUtcTimesEpisodeNumbersAndCategories()
    {
        var doc = Render(LoadGuide(), LoadLineup());
        var programmes = doc.Root!.Elements("programme").ToList();

        Assert.All(programmes, p => Assert.Matches(@"^\d{14} \+0000$", (string)p.Attribute("start")!));

        var episode = programmes.First(p => p.Elements("episode-num").Any(e => (string?)e.Attribute("system") == "onscreen"));
        var onscreen = episode.Elements("episode-num").Single(e => (string?)e.Attribute("system") == "onscreen").Value;
        var ns = episode.Elements("episode-num").Single(e => (string?)e.Attribute("system") == "xmltv_ns").Value;
        var m = System.Text.RegularExpressions.Regex.Match(onscreen, @"S(\d+)E(\d+)");
        Assert.Equal($"{int.Parse(m.Groups[1].Value) - 1}.{int.Parse(m.Groups[2].Value) - 1}.", ns);

        // SiliconDust says "Movies"; Jellyfin's default movie category is "movie".
        Assert.Contains(programmes, p => p.Elements("category").Any(c => c.Value == "Movie"));
    }

    [Fact]
    public async Task PagingMergesOverlapAndStopsWhenNothingNew()
    {
        var full = LoadGuide();
        var start = full.SelectMany(c => c.Guide).Min(p => p.StartTime);
        var mid = start + 3 * 3600;

        // Page 1: everything starting before mid. Page 2: everything (overlaps page 1). Page 3+: same again.
        string Page(long requestedStart) => JsonSerializer.Serialize(
            full.Select(c => new GuideChannel
            {
                GuideNumber = c.GuideNumber,
                GuideName = c.GuideName,
                Guide = c.Guide.Where(p => requestedStart == start ? p.StartTime < mid : p.EndTime > requestedStart).ToList()
            }).ToList(),
            GuideJsonContext.Default.ListGuideChannel);

        var calls = 0;
        var handler = new StubHandler(uri =>
        {
            calls++;
            var q = System.Web.HttpUtility.ParseQueryString(uri.Query);
            return Page(long.Parse(q["Start"]!));
        });

        var client = new SiliconDustClient(new HttpClient(handler), NullLogger.Instance);
        var result = await client.GetGuideAsync(
            "token",
            DateTimeOffset.FromUnixTimeSeconds(start),
            DateTimeOffset.FromUnixTimeSeconds(start + 48 * 3600),
            CancellationToken.None);

        Assert.Equal(full.Sum(c => c.Guide.Count), result.Sum(c => c.Guide.Count));
        Assert.All(result, c => Assert.Equal(c.Guide.OrderBy(p => p.StartTime).Select(p => p.StartTime), c.Guide.Select(p => p.StartTime)));
        Assert.InRange(calls, 2, 24);
    }

    [Theory]
    [InlineData("192.168.1.100", "192.168.1.100")]
    [InlineData("http://192.168.1.100", "192.168.1.100")]
    [InlineData("http://192.168.1.100/", "192.168.1.100")]
    [InlineData(" hdhomerun.local ", "hdhomerun.local")]
    [InlineData("http://192.168.1.100:8080", "192.168.1.100:8080")]
    public void TunerUrlReducesToHost(string url, string expected)
        => Assert.Equal(expected, TunerDetector.HostFromTunerUrl(url));

    private sealed class StubHandler(Func<Uri, string> respond) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(respond(request.RequestUri!), Encoding.UTF8, "application/json")
            });
    }
}

/// <summary>
/// Runs against a real tuner and SiliconDust. Skipped unless HDHR_TUNER is set, e.g.
/// HDHR_TUNER=192.168.1.100 dotnet test tests --filter LiveTests
/// </summary>
public class LiveTests
{
    [Fact]
    public async Task FetchesRealGuideAndWritesXmlTv()
    {
        var tuner = Environment.GetEnvironmentVariable("HDHR_TUNER");
        if (string.IsNullOrEmpty(tuner))
        {
            return;
        }

        var client = new SiliconDustClient(new HttpClient { Timeout = TimeSpan.FromSeconds(30) }, NullLogger.Instance);
        var device = await client.DiscoverAsync(tuner, CancellationToken.None);
        var lineup = await client.GetLineupAsync(tuner, CancellationToken.None);
        var now = DateTimeOffset.UtcNow;
        var guide = await client.GetGuideAsync(device.DeviceAuth!, now, now.AddHours(48), CancellationToken.None);

        Assert.NotEmpty(guide);
        var lastEnd = DateTimeOffset.FromUnixTimeSeconds(guide.Max(c => c.Guide.Count > 0 ? c.Guide[^1].EndTime : 0));
        Assert.True(lastEnd > now.AddHours(24), $"Only got listings through {lastEnd:u}");

        var outPath = Environment.GetEnvironmentVariable("HDHR_OUT") ?? Path.GetTempFileName();
        using (var fs = File.Create(outPath))
        {
            XmlTvWriter.Write(fs, guide, lineup);
        }

        var doc = XDocument.Load(outPath);
        Assert.Equal(guide.Sum(c => c.Guide.Count), doc.Root!.Elements("programme").Count());
    }
}
