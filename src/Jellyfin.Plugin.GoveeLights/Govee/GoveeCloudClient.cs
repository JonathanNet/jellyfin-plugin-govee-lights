using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.GoveeLights.Govee;

/// <summary>
/// Client for Govee's official Developer API. It is used only for cloud-only
/// actions such as H1310 main/background light and fan power, and Govee Home
/// scenes. The LAN client remains the default for brightness, color and local
/// scenes.
/// </summary>
public sealed class GoveeCloudClient : IDisposable
{
    private const string DefaultBaseUrl = "https://openapi.api.govee.com/router/api/v1/";
    private const string BaseUrlOverrideEnvironmentVariable = "GOVEE_CLOUD_API_BASE_URL";
    private const string OnlineCapabilityType = "devices.capabilities.online";

    private static readonly TimeSpan DeviceCacheLifetime = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan SceneCacheLifetime = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan StateCacheLifetime = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan ControlSpacing = TimeSpan.FromMilliseconds(550);
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    private readonly ILogger<GoveeCloudClient> _logger;
    private readonly HttpClient _httpClient;
    private readonly Uri _baseUri;
    private readonly object _cacheSync = new();
    private readonly object _controlSync = new();
    private readonly Dictionary<string, (DateTimeOffset FetchedAt, List<GoveeCloudScene> Scenes)> _sceneCache = new(StringComparer.Ordinal);
    private readonly Dictionary<string, (DateTimeOffset FetchedAt, GoveeCloudState State)> _stateCache = new(StringComparer.Ordinal);
    private readonly Dictionary<string, DateTimeOffset> _lastControlAt = new(StringComparer.OrdinalIgnoreCase);

    private List<GoveeCloudDevice> _deviceCache = [];
    private DateTimeOffset _deviceCacheFetchedAt = DateTimeOffset.MinValue;
    private string _deviceCacheKeyHash = string.Empty;
    private bool _disposed;

    /// <summary>
    /// Initializes a new instance of the <see cref="GoveeCloudClient"/> class.
    /// </summary>
    /// <param name="logger">Logger instance.</param>
    public GoveeCloudClient(ILogger<GoveeCloudClient> logger)
    {
        _logger = logger;
        _baseUri = ResolveBaseUri();
        _httpClient = new HttpClient
        {
            Timeout = TimeSpan.FromSeconds(20)
        };
    }

    /// <summary>
    /// Gets the devices available to the supplied Govee API key.
    /// </summary>
    /// <param name="apiKey">Govee Developer API key.</param>
    /// <param name="forceRefresh">Bypass the short-lived local device cache.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The devices returned by Govee.</returns>
    public async Task<IReadOnlyList<GoveeCloudDevice>> GetDevicesAsync(
        string apiKey,
        bool forceRefresh,
        CancellationToken cancellationToken)
    {
        ThrowIfDisposed();

        var key = NormalizeApiKey(apiKey);
        var keyHash = ComputeKeyHash(key);

        lock (_cacheSync)
        {
            if (!forceRefresh
                && string.Equals(_deviceCacheKeyHash, keyHash, StringComparison.Ordinal)
                && DateTimeOffset.UtcNow - _deviceCacheFetchedAt < DeviceCacheLifetime)
            {
                return _deviceCache.ToArray();
            }
        }

        using var document = await SendGetAsync("user/devices", key, cancellationToken).ConfigureAwait(false);

        if (!document.RootElement.TryGetProperty("data", out var dataElement)
            || dataElement.ValueKind != JsonValueKind.Array)
        {
            throw new GoveeCloudException(
                "cloud_error",
                "Govee Cloud returned an unexpected device list.");
        }

        var devices = JsonSerializer.Deserialize<List<GoveeCloudDevice>>(dataElement.GetRawText(), JsonOptions) ?? [];
        var cleanDevices = devices
            .Where(device =>
                !string.IsNullOrWhiteSpace(device.DeviceId)
                && !string.IsNullOrWhiteSpace(device.Sku))
            .ToList();

        lock (_cacheSync)
        {
            _deviceCache = cleanDevices;
            _deviceCacheFetchedAt = DateTimeOffset.UtcNow;
            _deviceCacheKeyHash = keyHash;
            _sceneCache.Clear();
            _stateCache.Clear();
        }

        return cleanDevices.ToArray();
    }

