namespace Jellyfin.Plugin.HdHomeRunGuide.Guide;

/// <summary>
/// Result of the most recent guide refresh, shown on the settings page. Kept in memory only.
/// </summary>
public sealed record GuideStatus
{
    public bool Running { get; init; }

    public DateTimeOffset? LastAttempt { get; init; }

    public DateTimeOffset? LastSuccess { get; init; }

    public string? TunerName { get; init; }

    public int Channels { get; init; }

    public int Programs { get; init; }

    /// <summary>Gets the end of the last listing in the file.</summary>
    public DateTimeOffset? ListingsThrough { get; init; }

    /// <summary>Gets the error from the last attempt, or null if it succeeded.</summary>
    public string? Error { get; init; }

    /// <summary>Gets where the tuner address came from: "settings" or "jellyfin" (detected from Live TV tuners).</summary>
    public string? AddressSource { get; init; }
}
