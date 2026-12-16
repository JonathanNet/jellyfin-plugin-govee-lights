namespace Jellyfin.Plugin.GoveeLights.Services;

/// <summary>
/// Outcome of a manual rule test performed by a playback service.
/// </summary>
public sealed class RuleTestOutcome
{
    /// <summary>
    /// Gets or sets a value indicating whether the action was applied and the previous state restored.
    /// </summary>
    public bool Success { get; set; }

    /// <summary>
    /// Gets or sets a stable error code for client-side localization.
    /// </summary>
    public string? ErrorCode { get; set; }

    /// <summary>
    /// Gets or sets an optional error message.
    /// </summary>
    public string? Error { get; set; }

    /// <summary>
    /// Gets or sets how long the action was held before restoring, in milliseconds.
    /// </summary>
    public int HoldMs { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the rule's time window is active right now.
    /// </summary>
    public bool WithinTimeWindow { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the rule was marked active.
    /// </summary>
    public bool RuleEnabled { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the plugin was enabled.
    /// </summary>
    public bool PluginEnabled { get; set; }
}