    /// <summary>
    /// Gets the Govee Home light scenes available for a device. Static scenes
    /// from the device list and dynamic scenes from Govee's scene endpoint are
    /// merged and deduplicated.
    /// </summary>
    /// <param name="apiKey">Govee Developer API key.</param>
    /// <param name="sku">Govee model (SKU).</param>
    /// <param name="deviceId">Govee Developer API device id.</param>
    /// <param name="forceRefresh">Bypass the local scene cache.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The scenes returned by Govee.</returns>
    public async Task<IReadOnlyList<GoveeCloudScene>> GetScenesAsync(
        string apiKey,
        string sku,
        string deviceId,
        bool forceRefresh,
        CancellationToken cancellationToken)
    {
        ThrowIfDisposed();

        var key = NormalizeApiKey(apiKey);
        var model = RequireDeviceText(sku, "SKU");
        var device = RequireDeviceText(deviceId, "device id");
        var keyHash = ComputeKeyHash(key);
        var cacheKey = keyHash + "|" + device;

        lock (_cacheSync)
        {
            if (!forceRefresh
                && _sceneCache.TryGetValue(cacheKey, out var cached)
                && DateTimeOffset.UtcNow - cached.FetchedAt < SceneCacheLifetime)
            {
                return cached.Scenes.ToArray();
            }
        }

        var devices = await GetDevicesAsync(key, false, cancellationToken).ConfigureAwait(false);
        var cloudDevice = devices.FirstOrDefault(candidate =>
            string.Equals(candidate.DeviceId, device, StringComparison.OrdinalIgnoreCase));
        var scenes = new List<GoveeCloudScene>();

        if (cloudDevice is not null)
        {
            scenes.AddRange(cloudDevice.GetStaticLightScenes());
        }

        using var document = await SendPostAsync(
            "device/scenes",
            key,
            new Dictionary<string, object?>
            {
                ["sku"] = model,
                ["device"] = device
            },
            cancellationToken).ConfigureAwait(false);

        if (document.RootElement.TryGetProperty("payload", out var payloadElement)
            && payloadElement.ValueKind == JsonValueKind.Object
            && payloadElement.TryGetProperty("capabilities", out var capabilitiesElement)
            && capabilitiesElement.ValueKind == JsonValueKind.Array)
        {
            foreach (var capability in ReadCapabilities(capabilitiesElement))
            {
                if (!string.Equals(
                        capability.Instance,
                        GoveeCloudCapabilities.LightScene,
                        StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                foreach (var option in capability.Parameters?.Options ?? [])
                {
                    if (option.Value.ValueKind is JsonValueKind.Undefined or JsonValueKind.Null)
                    {
                        continue;
                    }

                    scenes.Add(new GoveeCloudScene
                    {
                        Name = string.IsNullOrWhiteSpace(option.Name) ? "Scene" : option.Name.Trim(),
                        Type = capability.Type,
                        Instance = capability.Instance,
                        Value = option.Value,
                        Source = "dynamic"
                    });
                }
            }
        }

        var uniqueScenes = new List<GoveeCloudScene>();
        var seen = new HashSet<string>(StringComparer.Ordinal);

        foreach (var scene in scenes)
        {
            var identity = scene.Type + "|" + scene.Instance + "|" + scene.ValueJson;

            if (seen.Add(identity))
            {
                uniqueScenes.Add(scene);
            }
        }

        lock (_cacheSync)
        {
            _sceneCache[cacheKey] = (DateTimeOffset.UtcNow, uniqueScenes);
        }

        return uniqueScenes.ToArray();
    }

    /// <summary>
    /// Gets the current state Govee reports for a device.
    /// </summary>
    /// <param name="apiKey">Govee Developer API key.</param>
    /// <param name="sku">Govee model (SKU).</param>
    /// <param name="deviceId">Govee Developer API device id.</param>
    /// <param name="forceRefresh">Bypass the two-second state cache.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The reported state; unsupported fields are <c>null</c>.</returns>
    public async Task<GoveeCloudState> GetStateAsync(
        string apiKey,
        string sku,
        string deviceId,
        bool forceRefresh,
        CancellationToken cancellationToken)
    {
        ThrowIfDisposed();

        var key = NormalizeApiKey(apiKey);
        var model = RequireDeviceText(sku, "SKU");
        var device = RequireDeviceText(deviceId, "device id");
        var cacheKey = ComputeKeyHash(key) + "|" + device;

        lock (_cacheSync)
        {
            if (!forceRefresh
                && _stateCache.TryGetValue(cacheKey, out var cached)
                && DateTimeOffset.UtcNow - cached.FetchedAt < StateCacheLifetime)
            {
                return cached.State;
            }
        }

        using var document = await SendPostAsync(
            "device/state",
            key,
            new Dictionary<string, object?>
            {
                ["sku"] = model,
                ["device"] = device
            },
            cancellationToken).ConfigureAwait(false);

        if (!document.RootElement.TryGetProperty("payload", out var payloadElement)
            || payloadElement.ValueKind != JsonValueKind.Object)
        {
            throw new GoveeCloudException(
                "cloud_error",
                "Govee Cloud returned an unexpected device state.");
        }

        var state = new GoveeCloudState
        {
            DeviceId = device,
            Sku = model
        };

        if (payloadElement.TryGetProperty("deviceName", out var nameElement)
            && nameElement.ValueKind == JsonValueKind.String)
        {
            state.DeviceName = nameElement.GetString();
        }

        if (payloadElement.TryGetProperty("capabilities", out var capabilitiesElement)
            && capabilitiesElement.ValueKind == JsonValueKind.Array)
        {
            ApplyStateCapabilities(capabilitiesElement, state);
        }

        lock (_cacheSync)
        {
            _stateCache[cacheKey] = (DateTimeOffset.UtcNow, state);
        }

        return state;
    }

    /// <summary>
    /// Sets one of the separate cloud power toggles, such as the H1310 main
    /// light, background ring, or fan.
    /// </summary>
    /// <param name="apiKey">Govee Developer API key.</param>
    /// <param name="sku">Govee model (SKU).</param>
    /// <param name="deviceId">Govee Developer API device id.</param>
    /// <param name="component">Component to control.</param>
    /// <param name="on">Whether the component should be on.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A task representing the request.</returns>
    public async Task SetComponentPowerAsync(
        string apiKey,
        string sku,
        string deviceId,
        CloudPowerComponent component,
        bool on,
        CancellationToken cancellationToken)
    {
        var instance = component switch
        {
            CloudPowerComponent.MainLight => GoveeCloudCapabilities.MainLightToggle,
            CloudPowerComponent.BackgroundLight => GoveeCloudCapabilities.BackgroundLightToggle,
            CloudPowerComponent.Fan => GoveeCloudCapabilities.FanToggle,
            _ => throw new GoveeCloudException("cloud_error", "Unsupported Govee cloud component.")
        };

        await SendControlAsync(
            apiKey,
            sku,
            deviceId,
            GoveeCloudCapabilities.Toggle,
            instance,
            on ? 1 : 0,
            cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Sets the whole-device power state.
    /// </summary>
    /// <param name="apiKey">Govee Developer API key.</param>
    /// <param name="sku">Govee model (SKU).</param>
    /// <param name="deviceId">Govee Developer API device id.</param>
    /// <param name="on">Whether the device should be on.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A task representing the request.</returns>
    public async Task SetPowerSwitchAsync(
        string apiKey,
        string sku,
        string deviceId,
        bool on,
        CancellationToken cancellationToken)
    {
        await SendControlAsync(
            apiKey,
            sku,
            deviceId,
            GoveeCloudCapabilities.OnOff,
            GoveeCloudCapabilities.PowerSwitch,
            on ? 1 : 0,
            cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Sets the global brightness.
    /// </summary>
    /// <param name="apiKey">Govee Developer API key.</param>
    /// <param name="sku">Govee model (SKU).</param>
    /// <param name="deviceId">Govee Developer API device id.</param>
    /// <param name="brightness">Brightness percentage (1-100).</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A task representing the request.</returns>
    public async Task SetBrightnessAsync(
        string apiKey,
        string sku,
        string deviceId,
        int brightness,
        CancellationToken cancellationToken)
    {
        await SendControlAsync(
            apiKey,
            sku,
            deviceId,
            GoveeCloudCapabilities.Range,
            GoveeCloudCapabilities.Brightness,
            Math.Clamp(brightness, 1, 100),
            cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Sets the global RGB color.
    /// </summary>
    /// <param name="apiKey">Govee Developer API key.</param>
    /// <param name="sku">Govee model (SKU).</param>
    /// <param name="deviceId">Govee Developer API device id.</param>
    /// <param name="rgb">Packed 0xRRGGBB color value.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A task representing the request.</returns>
    public async Task SetColorRgbAsync(
        string apiKey,
        string sku,
        string deviceId,
        int rgb,
        CancellationToken cancellationToken)
    {
        await SendControlAsync(
            apiKey,
            sku,
            deviceId,
            GoveeCloudCapabilities.ColorSetting,
            GoveeCloudCapabilities.ColorRgb,
            Math.Clamp(rgb, 0, 16777215),
            cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Sets the global white color temperature.
    /// </summary>
    /// <param name="apiKey">Govee Developer API key.</param>
    /// <param name="sku">Govee model (SKU).</param>
    /// <param name="deviceId">Govee Developer API device id.</param>
    /// <param name="kelvin">Color temperature in kelvin.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A task representing the request.</returns>
    public async Task SetColorTemperatureAsync(
        string apiKey,
        string sku,
        string deviceId,
        int kelvin,
        CancellationToken cancellationToken)
    {
        await SendControlAsync(
            apiKey,
            sku,
            deviceId,
            GoveeCloudCapabilities.ColorSetting,
            GoveeCloudCapabilities.ColorTemperatureK,
            kelvin,
            cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Activates a scene using the type, instance and value returned by Govee.
    /// </summary>
    /// <param name="apiKey">Govee Developer API key.</param>
    /// <param name="sku">Govee model (SKU).</param>
    /// <param name="deviceId">Govee Developer API device id.</param>
    /// <param name="sceneType">Capability type supplied by Govee for the scene.</param>
    /// <param name="sceneInstance">Capability instance supplied by Govee for the scene.</param>
    /// <param name="sceneValue">Unmodified JSON value supplied by Govee for the scene.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A task representing the request.</returns>
    public async Task ActivateSceneAsync(
        string apiKey,
        string sku,
        string deviceId,
        string sceneType,
        string sceneInstance,
        JsonElement sceneValue,
        CancellationToken cancellationToken)
    {
        var type = RequireDeviceText(sceneType, "scene type");
        var instance = RequireDeviceText(sceneInstance, "scene instance");

        if (sceneValue.ValueKind is JsonValueKind.Undefined or JsonValueKind.Null)
        {
            throw new GoveeCloudException(
                "cloud_error",
                "The selected Govee scene has no value.");
        }

        await SendControlAsync(
            apiKey,
            sku,
            deviceId,
            type,
            instance,
            sceneValue,
            cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _httpClient.Dispose();
        GC.SuppressFinalize(this);
    }

    private static string NormalizeApiKey(string? apiKey)
    {
        if (string.IsNullOrWhiteSpace(apiKey))
        {
            throw new GoveeCloudException(
                "no_api_key",
                "A Govee Developer API key is required for cloud actions.");
        }

        return apiKey.Trim();
    }

    private static string RequireDeviceText(string? value, string description)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new GoveeCloudException(
                "invalid_device",
                $"A Govee cloud {description} is required.");
        }

        return value.Trim();
    }

    private static string ComputeKeyHash(string apiKey)
    {
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(apiKey)));
    }

    private static List<GoveeCloudCapability> ReadCapabilities(JsonElement capabilitiesElement)
    {
        return JsonSerializer.Deserialize<List<GoveeCloudCapability>>(capabilitiesElement.GetRawText(), JsonOptions) ?? [];
    }

    private static void ApplyStateCapabilities(JsonElement capabilitiesElement, GoveeCloudState state)
    {
        foreach (var capabilityElement in capabilitiesElement.EnumerateArray())
        {
            if (capabilityElement.ValueKind != JsonValueKind.Object
                || !TryGetString(capabilityElement, "type", out var type)
                || !TryGetString(capabilityElement, "instance", out var instance)
                || !capabilityElement.TryGetProperty("state", out var stateElement)
                || stateElement.ValueKind != JsonValueKind.Object
                || !stateElement.TryGetProperty("value", out var valueElement))
            {
                continue;
            }

            if (string.Equals(type, OnlineCapabilityType, StringComparison.OrdinalIgnoreCase)
                && string.Equals(instance, "online", StringComparison.OrdinalIgnoreCase))
            {
                state.Online = ReadBool(valueElement);
            }
            else if (string.Equals(type, GoveeCloudCapabilities.OnOff, StringComparison.OrdinalIgnoreCase)
                && string.Equals(instance, GoveeCloudCapabilities.PowerSwitch, StringComparison.OrdinalIgnoreCase))
            {
                state.PowerOn = ReadBool(valueElement);
            }
            else if (string.Equals(type, GoveeCloudCapabilities.Range, StringComparison.OrdinalIgnoreCase)
                && string.Equals(instance, GoveeCloudCapabilities.Brightness, StringComparison.OrdinalIgnoreCase))
            {
                state.Brightness = ReadInt(valueElement);
            }
            else if (string.Equals(type, GoveeCloudCapabilities.ColorSetting, StringComparison.OrdinalIgnoreCase)
                && string.Equals(instance, GoveeCloudCapabilities.ColorRgb, StringComparison.OrdinalIgnoreCase))
            {
                state.ColorRgb = ReadInt(valueElement);
            }
            else if (string.Equals(type, GoveeCloudCapabilities.ColorSetting, StringComparison.OrdinalIgnoreCase)
                && string.Equals(instance, GoveeCloudCapabilities.ColorTemperatureK, StringComparison.OrdinalIgnoreCase))
            {
                state.ColorTemperatureK = ReadInt(valueElement);
            }
            else if (string.Equals(type, GoveeCloudCapabilities.Toggle, StringComparison.OrdinalIgnoreCase))
            {
                var toggleValue = ReadBool(valueElement);

                if (string.Equals(instance, GoveeCloudCapabilities.MainLightToggle, StringComparison.OrdinalIgnoreCase))
                {
                    state.MainLightOn = toggleValue;
                }
                else if (string.Equals(instance, GoveeCloudCapabilities.BackgroundLightToggle, StringComparison.OrdinalIgnoreCase))
                {
                    state.BackgroundLightOn = toggleValue;
                }
                else if (string.Equals(instance, GoveeCloudCapabilities.FanToggle, StringComparison.OrdinalIgnoreCase))
                {
                    state.FanOn = toggleValue;
                }
                else if (string.Equals(instance, GoveeCloudCapabilities.ReverseAirflowToggle, StringComparison.OrdinalIgnoreCase))
                {
                    state.ReverseAirflowOn = toggleValue;
                }
            }
            else if (string.Equals(type, GoveeCloudCapabilities.Mode, StringComparison.OrdinalIgnoreCase)
                && string.Equals(instance, GoveeCloudCapabilities.FanSpeedMode, StringComparison.OrdinalIgnoreCase))
            {
                state.FanSpeed = ReadInt(valueElement);
            }
        }
    }

    private static bool TryGetString(JsonElement element, string name, out string value)
    {
        value = string.Empty;

        if (!element.TryGetProperty(name, out var property) || property.ValueKind != JsonValueKind.String)
        {
            return false;
        }

        var text = property.GetString();
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        value = text;
        return true;
    }

    private static bool? ReadBool(JsonElement valueElement)
    {
        return valueElement.ValueKind switch
        {
            JsonValueKind.True => true,
            JsonValueKind.False => false,
            JsonValueKind.Number when valueElement.TryGetInt32(out var number) => number != 0,
            JsonValueKind.String => ParseBoolString(valueElement.GetString()),
            _ => null
        };
    }

    private static bool? ParseBoolString(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        if (string.Equals(text, "true", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        if (string.Equals(text, "false", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        return int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var number)
            ? number != 0
            : null;
    }

    private static int? ReadInt(JsonElement valueElement)
    {
        if (valueElement.ValueKind == JsonValueKind.Number && valueElement.TryGetInt32(out var number))
        {
            return number;
        }

        if (valueElement.ValueKind == JsonValueKind.String
            && int.TryParse(valueElement.GetString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed))
        {
            return parsed;
        }

        return null;
    }

    private Uri ResolveBaseUri()
    {
        var configured = Environment.GetEnvironmentVariable(BaseUrlOverrideEnvironmentVariable);
        var useOverride = !string.IsNullOrWhiteSpace(configured);
        var text = useOverride ? configured!.Trim() : DefaultBaseUrl;

        if (!text.EndsWith('/'))
        {
            text += "/";
        }

        if (Uri.TryCreate(text, UriKind.Absolute, out var uri))
        {
            if (useOverride)
            {
                _logger.LogDebug("Using Govee Cloud API base URL override {BaseUrl}.", uri);
            }

            return uri;
        }

        _logger.LogWarning(
            "Ignoring invalid {Variable} value; using the official Govee Cloud API base URL.",
            BaseUrlOverrideEnvironmentVariable);
        return new Uri(DefaultBaseUrl, UriKind.Absolute);
    }

    private async Task<JsonDocument> SendGetAsync(
        string relativePath,
        string apiKey,
        CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri(_baseUri, relativePath));
        request.Headers.TryAddWithoutValidation("Govee-API-Key", apiKey);
        return await SendForJsonAsync(request, cancellationToken).ConfigureAwait(false);
    }

    private async Task<JsonDocument> SendPostAsync(
        string relativePath,
        string apiKey,
        object payload,
        CancellationToken cancellationToken)
    {
        var envelope = new Dictionary<string, object?>
        {
            ["requestId"] = Guid.NewGuid().ToString("D", CultureInfo.InvariantCulture),
            ["payload"] = payload
        };

        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(_baseUri, relativePath))
        {
            Content = new StringContent(
                JsonSerializer.Serialize(envelope),
                Encoding.UTF8,
                "application/json")
        };
        request.Headers.TryAddWithoutValidation("Govee-API-Key", apiKey);
        return await SendForJsonAsync(request, cancellationToken).ConfigureAwait(false);
    }

    private async Task<JsonDocument> SendForJsonAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        try
        {
            return await SendForJsonCoreAsync(request, cancellationToken).ConfigureAwait(false);
        }
        catch (GoveeCloudException)
        {
            throw;
        }
        catch (OperationCanceledException ex) when (!cancellationToken.IsCancellationRequested)
        {
            throw new GoveeCloudException(
                "cloud_unreachable",
                "The request to Govee Cloud timed out. Check the server's internet connection.",
                innerException: ex);
        }
        catch (HttpRequestException ex)
        {
            throw new GoveeCloudException(
                "cloud_unreachable",
                "Could not reach Govee Cloud. Check the server's internet connection.",
                innerException: ex);
        }
        catch (IOException ex)
        {
            throw new GoveeCloudException(
                "cloud_unreachable",
                "The connection to Govee Cloud was interrupted. Check the server's internet connection.",
                innerException: ex);
        }
    }

    private async Task<JsonDocument> SendForJsonCoreAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        using var response = await _httpClient.SendAsync(
            request,
            HttpCompletionOption.ResponseHeadersRead,
            cancellationToken).ConfigureAwait(false);

        var body = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);

        if (!response.IsSuccessStatusCode)
        {
            if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
            {
                throw new GoveeCloudException(
                    "invalid_api_key",
                    "Govee Cloud rejected the API key.");
            }

            if (response.StatusCode == HttpStatusCode.TooManyRequests)
            {
                throw CreateRateLimitException(response, body);
            }

            var message = ExtractApiMessage(body);
            throw new GoveeCloudException(
                "cloud_error",
                message is null
                    ? $"Govee Cloud rejected the request (HTTP {(int)response.StatusCode})."
                    : $"Govee Cloud rejected the request (HTTP {(int)response.StatusCode}): {message}");
        }

        if (string.IsNullOrWhiteSpace(body))
        {
            throw new GoveeCloudException(
                "cloud_error",
                "Govee Cloud returned an empty response.");
        }

        JsonDocument document;

        try
        {
            document = JsonDocument.Parse(body);
        }
        catch (JsonException ex)
        {
            throw new GoveeCloudException(
                "cloud_error",
                "Govee Cloud returned invalid JSON.",
                innerException: ex);
        }

        try
        {
            if (document.RootElement.ValueKind != JsonValueKind.Object
                || !TryReadResponseCode(document.RootElement, out var code))
            {
                throw new GoveeCloudException(
                    "cloud_error",
                    "Govee Cloud returned an unexpected response.");
            }

            if (code != 200)
            {
                var message = ExtractMessage(document.RootElement);

                if (code == 401 || code == 403)
                {
                    throw new GoveeCloudException(
                        "invalid_api_key",
                        "Govee Cloud rejected the API key.");
                }

                if (code == 429)
                {
                    throw new GoveeCloudException(
                        "rate_limited",
                        message ?? "Govee Cloud rate limit exceeded.");
                }

                throw new GoveeCloudException(
                    "cloud_error",
                    message is null
                        ? $"Govee Cloud returned error {code}."
                        : $"Govee Cloud returned error {code}: {message}");
            }

            if (TryGetControlFailure(document.RootElement, out var controlFailure))
            {
                throw new GoveeCloudException(
                    "cloud_error",
                    controlFailure is null
                        ? "Govee Cloud rejected the control command."
                        : $"Govee Cloud rejected the control command: {controlFailure}");
            }

            return document;
        }
        catch
        {
            document.Dispose();
            throw;
        }
    }

    private static bool TryReadResponseCode(JsonElement root, out int code)
    {
        code = 0;

        if (!root.TryGetProperty("code", out var codeElement))
        {
            return false;
        }

        if (codeElement.ValueKind == JsonValueKind.Number)
        {
            return codeElement.TryGetInt32(out code);
        }

        return codeElement.ValueKind == JsonValueKind.String
            && int.TryParse(
                codeElement.GetString(),
                NumberStyles.Integer,
                CultureInfo.InvariantCulture,
                out code);
    }

    private static bool TryGetControlFailure(JsonElement root, out string? message)
    {
        message = null;

        JsonElement capability;

        if (root.TryGetProperty("capability", out var topLevel)
            && topLevel.ValueKind == JsonValueKind.Object)
        {
            capability = topLevel;
        }
        else if (root.TryGetProperty("payload", out var payload)
            && payload.ValueKind == JsonValueKind.Object
            && payload.TryGetProperty("capability", out var nested)
            && nested.ValueKind == JsonValueKind.Object)
        {
            capability = nested;
        }
        else
        {
            return false;
        }

        if (!capability.TryGetProperty("state", out var state)
            || state.ValueKind != JsonValueKind.Object
            || !state.TryGetProperty("status", out var statusElement)
            || statusElement.ValueKind != JsonValueKind.String
            || !string.Equals(
                statusElement.GetString(),
                "failure",
                StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        foreach (var propertyName in new[] { "errorMsg", "message", "msg" })
        {
            if (state.TryGetProperty(propertyName, out var propertyValue)
                && propertyValue.ValueKind == JsonValueKind.String
                && !string.IsNullOrWhiteSpace(propertyValue.GetString()))
            {
                message = propertyValue.GetString();
                return true;
            }
        }

        message = ExtractMessage(root) ?? ExtractMessage(capability);

        if (string.Equals(message, "success", StringComparison.OrdinalIgnoreCase))
        {
            message = null;
        }

        return true;
    }

    private static string? ExtractApiMessage(string body)
    {
        if (string.IsNullOrWhiteSpace(body))
        {
            return null;
        }

        try
        {
            using var document = JsonDocument.Parse(body);
            return ExtractMessage(document.RootElement);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static string? ExtractMessage(JsonElement root)
    {
        if (root.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        if (root.TryGetProperty("message", out var messageElement)
            && messageElement.ValueKind == JsonValueKind.String
            && !string.IsNullOrWhiteSpace(messageElement.GetString()))
        {
            return messageElement.GetString();
        }

        if (root.TryGetProperty("msg", out var msgElement)
            && msgElement.ValueKind == JsonValueKind.String
            && !string.IsNullOrWhiteSpace(msgElement.GetString()))
        {
            return msgElement.GetString();
        }

        return null;
    }

    private static GoveeCloudException CreateRateLimitException(HttpResponseMessage response, string body)
    {
        var retryAfter = GetRetryAfter(response);
        var message = ExtractApiMessage(body) ?? "Govee Cloud rate limit exceeded.";
        return new GoveeCloudException("rate_limited", message, retryAfter);
    }

    private static TimeSpan? GetRetryAfter(HttpResponseMessage response)
    {
        var retryAfter = response.Headers.RetryAfter;
        TimeSpan? delay = null;

        if (retryAfter is not null)
        {
            if (retryAfter.Delta.HasValue)
            {
                delay = retryAfter.Delta.Value;
            }
            else if (retryAfter.Date.HasValue)
            {
                delay = retryAfter.Date.Value - DateTimeOffset.UtcNow;
            }
        }

        if (!delay.HasValue
            && response.Headers.TryGetValues("Retry-After", out var rawValues))
        {
            var raw = rawValues.FirstOrDefault();

            if (!string.IsNullOrWhiteSpace(raw)
                && int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out var seconds))
            {
                delay = TimeSpan.FromSeconds(seconds);
            }
        }

        if (delay.HasValue && delay.Value < TimeSpan.Zero)
        {
            return TimeSpan.Zero;
        }

        return delay;
    }

    private async Task SendControlAsync(
        string apiKey,
        string sku,
        string deviceId,
        string capabilityType,
        string instance,
        object value,
        CancellationToken cancellationToken)
    {
        var key = NormalizeApiKey(apiKey);
        var model = RequireDeviceText(sku, "SKU");
        var device = RequireDeviceText(deviceId, "device id");
        var type = RequireDeviceText(capabilityType, "capability type");
        var capabilityInstance = RequireDeviceText(instance, "capability instance");

        await WaitForControlSlotAsync(device, cancellationToken).ConfigureAwait(false);

        var payload = new Dictionary<string, object?>
        {
            ["sku"] = model,
            ["device"] = device,
            ["capability"] = new Dictionary<string, object?>
            {
                ["type"] = type,
                ["instance"] = capabilityInstance,
                ["value"] = value
            }
        };

        using var document = await SendPostAsync(
            "device/control",
            key,
            payload,
            cancellationToken).ConfigureAwait(false);

        lock (_cacheSync)
        {
            _stateCache.Remove(ComputeKeyHash(key) + "|" + device);
        }
    }

    private async Task WaitForControlSlotAsync(string deviceId, CancellationToken cancellationToken)
    {
        while (true)
        {
            TimeSpan delay;

            lock (_controlSync)
            {
                var now = DateTimeOffset.UtcNow;

                if (!_lastControlAt.TryGetValue(deviceId, out var last)
                    || now - last >= ControlSpacing)
                {
                    _lastControlAt[deviceId] = now;
                    return;
                }

                delay = ControlSpacing - (now - last);
            }

            if (delay > TimeSpan.Zero)
            {
                await Task.Delay(delay, cancellationToken).ConfigureAwait(false);
            }
        }
    }

    private void ThrowIfDisposed()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
    }
}
