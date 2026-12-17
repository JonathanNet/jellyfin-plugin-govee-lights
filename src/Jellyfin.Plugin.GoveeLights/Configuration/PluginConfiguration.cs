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
    /// Gets or sets the optional Govee Developer API key used for cloud-only actions
    /// such as separate ceiling-fan light zones, fan power, and Govee Home scenes.
    /// The key is stored in Jellyfin's plugin configuration.
    /// </summary>
    public string CloudApiKey { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the IANA time-zone id used to evaluate rule time windows.
    /// An empty value uses the Jellyfin server's local time zone.
    /// </summary>
    public string TimeWindowTimeZone { get; set; } = string.Empty;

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
    /// Gets or sets how the Govee device is controlled.
    /// Supported values are "lan" (default) and "cloud".
    /// </summary>
    public string ConnectionType { get; set; } = "lan";

    /// <summary>
    /// Gets or sets the IPv4 address of the Govee device for LAN rules.
    /// </summary>
    public string DeviceIp { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the Govee model (SKU) or a friendly device name for LAN rules.
    /// </summary>
    public string DeviceName { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the Govee Developer API device id for cloud rules.
    /// </summary>
    public string CloudDeviceId { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the Govee model (SKU) for cloud rules.
    /// </summary>
    public string CloudSku { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the friendly Govee Home device name for cloud rules.
    /// </summary>
    public string CloudDeviceName { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the advanced action used while the rule is active.
    /// LAN actions are "Dim" (default), "Color", "ColorTemperature", "Scene", and "Off".
    /// Cloud actions are "cloudMainOff", "cloudMainOn", "cloudBackgroundOff",
    /// "cloudBackgroundOn", "cloudFanOff", "cloudFanOn", "cloudScene", and
    /// "cloudColorTemperature".
    /// </summary>
    public string Action { get; set; } = "Dim";

    /// <summary>
    /// Gets or sets the RGB color in #RRGGBB format used by the "Color" action.
    /// </summary>
    public string ColorHex { get; set; } = "#FFB347";

    /// <summary>
    /// Gets or sets the color temperature in kelvin used by the "ColorTemperature"
    /// LAN action and the "cloudColorTemperature" cloud action.
    /// </summary>
    public int ColorTemperatureK { get; set; } = 4000;

    /// <summary>
    /// Gets or sets the locally supported Govee scene code used by the "Scene" action.
    /// A value of 0 means no scene is selected.
    /// </summary>
    public int SceneCode { get; set; }

    /// <summary>
    /// Gets or sets how a cloud power action is restored after playback. Supported
    /// values are "previous" (default), "on", "off", and "none". When the previous
    /// state is not reported, "previous" falls back to the opposite of the action.
    /// </summary>
    public string CloudRestoreMode { get; set; } = "previous";

    /// <summary>
    /// Gets or sets the Govee capability type for a selected Govee Home scene.
    /// </summary>
    public string CloudSceneType { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the Govee capability instance for a selected Govee Home scene.
    /// </summary>
    public string CloudSceneInstance { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the raw JSON value Govee expects for the selected scene.
    /// </summary>
    public string CloudSceneValue { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the display name of the selected Govee Home scene.
    /// </summary>
    public string CloudSceneName { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the brightness percentage to use while playing.
    /// </summary>
    public int DimBrightness { get; set; } = 20;

    /// <summary>
    /// Gets or sets the brightness percentage to restore to when the previous brightness is unknown.
    /// </summary>
    public int RestoreBrightness { get; set; } = 100;

    /// <summary>
    /// Gets or sets a value indicating whether this rule is limited to a time-of-day window.
    /// </summary>
    public bool TimeWindowEnabled { get; set; }

    /// <summary>
    /// Gets or sets the inclusive start of the active time window in HH:mm (24-hour,
    /// using the configured time-window time zone or the server local time).
    /// </summary>
    public string ActiveFrom { get; set; } = "08:00";

    /// <summary>
    /// Gets or sets the exclusive end of the active time window in HH:mm (24-hour,
    /// using the configured time-window time zone or the server local time).
    /// A start time after the end time spans midnight. Equal start and end times mean all day.
    /// </summary>
    public string ActiveTo { get; set; } = "22:00";

    /// <summary>
    /// Gets or sets a value indicating whether this rule is active.
    /// </summary>
    public bool Enabled { get; set; } = true;
}
