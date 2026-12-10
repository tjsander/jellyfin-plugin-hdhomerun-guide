using MediaBrowser.Common.Configuration;
using MediaBrowser.Model.LiveTv;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.HdHomeRunGuide.Guide;

/// <summary>
/// Finds the HDHomeRun already set up under Jellyfin's Live TV tuners, so users don't have to type its address twice.
/// </summary>
public static class TunerDetector
{
    public const string LiveTvConfigKey = "livetv";

    /// <summary>Returns the host of the first HDHomeRun tuner Jellyfin knows about, or null.</summary>
    public static string? FindHdHomeRun(IConfigurationManager configurationManager, ILogger logger)
    {
        try
        {
            if (configurationManager.GetConfiguration(LiveTvConfigKey) is not LiveTvOptions options)
            {
                return null;
            }

            var url = options.TunerHosts?
                .FirstOrDefault(t => string.Equals(t.Type, "hdhomerun", StringComparison.OrdinalIgnoreCase)
                    && !string.IsNullOrWhiteSpace(t.Url))
                ?.Url;

            if (url is null)
            {
                return null;
            }

            return HostFromTunerUrl(url);
        }
        catch (Exception ex)
        {
            logger.LogDebug(ex, "HDHomeRun Guide: couldn't read Jellyfin's Live TV tuners");
            return null;
        }
    }

    /// <summary>
    /// Jellyfin stores a tuner as "192.168.1.100", "http://192.168.1.100" or "http://192.168.1.100/";
    /// reduce any of those to "192.168.1.100" (keeping a non-default port).
    /// </summary>
    public static string HostFromTunerUrl(string url)
    {
        url = url.Trim();
        return Uri.TryCreate(url.Contains("://", StringComparison.Ordinal) ? url : "http://" + url, UriKind.Absolute, out var uri)
            ? uri.Authority
            : url;
    }
}
