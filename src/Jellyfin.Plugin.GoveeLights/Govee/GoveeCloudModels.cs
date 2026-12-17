using System.Text.Json;
using System.Text.Json.Serialization;

namespace Jellyfin.Plugin.GoveeLights.Govee;

/// <summary>
/// Capability names used by Govee's official Developer API.
/// </summary>
public static class GoveeCloudCapabilities
{
    /// <summary>Govee on/off capability type.</summary>
    public const string OnOff = "devices.capabilities.on_off";

    /// <summary>Govee toggle capability type.</summary>
    public const string Toggle = "devices.capabilities.toggle";

    /// <summary>Govee range capability type.</summary>
    public const string Range = "devices.capabilities.range";

    /// <summary>Govee color-setting capability type.</summary>
    public const string ColorSetting = "devices.capabilities.color_setting";

    /// <summary>Govee mode capability type.</summary>
    public const string Mode = "devices.capabilities.mode";

    /// <summary>Govee dynamic-scene capability type.</summary>
    public const string DynamicScene = "devices.capabilities.dynamic_scene";

    /// <summary>Whole-device power switch instance.</summary>
    public const string PowerSwitch = "powerSwitch";

    /// <summary>Global brightness instance.</summary>
    public const string Brightness = "brightness";

    /// <summary>Global RGB color instance.</summary>
    public const string ColorRgb = "colorRgb";

    /// <summary>Global color-temperature instance.</summary>
    public const string ColorTemperatureK = "colorTemperatureK";

    /// <summary>Main light on/off toggle (ceiling lights with backlighting).</summary>
    public const string MainLightToggle = "mainLightToggle";

    /// <summary>Background/ring light on/off toggle (ceiling lights with backlighting).</summary>
    public const string BackgroundLightToggle = "backgroundLightToggle";

    /// <summary>Fan on/off toggle.</summary>
    public const string FanToggle = "fanToggle";

    /// <summary>Fan speed mode instance.</summary>
    public const string FanSpeedMode = "fanSpeedMode";

    /// <summary>Reverse airflow toggle.</summary>
    public const string ReverseAirflowToggle = "reverseAirflowToggle";

    /// <summary>Govee Home light-scene instance.</summary>
    public const string LightScene = "lightScene";
}

/// <summary>
/// A Govee device returned by the official Developer API's device list.
/// </summary>
public sealed class GoveeCloudDevice
{
    /// <summary>Gets or sets the product model (SKU).</summary>
    [JsonPropertyName("sku")]
    public string Sku { get; set; } = string.Empty;

    /// <summary>Gets or sets the account-specific Govee device id.</summary>
    [JsonPropertyName("device")]
    public string DeviceId { get; set; } = string.Empty;

    /// <summary>Gets or sets the name assigned in Govee Home.</summary>
    [JsonPropertyName("deviceName")]
    public string? DeviceName { get; set; }

    /// <summary>Gets or sets the Govee device type.</summary>
    [JsonPropertyName("type")]
    public string? Type { get; set; }

    /// <summary>Gets or sets the capabilities advertised by Govee.</summary>
    [JsonPropertyName("capabilities")]
    public List<GoveeCloudCapability> Capabilities { get; set; } = [];

    /// <summary>Gets the display name used in the plugin's UI.</summary>
    [JsonIgnore]
    public string DisplayName => string.IsNullOrWhiteSpace(DeviceName) ? Sku : DeviceName.Trim();

    /// <summary>Gets a value indicating whether the device supports separate main and background light toggles.</summary>
    [JsonIgnore]
    public bool SupportsMainLight => Supports(GoveeCloudCapabilities.Toggle, GoveeCloudCapabilities.MainLightToggle);

    /// <summary>Gets a value indicating whether the device supports a separate background light toggle.</summary>
    [JsonIgnore]
    public bool SupportsBackgroundLight => Supports(GoveeCloudCapabilities.Toggle, GoveeCloudCapabilities.BackgroundLightToggle);

    /// <summary>Gets a value indicating whether the device supports a fan toggle.</summary>
    [JsonIgnore]
    public bool SupportsFan => Supports(GoveeCloudCapabilities.Toggle, GoveeCloudCapabilities.FanToggle);

