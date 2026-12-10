using System.Text.Json.Serialization;

namespace Jellyfin.Plugin.HdHomeRunGuide.Guide;

// Shapes of the (undocumented) SiliconDust/HDHomeRun JSON. Unknown fields are ignored.

public sealed class DiscoverResponse
{
    public string? DeviceAuth { get; set; }

    public string? DeviceID { get; set; }

    public string? FriendlyName { get; set; }
}

public sealed class LineupChannel
{
    public string GuideNumber { get; set; } = string.Empty;

    public string? GuideName { get; set; }
}

public sealed class GuideChannel
{
    public string GuideNumber { get; set; } = string.Empty;

    public string? GuideName { get; set; }

    public string? Affiliate { get; set; }

    public string? ImageURL { get; set; }

    public List<GuideProgram> Guide { get; set; } = [];
}

public sealed class GuideProgram
{
    /// <summary>Gets or sets the start time in Unix seconds (UTC).</summary>
    public long StartTime { get; set; }

    /// <summary>Gets or sets the end time in Unix seconds (UTC).</summary>
    public long EndTime { get; set; }

    /// <summary>Gets or sets 1 when this airing is a first run.</summary>
    public int? First { get; set; }

    public string Title { get; set; } = string.Empty;

    /// <summary>Gets or sets the on-screen episode number, e.g. S05E67.</summary>
    public string? EpisodeNumber { get; set; }

    public string? EpisodeTitle { get; set; }

    public string? Synopsis { get; set; }

    /// <summary>Gets or sets the original air date in Unix seconds (UTC midnight).</summary>
    public long? OriginalAirdate { get; set; }

    public string? SeriesID { get; set; }

    public string? ImageURL { get; set; }

    public string? PosterURL { get; set; }

    /// <summary>Gets or sets genre-like tags such as Movies, News, Sports, Kids, Drama.</summary>
    public List<string>? Filter { get; set; }
}

[JsonSerializable(typeof(DiscoverResponse))]
[JsonSerializable(typeof(List<LineupChannel>))]
[JsonSerializable(typeof(List<GuideChannel>))]
public sealed partial class GuideJsonContext : JsonSerializerContext
{
}
