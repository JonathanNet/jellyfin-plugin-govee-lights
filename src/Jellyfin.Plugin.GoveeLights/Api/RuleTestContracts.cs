using System.Text.Json.Serialization;

namespace Jellyfin.Plugin.GoveeLights.Api;

/// <summary>
/// Request body for testing one configured rule against its Govee device.
/// </summary>
public sealed class RuleTestRequest
{
    /// <summary>
    /// Gets or sets the rule fields to test.
    /// </summary>
    [JsonPropertyName("mapping")]
    public RuleTestMapping? Mapping { get; set; }
}

/// <summary>
/// The device and action fields of a rule used for a manual test.
/// </summary>
public sealed class RuleTestMapping
{
    /// <summary>Gets or sets the connection type ("lan" or "cloud").</summary>
    [JsonPropertyName("connectionType")]
    public string ConnectionType { get; set; } = string.Empty;

    /// <summary>Gets or sets the LAN device IPv4 address.</summary>
    [JsonPropertyName("deviceIp")]
    public string DeviceIp { get; set; } = string.Empty;

    /// <summary>Gets or sets the Govee cloud device id.</summary>
    [JsonPropertyName("cloudDeviceId")]
    public string CloudDeviceId { get; set; } = string.Empty;

    /// <summary>Gets or sets the Govee model (SKU).</summary>
    [JsonPropertyName("cloudSku")]
    public string CloudSku { get; set; } = string.Empty;

    /// <summary>Gets or sets the action name.</summary>
    [JsonPropertyName("action")]
    public string Action { get; set; } = string.Empty;

    /// <summary>Gets or sets the selected RGB color.</summary>
    [JsonPropertyName("colorHex")]
    public string ColorHex { get; set; } = string.Empty;

    /// <summary>Gets or sets the selected color temperature in Kelvin.</summary>
    [JsonPropertyName("colorTemperatureK")]
    public int ColorTemperatureK { get; set; }

    /// <summary>Gets or sets the selected local scene code.</summary>
    [JsonPropertyName("sceneCode")]
    public int SceneCode { get; set; }

    /// <summary>Gets or sets the cloud power restore behavior. A test always restores the previous state.</summary>
    [JsonPropertyName("cloudRestoreMode")]
    public string CloudRestoreMode { get; set; } = "previous";

    /// <summary>Gets or sets the Govee Home scene type.</summary>
    [JsonPropertyName("cloudSceneType")]
    public string CloudSceneType { get; set; } = string.Empty;

    /// <summary>Gets or sets the Govee Home scene instance.</summary>
    [JsonPropertyName("cloudSceneInstance")]
    public string CloudSceneInstance { get; set; } = string.Empty;

    /// <summary>Gets or sets the Govee Home scene value as JSON.</summary>
    [JsonPropertyName("cloudSceneValue")]
    public string CloudSceneValue { get; set; } = string.Empty;

    /// <summary>Gets or sets the Govee Home scene display name.</summary>
    [JsonPropertyName("cloudSceneName")]
    public string CloudSceneName { get; set; } = string.Empty;

    /// <summary>Gets or sets the brightness used by LAN Dim, Color, and color-temperature actions.</summary>
    [JsonPropertyName("dimBrightness")]
    public int DimBrightness { get; set; }

    /// <summary>Gets or sets the fallback brightness used when restoring.</summary>
    [JsonPropertyName("restoreBrightness")]
    public int RestoreBrightness { get; set; }

    /// <summary>Gets or sets whether the rule has a time window.</summary>
    [JsonPropertyName("timeWindowEnabled")]
    public bool TimeWindowEnabled { get; set; }

    /// <summary>Gets or sets the time-window start (HH:mm).</summary>
    [JsonPropertyName("activeFrom")]
    public string ActiveFrom { get; set; } = string.Empty;

    /// <summary>Gets or sets the time-window end (HH:mm).</summary>
    [JsonPropertyName("activeTo")]
    public string ActiveTo { get; set; } = string.Empty;

    /// <summary>Gets or sets whether the rule is marked active.</summary>
    [JsonPropertyName("enabled")]
    public bool Enabled { get; set; } = true;
}

/// <summary>
/// Result of a manual rule test.
/// </summary>
public sealed class RuleTestResult
{
    /// <summary>Gets or sets whether the rule action was applied and restored successfully.</summary>
    [JsonPropertyName("success")]
    public bool Success { get; set; }

    /// <summary>Gets or sets an optional error message.</summary>
    [JsonPropertyName("error")]
    public string? Error { get; set; }

    /// <summary>Gets or sets a stable error code for client-side localization.</summary>
    [JsonPropertyName("errorCode")]
    public string? ErrorCode { get; set; }

    /// <summary>Gets or sets how long the test action was held, in milliseconds.</summary>
    [JsonPropertyName("holdMs")]
    public int HoldMs { get; set; }

    /// <summary>Gets or sets whether the rule's time window is active right now (server local time).</summary>
    [JsonPropertyName("withinTimeWindow")]
    public bool WithinTimeWindow { get; set; }

    /// <summary>Gets or sets whether the rule is marked active.</summary>
    [JsonPropertyName("ruleEnabled")]
    public bool RuleEnabled { get; set; }

    /// <summary>Gets or sets whether the plugin is enabled.</summary>
    [JsonPropertyName("pluginEnabled")]
    public bool PluginEnabled { get; set; }
}
