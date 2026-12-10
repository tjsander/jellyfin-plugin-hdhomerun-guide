using Jellyfin.Plugin.HdHomeRunGuide.Guide;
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
    private readonly ILogger<RefreshHdHomeRunGuideTask> _logger;

    public RefreshHdHomeRunGuideTask(
        IHttpClientFactory httpClientFactory,
        ITaskManager taskManager,
        ILogger<RefreshHdHomeRunGuideTask> logger)
    {
        _httpClientFactory = httpClientFactory;
        _taskManager = taskManager;
        _logger = logger;
    }

    public string Name => "Refresh HDHomeRun guide file";

    public string Key => "HdHomeRunGuideRefresh";

    public string Description => "Downloads listings from SiliconDust for your HDHomeRun and writes them as an XMLTV file.";

    public string Category => "Live TV";

    public async Task ExecuteAsync(IProgress<double> progress, CancellationToken cancellationToken)
    {
        var config = Plugin.Instance?.Configuration
            ?? throw new InvalidOperationException("HDHomeRun Guide plugin is not loaded.");

        if (string.IsNullOrWhiteSpace(config.TunerAddress))
        {
            _logger.LogWarning("HDHomeRun Guide: no tuner address set. Open the plugin's settings page and enter it.");
            return;
        }

        if (string.IsNullOrWhiteSpace(config.OutputPath))
        {
            throw new InvalidOperationException("HDHomeRun Guide: no output path set.");
        }

        var http = _httpClientFactory.CreateClient();
        http.Timeout = TimeSpan.FromSeconds(30);
        var client = new SiliconDustClient(http, _logger);

        progress.Report(5);
        var device = await client.DiscoverAsync(config.TunerAddress, cancellationToken).ConfigureAwait(false);
        var lineup = await client.GetLineupAsync(config.TunerAddress, cancellationToken).ConfigureAwait(false);
        _logger.LogInformation(
            "HDHomeRun Guide: found {Name} ({Id}) with {Count} channels",
            device.FriendlyName,
            device.DeviceID,
            lineup.Count);

        progress.Report(20);
        var now = DateTimeOffset.UtcNow;
        var hours = Math.Clamp(config.HoursAhead, 6, 168);
        var guide = await client.GetGuideAsync(device.DeviceAuth!, now, now.AddHours(hours), cancellationToken).ConfigureAwait(false);

        var programCount = guide.Sum(c => c.Guide.Count);
        if (programCount == 0)
        {
            // Keep the previous file rather than replacing a working guide with an empty one.
            throw new InvalidOperationException(
                "HDHomeRun Guide: SiliconDust returned no listings. The existing guide file was left unchanged.");
        }

        progress.Report(80);
        WriteAtomically(config.OutputPath, stream => XmlTvWriter.Write(stream, guide, lineup));

        var lastEnd = DateTimeOffset.FromUnixTimeSeconds(guide.Where(c => c.Guide.Count > 0).Max(c => c.Guide[^1].EndTime));
        _logger.LogInformation(
            "HDHomeRun Guide: wrote {Programs} programs on {Channels} channels to {Path}, through {LastEnd:u}",
            programCount,
            guide.Count,
            config.OutputPath,
            lastEnd);

        if (config.TriggerGuideRefresh)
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
