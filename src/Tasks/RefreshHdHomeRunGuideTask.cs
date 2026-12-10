using Jellyfin.Plugin.HdHomeRunGuide.Guide;
using MediaBrowser.Common.Configuration;
using MediaBrowser.Model.Tasks;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.HdHomeRunGuide.Tasks;

/// <summary>
/// Downloads the HDHomeRun guide and writes it as an XMLTV file. Shows up under Dashboard → Scheduled Tasks → Live TV.
/// </summary>
public class RefreshHdHomeRunGuideTask : IScheduledTask
{
    // Key of Jellyfin's built-in "Refresh Guide" task, which re-reads guide providers.
    private const string JellyfinRefreshGuideKey = "RefreshGuide";

    private readonly IHttpClientFactory _httpClientFactory;
    private readonly ITaskManager _taskManager;
    private readonly IConfigurationManager _configurationManager;
    private readonly ILogger<RefreshHdHomeRunGuideTask> _logger;

    public RefreshHdHomeRunGuideTask(
        IHttpClientFactory httpClientFactory,
        ITaskManager taskManager,
        IConfigurationManager configurationManager,
        ILogger<RefreshHdHomeRunGuideTask> logger)
    {
        _httpClientFactory = httpClientFactory;
        _taskManager = taskManager;
        _configurationManager = configurationManager;
        _logger = logger;
    }

    public string Name => "Refresh HDHomeRun guide file";

    public string Key => "HdHomeRunGuideRefresh";

    public string Description => "Downloads listings from SiliconDust for your HDHomeRun and writes them as an XMLTV file.";

    public string Category => "Live TV";

    public async Task ExecuteAsync(IProgress<double> progress, CancellationToken cancellationToken)
    {
        var plugin = Plugin.Instance
            ?? throw new InvalidOperationException("HDHomeRun Guide plugin is not loaded.");
        var config = plugin.Configuration;
        var previous = plugin.Status;

        var address = config.TunerAddress;
        var source = "settings";
        if (string.IsNullOrWhiteSpace(address))
        {
            address = TunerDetector.FindHdHomeRun(_configurationManager, _logger);
            source = "jellyfin";
        }

        if (string.IsNullOrWhiteSpace(address))
        {
            const string message = "No tuner address. Enter one in the plugin settings, or add your HDHomeRun under Live TV → Tuner Devices.";
            _logger.LogWarning("HDHomeRun Guide: {Message}", message);
            plugin.Status = previous with { Running = false, LastAttempt = DateTimeOffset.UtcNow, Error = message, AddressSource = null };
            return;
        }

        plugin.Status = previous with { Running = true, LastAttempt = DateTimeOffset.UtcNow, AddressSource = source };

        try
        {
            var result = await BuildGuideFileAsync(address, config.HoursAhead, config.OutputPath, progress, cancellationToken)
                .ConfigureAwait(false);
            plugin.Status = result with { LastAttempt = plugin.Status.LastAttempt, AddressSource = source };
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            plugin.Status = plugin.Status with { Running = false, Error = ex.Message };
            throw;
        }
        catch (OperationCanceledException)
        {
            plugin.Status = plugin.Status with { Running = false };
            throw;
        }

        if (config.TriggerGuideRefresh)
        {
            await RunJellyfinGuideRefreshAsync().ConfigureAwait(false);
        }

        progress.Report(100);
    }

    public IEnumerable<TaskTriggerInfo> GetDefaultTriggers()
    {
        return
        [
            new TaskTriggerInfo { Type = TaskTriggerInfoType.StartupTrigger },
            new TaskTriggerInfo
            {
                Type = TaskTriggerInfoType.IntervalTrigger,
                IntervalTicks = TimeSpan.FromHours(6).Ticks
            }
        ];
    }

    private async Task<GuideStatus> BuildGuideFileAsync(
        string address,
        int hoursAhead,
        string outputPath,
        IProgress<double> progress,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(outputPath))
        {
            throw new InvalidOperationException("No output path set in the plugin settings.");
        }

        var http = _httpClientFactory.CreateClient();
        http.Timeout = TimeSpan.FromSeconds(30);
        var client = new SiliconDustClient(http, _logger);

        progress.Report(5);
        DiscoverResponse device;
        List<LineupChannel> lineup;
        try
        {
            device = await client.DiscoverAsync(address, cancellationToken).ConfigureAwait(false);
            lineup = await client.GetLineupAsync(address, cancellationToken).ConfigureAwait(false);
        }
        catch (HttpRequestException ex)
        {
            throw new InvalidOperationException($"Couldn't reach the HDHomeRun at {address}: {ex.Message}", ex);
        }
        catch (TaskCanceledException ex) when (!cancellationToken.IsCancellationRequested)
        {
            throw new InvalidOperationException($"The HDHomeRun at {address} didn't respond.", ex);
        }

        _logger.LogInformation(
            "HDHomeRun Guide: found {Name} ({Id}) at {Address} with {Count} channels",
            device.FriendlyName,
            device.DeviceID,
            address,
            lineup.Count);

        progress.Report(20);
        var now = DateTimeOffset.UtcNow;
        var hours = Math.Clamp(hoursAhead, 6, 168);
        List<GuideChannel> guide;
        try
        {
            guide = await client.GetGuideAsync(device.DeviceAuth!, now, now.AddHours(hours), cancellationToken).ConfigureAwait(false);
        }
        catch (HttpRequestException ex)
        {
            throw new InvalidOperationException($"Couldn't download listings from SiliconDust: {ex.Message}", ex);
        }

        var programCount = guide.Sum(c => c.Guide.Count);
        if (programCount == 0)
        {
            // Keep the previous file rather than replacing a working guide with an empty one.
            throw new InvalidOperationException("SiliconDust returned no listings. The existing guide file was left unchanged.");
        }

        progress.Report(80);
        WriteAtomically(outputPath, stream => XmlTvWriter.Write(stream, guide, lineup));

        var lastEnd = DateTimeOffset.FromUnixTimeSeconds(guide.Where(c => c.Guide.Count > 0).Max(c => c.Guide[^1].EndTime));
        _logger.LogInformation(
            "HDHomeRun Guide: wrote {Programs} programs on {Channels} channels to {Path}, through {LastEnd:u}",
            programCount,
            guide.Count,
            outputPath,
            lastEnd);

        return new GuideStatus
        {
            Running = false,
            LastSuccess = DateTimeOffset.UtcNow,
            TunerName = device.FriendlyName,
            Channels = guide.Count,
            Programs = programCount,
            ListingsThrough = lastEnd,
            Error = null
        };
    }

    private async Task RunJellyfinGuideRefreshAsync()
    {
        var refresh = _taskManager.ScheduledTasks.FirstOrDefault(t => t.ScheduledTask.Key == JellyfinRefreshGuideKey);
        if (refresh is null)
        {
            _logger.LogWarning("HDHomeRun Guide: couldn't find Jellyfin's Refresh Guide task to run it.");
        }
        else if (refresh.State == TaskState.Idle)
        {
            await _taskManager.Execute(refresh, new TaskOptions()).ConfigureAwait(false);
        }
    }

    // Write to a temp file and swap it in, so Jellyfin never reads a half-written guide.
    private static void WriteAtomically(string path, Action<Stream> write)
    {
        var dir = Path.GetDirectoryName(Path.GetFullPath(path))!;
        Directory.CreateDirectory(dir);
        var temp = Path.Combine(dir, Path.GetFileName(path) + ".tmp");
        using (var stream = File.Create(temp))
        {
            write(stream);
        }

        File.Move(temp, path, overwrite: true);
    }
}
