using System.Globalization;
using System.Net.Http.Json;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.HdHomeRunGuide.Guide;

/// <summary>
/// Talks to the HDHomeRun on the LAN and to SiliconDust's guide service.
/// </summary>
public sealed class SiliconDustClient
{
    private const string GuideEndpoint = "https://api.hdhomerun.com/api/guide";
    private const int MaxPages = 24;

    private readonly HttpClient _http;
    private readonly ILogger _logger;

    public SiliconDustClient(HttpClient http, ILogger logger)
    {
        _http = http;
        _logger = logger;
    }

    public async Task<DiscoverResponse> DiscoverAsync(string tunerAddress, CancellationToken ct)
    {
        var url = TunerUrl(tunerAddress, "discover.json");
        var result = await _http.GetFromJsonAsync(url, GuideJsonContext.Default.DiscoverResponse, ct).ConfigureAwait(false);
        if (string.IsNullOrEmpty(result?.DeviceAuth))
        {
            throw new InvalidOperationException($"{url} did not return a DeviceAuth token. Is this an HDHomeRun?");
        }

        return result;
    }

    public async Task<List<LineupChannel>> GetLineupAsync(string tunerAddress, CancellationToken ct)
    {
        var url = TunerUrl(tunerAddress, "lineup.json");
        return await _http.GetFromJsonAsync(url, GuideJsonContext.Default.ListLineupChannel, ct).ConfigureAwait(false) ?? [];
    }

    /// <summary>
    /// Pages through the guide service until <paramref name="until"/> is covered or the service runs out of data.
    /// Each request returns roughly six hours, starting at the requested time.
    /// </summary>
    public async Task<List<GuideChannel>> GetGuideAsync(string deviceAuth, DateTimeOffset from, DateTimeOffset until, CancellationToken ct)
    {
        var channels = new Dictionary<string, GuideChannel>(StringComparer.Ordinal);
        var seen = new HashSet<(string, long)>();
        var start = from.ToUnixTimeSeconds();
        var end = until.ToUnixTimeSeconds();

        for (var page = 0; page < MaxPages && start < end; page++)
        {
            var url = string.Format(
                CultureInfo.InvariantCulture,
                "{0}?DeviceAuth={1}&Start={2}",
                GuideEndpoint,
                Uri.EscapeDataString(deviceAuth),
                start);

            // Never log the URL: it carries the DeviceAuth token.
            var batch = await _http.GetFromJsonAsync(url, GuideJsonContext.Default.ListGuideChannel, ct).ConfigureAwait(false);
            if (batch is null || batch.Count == 0)
            {
                break;
            }

            var added = 0;
            foreach (var ch in batch)
            {
                if (!channels.TryGetValue(ch.GuideNumber, out var merged))
                {
                    merged = new GuideChannel
                    {
                        GuideNumber = ch.GuideNumber,
                        GuideName = ch.GuideName,
                        Affiliate = ch.Affiliate,
                        ImageURL = ch.ImageURL
                    };
                    channels[ch.GuideNumber] = merged;
                }

                foreach (var p in ch.Guide)
                {
                    // Pages overlap, so drop airings we already have.
                    if (seen.Add((ch.GuideNumber, p.StartTime)))
                    {
                        merged.Guide.Add(p);
                        added++;
                    }
                }
            }

            // Continue from the earliest point where some channel runs out, so no channel gets a gap.
            var next = batch
                .Where(c => c.Guide.Count > 0)
                .Select(c => c.Guide.Max(p => p.EndTime))
                .DefaultIfEmpty(start)
                .Min();

            _logger.LogDebug("Guide page {Page}: {Added} new airings, next start {Next}", page + 1, added, next);

            if (added == 0 || next <= start)
            {
                break;
            }

            start = next;
        }

        foreach (var ch in channels.Values)
        {
            ch.Guide.Sort((a, b) => a.StartTime.CompareTo(b.StartTime));
        }

        return channels.Values.ToList();
    }

    private static string TunerUrl(string tunerAddress, string path)
    {
        var baseUrl = tunerAddress.Trim().TrimEnd('/');
        if (!baseUrl.StartsWith("http://", StringComparison.OrdinalIgnoreCase)
            && !baseUrl.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
        {
            baseUrl = "http://" + baseUrl;
        }

        return baseUrl + "/" + path;
    }
}
