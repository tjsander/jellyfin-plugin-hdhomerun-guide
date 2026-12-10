using Jellyfin.Plugin.HdHomeRunGuide.Guide;
using Jellyfin.Plugin.HdHomeRunGuide.Tasks;
using MediaBrowser.Common.Configuration;
using MediaBrowser.Model.Plugins;
using MediaBrowser.Model.Tasks;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.HdHomeRunGuide;

/// <summary>
/// Builds the guide as soon as there's a tuner to talk to, instead of waiting for the schedule:
/// when a tuner address is saved in the plugin settings, and when an HDHomeRun is added
/// under Jellyfin's Live TV tuners while the plugin has no address yet.
/// </summary>
public sealed class AutoRefreshService : IHostedService
{
    private readonly ITaskManager _taskManager;
    private readonly IConfigurationManager _configurationManager;
    private readonly ILogger<AutoRefreshService> _logger;
    private string _lastAddress = string.Empty;

    public AutoRefreshService(
        ITaskManager taskManager,
        IConfigurationManager configurationManager,
        ILogger<AutoRefreshService> logger)
    {
        _taskManager = taskManager;
        _configurationManager = configurationManager;
        _logger = logger;
    }

    public Task StartAsync(CancellationToken cancellationToken)
    {
        if (Plugin.Instance is not { } plugin)
        {
            return Task.CompletedTask;
        }

        // The scheduled task's startup trigger covers an address that's already set.
        _lastAddress = plugin.Configuration.TunerAddress;
        plugin.ConfigurationChanged += OnPluginConfigurationChanged;
        _configurationManager.NamedConfigurationUpdated += OnNamedConfigurationUpdated;
        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken)
    {
        if (Plugin.Instance is { } plugin)
        {
            plugin.ConfigurationChanged -= OnPluginConfigurationChanged;
        }

        _configurationManager.NamedConfigurationUpdated -= OnNamedConfigurationUpdated;
        return Task.CompletedTask;
    }

    private void OnPluginConfigurationChanged(object? sender, BasePluginConfiguration e)
    {
        var address = Plugin.Instance?.Configuration.TunerAddress ?? string.Empty;
        if (!string.IsNullOrWhiteSpace(address) && !string.Equals(address, _lastAddress, StringComparison.OrdinalIgnoreCase))
        {
            _logger.LogInformation("HDHomeRun Guide: tuner address set to {Address}, building guide now", address);
            QueueRefresh();
        }

        _lastAddress = address;
    }

    private void OnNamedConfigurationUpdated(object? sender, ConfigurationUpdateEventArgs e)
    {
        if (!string.Equals(e.Key, TunerDetector.LiveTvConfigKey, StringComparison.OrdinalIgnoreCase)
            || !string.IsNullOrWhiteSpace(Plugin.Instance?.Configuration.TunerAddress))
        {
            return;
        }

        var detected = TunerDetector.FindHdHomeRun(_configurationManager, _logger);
        if (detected is not null)
        {
            _logger.LogInformation("HDHomeRun Guide: HDHomeRun at {Address} added to Live TV, building guide now", detected);
            QueueRefresh();
        }
    }

    private void QueueRefresh()
    {
        try
        {
            _taskManager.QueueScheduledTask<RefreshHdHomeRunGuideTask>();
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "HDHomeRun Guide: couldn't queue a guide refresh");
        }
    }
}
