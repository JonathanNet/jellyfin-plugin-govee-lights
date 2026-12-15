using MediaBrowser.Model.Plugins;

namespace Jellyfin.Plugin.GoveeLights.Configuration;

/// <summary>
/// Plugin configuration.
/// </summary>
public class PluginConfiguration : BasePluginConfiguration
{
    /// <summary>
    /// Gets or sets a value indicating whether the plugin is enabled.
    /// </summary>
    public bool Enabled { get; set; } = true;

    /// <summary>
    /// Gets or sets the fade duration in milliseconds. Set to 0 for an instant change.
    /// </summary>
    public int FadeDurationMs { get; set; } = 800;

    /// <summary>
    /// Gets or sets how long to wait before restoring the light after playback pauses or stops.
    /// </summary>
    public int RestoreDelayMs { get; set; } = 750;

    /// <summary>
    /// Gets or sets a value indicating whether the light should be left alone when it is known to be off.
    /// </summary>
    public bool OnlyWhenLightIsOn { get; set; } = true;

    /// <summary>
    /// Gets or sets a value indicating whether the brightness from before dimming should be restored.
    /// </summary>
    public bool RestorePreviousBrightness { get; set; } = true;

    /// <summary>
    /// Gets or sets the rules that connect Jellyfin users to Govee devices.
    /// </summary>
    public List<GoveeMapping> Mappings { get; set; } = [];
}

/// <summary>
/// A single user-to-device rule.
/// </summary>
public class GoveeMapping
{
    /// <summary>
    /// Gets or sets the Jellyfin user id. Stored as a string because Jellyfin's
    /// configuration serializer receives compact 32-character ids from the web UI.
    /// </summary>
    public string UserId { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the optional Jellyfin client device id. When set, the rule only
    /// reacts to playback from this device.
    /// </summary>
    public string JellyfinDeviceId { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the friendly Jellyfin device name shown in the configuration page.
    /// </summary>
    public string JellyfinDeviceName { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the Jellyfin client application name/version shown in the configuration page.
    /// </summary>
    public string JellyfinAppName { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the IPv4 address of the Govee device.
    /// </summary>
    public string DeviceIp { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the Govee model (SKU) or a friendly device name.
    /// </summary>
    public string DeviceName { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the advanced action used while the rule is active.
    /// Supported values are "Dim" (default), "Color", "Scene", and "Off".
    /// </summary>
    public string Action { get; set; } = "Dim";

    /// <summary>
    /// Gets or sets the RGB color in #RRGGBB format used by the "Color" action.
    /// </summary>
    public string ColorHex { get; set; } = "#FFB347";

    /// <summary>
    /// Gets or sets the locally supported Govee scene code used by the "Scene" action.
    /// A value of 0 means no scene is selected.
    /// </summary>
    public int SceneCode { get; set; }

    /// <summary>
    /// Gets or sets the brightness percentage to use while playing.
    /// </summary>
    public int DimBrightness { get; set; } = 20;

    /// <summary>
    /// Gets or sets the brightness percentage to restore to when the previous brightness is unknown.
    /// </summary>
    public int RestoreBrightness { get; set; } = 100;

    /// <summary>
    /// Gets or sets a value indicating whether this rule is active.
    /// </summary>
    public bool Enabled { get; set; } = true;
}
