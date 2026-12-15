using System.Text.Json.Serialization;
using Jellyfin.Plugin.GoveeLights.Govee;

namespace Jellyfin.Plugin.GoveeLights.Api;

/// <summary>
/// Result of a Govee device discovery request.
/// </summary>
public sealed class DeviceDiscoveryResult
{
    /// <summary>
    /// Gets or sets the devices found.
    /// </summary>
    [JsonPropertyName("devices")]
    public IReadOnlyList<GoveeDeviceInfo> Devices { get; set; } = [];

    /// <summary>
    /// Gets or sets an optional error message.
    /// </summary>
    [JsonPropertyName("error")]
    public string? Error { get; set; }

    /// <summary>
    /// Gets or sets a stable error code for client-side localization.
    /// </summary>
    [JsonPropertyName("errorCode")]
    public string? ErrorCode { get; set; }
}

/// <summary>
/// Request body for testing one Govee device.
/// </summary>
public sealed class DeviceTestRequest
{
    /// <summary>
    /// Gets or sets the device IPv4 address.
    /// </summary>
    [JsonPropertyName("ip")]
    public string? Ip { get; set; }
}

/// <summary>
/// Result of testing one Govee device.
/// </summary>
public sealed class DeviceTestResult
{
    /// <summary>
    /// Gets or sets the tested IPv4 address.
    /// </summary>
    [JsonPropertyName("ip")]
    public string Ip { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets a value indicating whether the device answered.
    /// </summary>
    [JsonPropertyName("reachable")]
    public bool Reachable { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the device reported being on.
    /// </summary>
    [JsonPropertyName("on")]
    public bool IsOn { get; set; }

    /// <summary>
    /// Gets or sets the brightness reported by the device.
    /// </summary>
    [JsonPropertyName("brightness")]
    public int? Brightness { get; set; }

    /// <summary>
    /// Gets or sets an optional error message.
    /// </summary>
    [JsonPropertyName("error")]
    public string? Error { get; set; }

    /// <summary>
    /// Gets or sets a stable error code for client-side localization.
    /// </summary>
    [JsonPropertyName("errorCode")]
    public string? ErrorCode { get; set; }
}
