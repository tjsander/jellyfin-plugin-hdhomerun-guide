using MediaBrowser.Model.Plugins;

namespace Jellyfin.Plugin.HdHomeRunGuide.Configuration;

public class PluginConfiguration : BasePluginConfiguration
{
    /// <summary>Gets or sets the tuner's IP address or host name, e.g. 192.168.1.100.</summary>
    public string TunerAddress { get; set; } = string.Empty;

    /// <summary>Gets or sets how many hours of listings to request. SiliconDust usually has 36–48.</summary>
    public int HoursAhead { get; set; } = 48;

    /// <summary>Gets or sets where the XMLTV file is written. Defaults to the plugin's data folder.</summary>
    public string OutputPath { get; set; } = string.Empty;

    /// <summary>Gets or sets a value indicating whether to run Jellyfin's "Refresh Guide" task after writing the file.</summary>
    public bool TriggerGuideRefresh { get; set; } = true;
}
