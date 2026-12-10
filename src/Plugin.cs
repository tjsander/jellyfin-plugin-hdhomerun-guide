using System.Globalization;
using Jellyfin.Plugin.HdHomeRunGuide.Configuration;
using Jellyfin.Plugin.HdHomeRunGuide.Guide;
using MediaBrowser.Common.Configuration;
using MediaBrowser.Common.Plugins;
using MediaBrowser.Model.Plugins;
using MediaBrowser.Model.Serialization;

namespace Jellyfin.Plugin.HdHomeRunGuide;

/// <summary>
/// Builds an XMLTV guide file from the guide data SiliconDust serves to HDHomeRun tuners.
/// </summary>
public class Plugin : BasePlugin<PluginConfiguration>, IHasWebPages
{
    public Plugin(IApplicationPaths applicationPaths, IXmlSerializer xmlSerializer)
        : base(applicationPaths, xmlSerializer)
    {
        Instance = this;

        // Give the output file a sensible default so the settings page can show
        // the path to paste into Jellyfin's XMLTV provider.
        if (string.IsNullOrWhiteSpace(Configuration.OutputPath))
        {
            Configuration.OutputPath = Path.Combine(DataFolderPath, "guide.xml");
            SaveConfiguration();
        }
    }

    public static Plugin? Instance { get; private set; }

    /// <summary>Gets or sets the result of the most recent guide refresh.</summary>
    public GuideStatus Status { get; set; } = new();

    public override string Name => "HDHomeRun Guide";

    public override Guid Id => Guid.Parse("b1b36e63-73c3-48bf-b255-e110f7cdb698");

    public override string Description =>
        "Writes an XMLTV guide file from the free guide data SiliconDust provides to HDHomeRun tuners.";

    public IEnumerable<PluginPageInfo> GetPages()
    {
        return
        [
            new PluginPageInfo
            {
                Name = Name,
                EmbeddedResourcePath = string.Format(
                    CultureInfo.InvariantCulture,
                    "{0}.Configuration.configPage.html",
                    GetType().Namespace)
            }
        ];
    }
}
