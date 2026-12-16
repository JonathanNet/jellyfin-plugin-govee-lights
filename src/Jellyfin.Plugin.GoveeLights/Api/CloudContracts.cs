using System.Text.Json.Serialization;

namespace Jellyfin.Plugin.GoveeLights.Api;

/// <summary>
/// Result of a Govee Cloud device-list request.
/// </summary>
public sealed class CloudDevicesResult
{
    /// <summary>Gets or sets the compatible cloud devices.</summary>
    [JsonPropertyName("devices")]
    public IReadOnlyList<CloudDeviceDto> Devices { get; set; } = [];

    /// <summary>Gets or sets an optional error message.</summary>
    [JsonPropertyName("error")]
    public string? Error { get; set; }

    /// <summary>Gets or sets a stable error code for client-side localization.</summary>
    [JsonPropertyName("errorCode")]
    public string? ErrorCode { get; set; }
}

/// <summary>
/// A Govee cloud device exposed to the configuration page.
/// </summary>
public sealed class CloudDeviceDto
{
    /// <summary>Gets or sets the Govee Developer API device id.</summary>
    [JsonPropertyName("deviceId")]
    public string DeviceId { get; set; } = string.Empty;

    /// <summary>Gets or sets the Govee model (SKU).</summary>
    [JsonPropertyName("sku")]
    public string Sku { get; set; } = string.Empty;

    /// <summary>Gets or sets the Govee Home device name.</summary>
    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;

    /// <summary>Gets or sets a value indicating whether the main light toggle is supported.</summary>
    [JsonPropertyName("supportsMainLight")]
    public bool SupportsMainLight { get; set; }

    /// <summary>Gets or sets a value indicating whether the background light toggle is supported.</summary>
    [JsonPropertyName("supportsBackgroundLight")]
    public bool SupportsBackgroundLight { get; set; }

    /// <summary>Gets or sets a value indicating whether the fan toggle is supported.</summary>
    [JsonPropertyName("supportsFan")]
    public bool SupportsFan { get; set; }

    /// <summary>Gets or sets a value indicating whether Govee Home light scenes are supported.</summary>
    [JsonPropertyName("supportsScenes")]
    public bool SupportsScenes { get; set; }

    /// <summary>Gets or sets a value indicating whether color temperature is supported.</summary>
    [JsonPropertyName("supportsColorTemperature")]
    public bool SupportsColorTemperature { get; set; }

}

/// <summary>
/// Request body for listing a device's Govee Home scenes.
/// </summary>
public sealed class CloudScenesRequest
{
    /// <summary>Gets or sets the Govee device id.</summary>
    [JsonPropertyName("deviceId")]
    public string? DeviceId { get; set; }

    /// <summary>Gets or sets the Govee model (SKU).</summary>
    [JsonPropertyName("sku")]
    public string? Sku { get; set; }

    /// <summary>Gets or sets a value indicating whether the server-side cache should be bypassed.</summary>
    [JsonPropertyName("refresh")]
    public bool Refresh { get; set; }
}

/// <summary>
/// Result of a Govee Home scene request.
/// </summary>
public sealed class CloudScenesResult
{
    /// <summary>Gets or sets the available scenes.</summary>
    [JsonPropertyName("scenes")]
    public IReadOnlyList<CloudSceneDto> Scenes { get; set; } = [];

    /// <summary>Gets or sets an optional error message.</summary>
    [JsonPropertyName("error")]
    public string? Error { get; set; }

    /// <summary>Gets or sets a stable error code for client-side localization.</summary>
    [JsonPropertyName("errorCode")]
    public string? ErrorCode { get; set; }
}

/// <summary>
/// A scene option returned to the configuration page.
/// </summary>
public sealed class CloudSceneDto
{
    /// <summary>Gets or sets a stable option key.</summary>
    [JsonPropertyName("key")]
    public string Key { get; set; } = string.Empty;

    /// <summary>Gets or sets the scene display name.</summary>
    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;

    /// <summary>Gets or sets the capability type to send to Govee.</summary>
    [JsonPropertyName("type")]
    public string Type { get; set; } = string.Empty;

    /// <summary>Gets or sets the capability instance to send to Govee.</summary>
    [JsonPropertyName("instance")]
    public string Instance { get; set; } = string.Empty;

    /// <summary>Gets or sets the unmodified JSON value returned by Govee.</summary>
    [JsonPropertyName("valueJson")]
    public string ValueJson { get; set; } = string.Empty;

    /// <summary>Gets or sets where the scene came from ("static" or "dynamic").</summary>
    [JsonPropertyName("source")]
    public string Source { get; set; } = string.Empty;
}

/// <summary>
/// Request body for testing a Govee cloud device.
/// </summary>
public sealed class CloudTestRequest
{
    /// <summary>Gets or sets the Govee device id.</summary>
    [JsonPropertyName("deviceId")]
    public string? DeviceId { get; set; }

    /// <summary>Gets or sets the Govee model (SKU).</summary>
    [JsonPropertyName("sku")]
    public string? Sku { get; set; }
}

/// <summary>
/// Result of testing a Govee cloud device.
/// </summary>
public sealed class CloudTestResult
{
    /// <summary>Gets or sets the Govee device id.</summary>
    [JsonPropertyName("deviceId")]
    public string DeviceId { get; set; } = string.Empty;

    /// <summary>Gets or sets the Govee model (SKU).</summary>
    [JsonPropertyName("sku")]
    public string Sku { get; set; } = string.Empty;

    /// <summary>Gets or sets the Govee Home device name.</summary>
    [JsonPropertyName("name")]
    public string? Name { get; set; }

    /// <summary>Gets or sets whether Govee reports the device online.</summary>
    [JsonPropertyName("online")]
    public bool? Online { get; set; }

    /// <summary>Gets or sets the whole-device power state.</summary>
    [JsonPropertyName("powerOn")]
    public bool? PowerOn { get; set; }

    /// <summary>Gets or sets the reported brightness.</summary>
    [JsonPropertyName("brightness")]
    public int? Brightness { get; set; }

    /// <summary>Gets or sets the reported main-light state.</summary>
    [JsonPropertyName("mainLightOn")]
    public bool? MainLightOn { get; set; }

    /// <summary>Gets or sets the reported background-light state.</summary>
    [JsonPropertyName("backgroundLightOn")]
    public bool? BackgroundLightOn { get; set; }

    /// <summary>Gets or sets the reported fan state.</summary>
    [JsonPropertyName("fanOn")]
    public bool? FanOn { get; set; }

    /// <summary>Gets or sets an optional error message.</summary>
    [JsonPropertyName("error")]
    public string? Error { get; set; }

    /// <summary>Gets or sets a stable error code for client-side localization.</summary>
    [JsonPropertyName("errorCode")]
    public string? ErrorCode { get; set; }
}
