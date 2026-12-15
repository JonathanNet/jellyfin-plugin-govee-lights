using System.Text.Json.Serialization;

namespace Jellyfin.Plugin.GoveeLights.Govee;

/// <summary>
/// A Govee device that answered a LAN scan.
/// </summary>
public sealed class GoveeDeviceInfo
{
    /// <summary>
    /// Gets or sets the IPv4 address of the device.
    /// </summary>
    [JsonPropertyName("ip")]
    public string Ip { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the hardware/MAC identifier reported by the device.
    /// </summary>
    [JsonPropertyName("device")]
    public string DeviceId { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the Govee model (SKU).
    /// </summary>
    [JsonPropertyName("sku")]
    public string Sku { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the BLE hardware version.
    /// </summary>
    [JsonPropertyName("bleVersionHard")]
    public string BleVersionHard { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the BLE software version.
    /// </summary>
    [JsonPropertyName("bleVersionSoft")]
    public string BleVersionSoft { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the Wi-Fi hardware version.
    /// </summary>
    [JsonPropertyName("wifiVersionHard")]
    public string WifiVersionHard { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the Wi-Fi software version.
    /// </summary>
    [JsonPropertyName("wifiVersionSoft")]
    public string WifiVersionSoft { get; set; } = string.Empty;
}

/// <summary>
/// The last known state of a Govee device.
/// </summary>
public sealed class GoveeDeviceState
{
    /// <summary>
    /// Gets or sets a value indicating whether the device is powered on.
    /// </summary>
    [JsonPropertyName("on")]
    public bool IsOn { get; set; }

    /// <summary>
    /// Gets or sets the brightness percentage (1-100).
    /// </summary>
    [JsonPropertyName("brightness")]
    public int Brightness { get; set; }

    /// <summary>
    /// Gets or sets the RGB color reported by the device.
    /// </summary>
    [JsonPropertyName("color")]
    public GoveeColor Color { get; set; } = new();

    /// <summary>
    /// Gets or sets the color temperature in kelvin, when reported.
    /// </summary>
    [JsonPropertyName("colorTemperature")]
    public int? ColorTemperature { get; set; }
}

/// <summary>
/// An RGB color reported by or sent to a Govee device.
/// </summary>
public sealed class GoveeColor
{
    /// <summary>
    /// Gets or sets the red channel (0-255).
    /// </summary>
    [JsonPropertyName("r")]
    public int R { get; set; }

    /// <summary>
    /// Gets or sets the green channel (0-255).
    /// </summary>
    [JsonPropertyName("g")]
    public int G { get; set; }

    /// <summary>
    /// Gets or sets the blue channel (0-255).
    /// </summary>
    [JsonPropertyName("b")]
    public int B { get; set; }
}