    /// <summary>Gets a value indicating whether the device advertises Govee Home light scenes.</summary>
    [JsonIgnore]
    public bool SupportsLightScenes => Supports(GoveeCloudCapabilities.DynamicScene, GoveeCloudCapabilities.LightScene);

    /// <summary>Gets a value indicating whether the device supports a global color temperature.</summary>
    [JsonIgnore]
    public bool SupportsColorTemperature => Supports(GoveeCloudCapabilities.ColorSetting, GoveeCloudCapabilities.ColorTemperatureK);

    /// <summary>
    /// Checks whether the device advertises one capability.
    /// </summary>
    /// <param name="type">Capability type.</param>
    /// <param name="instance">Capability instance.</param>
    /// <returns><c>true</c> when the capability exists.</returns>
    public bool Supports(string type, string instance)
    {
        return Capabilities.Any(capability =>
            string.Equals(capability.Type, type, StringComparison.OrdinalIgnoreCase)
            && string.Equals(capability.Instance, instance, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// Gets the static Govee Home light scenes advertised in the device list.
    /// </summary>
    /// <returns>The advertised light scenes.</returns>
    public IEnumerable<GoveeCloudScene> GetStaticLightScenes()
    {
        foreach (var capability in Capabilities)
        {
            if (!string.Equals(capability.Type, GoveeCloudCapabilities.DynamicScene, StringComparison.OrdinalIgnoreCase)
                || !string.Equals(capability.Instance, GoveeCloudCapabilities.LightScene, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            foreach (var option in capability.Parameters?.Options ?? [])
            {
                if (option.Value.ValueKind is JsonValueKind.Undefined or JsonValueKind.Null)
                {
                    continue;
                }

                yield return new GoveeCloudScene
                {
                    Name = string.IsNullOrWhiteSpace(option.Name) ? "Scene" : option.Name.Trim(),
                    Type = capability.Type,
                    Instance = capability.Instance,
                    Value = option.Value,
                    Source = "static"
                };
            }
        }
    }
}

/// <summary>
/// One capability advertised by a Govee cloud device.
/// </summary>
public sealed class GoveeCloudCapability
{
    /// <summary>Gets or sets the capability type.</summary>
    [JsonPropertyName("type")]
    public string Type { get; set; } = string.Empty;

    /// <summary>Gets or sets the capability instance.</summary>
    [JsonPropertyName("instance")]
    public string Instance { get; set; } = string.Empty;

    /// <summary>Gets or sets the capability parameters.</summary>
    [JsonPropertyName("parameters")]
    public GoveeCloudCapabilityParameters? Parameters { get; set; }
}

/// <summary>
/// The parameter definition of a Govee capability.
/// </summary>
public sealed class GoveeCloudCapabilityParameters
{
    /// <summary>Gets or sets the value data type.</summary>
    [JsonPropertyName("dataType")]
    public string? DataType { get; set; }

    /// <summary>Gets or sets enum options.</summary>
    [JsonPropertyName("options")]
    public List<GoveeCloudCapabilityOption>? Options { get; set; }

    /// <summary>Gets or sets an integer range.</summary>
    [JsonPropertyName("range")]
    public GoveeCloudCapabilityRange? Range { get; set; }
}

/// <summary>
/// One enum option of a Govee capability.
/// </summary>
public sealed class GoveeCloudCapabilityOption
{
    /// <summary>Gets or sets the option display name.</summary>
    [JsonPropertyName("name")]
    public string? Name { get; set; }

    /// <summary>Gets or sets the option value.</summary>
    [JsonPropertyName("value")]
    public JsonElement Value { get; set; }
}

/// <summary>
/// An integer range parameter.
/// </summary>
public sealed class GoveeCloudCapabilityRange
{
    /// <summary>Gets or sets the minimum value.</summary>
    [JsonPropertyName("min")]
    public int? Min { get; set; }

    /// <summary>Gets or sets the maximum value.</summary>
    [JsonPropertyName("max")]
    public int? Max { get; set; }

    /// <summary>Gets or sets the precision.</summary>
    [JsonPropertyName("precision")]
    public int? Precision { get; set; }
}

/// <summary>
/// A Govee Home light scene returned by the official API.
/// </summary>
public sealed class GoveeCloudScene
{
    /// <summary>Gets or sets the scene display name.</summary>
    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;

    /// <summary>Gets or sets the capability type to send when activating the scene.</summary>
    [JsonPropertyName("type")]
    public string Type { get; set; } = GoveeCloudCapabilities.DynamicScene;

    /// <summary>Gets or sets the capability instance to send when activating the scene.</summary>
    [JsonPropertyName("instance")]
    public string Instance { get; set; } = GoveeCloudCapabilities.LightScene;

    /// <summary>Gets or sets the unmodified JSON value returned by Govee for this scene.</summary>
    [JsonPropertyName("value")]
    public JsonElement Value { get; set; }

    /// <summary>Gets or sets where the scene came from ("static" or "dynamic").</summary>
    [JsonPropertyName("source")]
    public string Source { get; set; } = "static";

    /// <summary>Gets the raw JSON value used in configuration and logs.</summary>
    [JsonIgnore]
    public string ValueJson => Value.GetRawText();
}

/// <summary>
/// A snapshot of the cloud-reported state of a Govee device.
/// Missing values mean that Govee's state readback does not report that capability.
/// </summary>
public sealed class GoveeCloudState
{
    /// <summary>Gets or sets the Govee device id.</summary>
    public string DeviceId { get; set; } = string.Empty;

    /// <summary>Gets or sets the Govee SKU.</summary>
    public string Sku { get; set; } = string.Empty;

    /// <summary>Gets or sets the Govee Home device name, when reported.</summary>
    public string? DeviceName { get; set; }

    /// <summary>Gets or sets whether the device reports itself online.</summary>
    public bool? Online { get; set; }

    /// <summary>Gets or sets whether the whole device is powered on.</summary>
    public bool? PowerOn { get; set; }

    /// <summary>Gets or sets the global brightness.</summary>
    public int? Brightness { get; set; }

    /// <summary>Gets or sets the global RGB value as 0xRRGGBB.</summary>
    public int? ColorRgb { get; set; }

    /// <summary>Gets or sets the global color temperature in kelvin.</summary>
    public int? ColorTemperatureK { get; set; }

    /// <summary>Gets or sets whether the main light reports on.</summary>
    public bool? MainLightOn { get; set; }

    /// <summary>Gets or sets whether the background light reports on.</summary>
    public bool? BackgroundLightOn { get; set; }

    /// <summary>Gets or sets whether the fan reports on.</summary>
    public bool? FanOn { get; set; }

    /// <summary>Gets or sets the reported fan speed, when available.</summary>
    public int? FanSpeed { get; set; }

    /// <summary>Gets or sets whether reverse airflow reports on.</summary>
    public bool? ReverseAirflowOn { get; set; }

    /// <summary>
    /// Gets the reported on/off value for one cloud power component.
    /// </summary>
    /// <param name="component">Component to inspect.</param>
    /// <returns><c>true</c>, <c>false</c>, or <c>null</c> when Govee does not report it.</returns>
    public bool? GetComponentPower(CloudPowerComponent component)
    {
        return component switch
        {
            CloudPowerComponent.MainLight => MainLightOn,
            CloudPowerComponent.BackgroundLight => BackgroundLightOn,
            CloudPowerComponent.Fan => FanOn,
            _ => null
        };
    }

    /// <summary>
    /// Gets a value indicating whether Govee reports the light off, either
    /// through the whole-device power state or a separate main-light state.
    /// </summary>
    /// <returns>
    /// <c>true</c> when a reported power state is off; <c>false</c> when it is
    /// reported on or when neither state is reported.
    /// </returns>
    public bool IsLightKnownOff()
    {
        return PowerOn == false || MainLightOn == false;
    }
}

/// <summary>
/// A separately switchable component of a Govee cloud device.
/// </summary>
public enum CloudPowerComponent
{
    /// <summary>The main light/downlight.</summary>
    MainLight,

    /// <summary>The background ring/light.</summary>
    BackgroundLight,

    /// <summary>The fan.</summary>
    Fan
}
