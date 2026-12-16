using System.Net.Sockets;
using Jellyfin.Plugin.GoveeLights.Configuration;
using Jellyfin.Plugin.GoveeLights.Govee;
using Jellyfin.Plugin.GoveeLights.Services;
using MediaBrowser.Common.Api;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.GoveeLights.Api;

/// <summary>
/// Admin-only API endpoints used by the plugin configuration page.
/// </summary>
[ApiController]
[Authorize(Policy = Policies.RequiresElevation)]
[Route("Plugins/GoveeLights")]
public class GoveeLightsController : ControllerBase
{
    private readonly GoveeLanClient _lanClient;
    private readonly GoveeCloudClient _cloudClient;
    private readonly GoveePlaybackService _lanPlaybackService;
    private readonly GoveeCloudPlaybackService _cloudPlaybackService;
    private readonly ILogger<GoveeLightsController> _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="GoveeLightsController"/> class.
    /// </summary>
    /// <param name="lanClient">Govee LAN client.</param>
    /// <param name="cloudClient">Govee cloud client.</param>
    /// <param name="lanPlaybackService">LAN playback service, used to test rules safely.</param>
    /// <param name="cloudPlaybackService">Cloud playback service, used to test rules safely.</param>
    /// <param name="logger">Logger instance.</param>
    public GoveeLightsController(
        GoveeLanClient lanClient,
        GoveeCloudClient cloudClient,
        GoveePlaybackService lanPlaybackService,
        GoveeCloudPlaybackService cloudPlaybackService,
        ILogger<GoveeLightsController> logger)
    {
        _lanClient = lanClient;
        _cloudClient = cloudClient;
        _lanPlaybackService = lanPlaybackService;
        _cloudPlaybackService = cloudPlaybackService;
        _logger = logger;
    }

    /// <summary>
    /// Gets the devices that were found by previous scans.
    /// </summary>
    /// <returns>Known Govee devices.</returns>
    [HttpGet("Devices")]
    public ActionResult<DeviceDiscoveryResult> GetDevices()
    {
        return Ok(new DeviceDiscoveryResult
        {
            Devices = _lanClient.GetCachedDevices()
        });
    }

    /// <summary>
    /// Scans the local network for Govee devices.
    /// </summary>
    /// <param name="timeoutMs">How long to listen, in milliseconds (1000-10000).</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The devices that responded.</returns>
    [HttpPost("Discover")]
    public async Task<ActionResult<DeviceDiscoveryResult>> Discover(
        [FromQuery] int? timeoutMs,
        CancellationToken cancellationToken)
    {
        var duration = TimeSpan.FromMilliseconds(Math.Clamp(timeoutMs ?? 3000, 1000, 10000));

        if (!_lanClient.CanDiscover)
        {
            return Ok(new DeviceDiscoveryResult
            {
                Devices = _lanClient.GetCachedDevices(),
                Error = "Jellyfin kunne ikke lytte på UDP-port 4002. Luk eventuelle andre Govee-programmer, og genstart Jellyfin.",
                ErrorCode = "udp_listen_failed"
            });
        }

        try
        {
            var devices = await _lanClient.DiscoverAsync(duration, cancellationToken).ConfigureAwait(false);

            return Ok(new DeviceDiscoveryResult
            {
                Devices = devices
            });
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return StatusCode(499);
        }
        catch (InvalidOperationException ex)
        {
            return Ok(new DeviceDiscoveryResult
            {
                Devices = _lanClient.GetCachedDevices(),
                Error = ex.Message,
                ErrorCode = "scan_send_failed"
            });
        }
        catch (SocketException ex)
        {
            _logger.LogWarning(ex, "Govee discovery failed.");

            return Ok(new DeviceDiscoveryResult
            {
                Devices = _lanClient.GetCachedDevices(),
                Error = "Kunne ikke sende UDP-scanning på netværket. Kontroller Jellyfin-serverens netværksadgang.",
                ErrorCode = "scan_send_failed"
            });
        }
    }

    /// <summary>
    /// Asks one Govee device for its current state.
    /// </summary>
    /// <param name="request">Request containing the device IP.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Reachability and, when available, the current state.</returns>
    [HttpPost("Test")]
    public async Task<ActionResult<DeviceTestResult>> Test(
        [FromBody] DeviceTestRequest? request,
        CancellationToken cancellationToken)
    {
        if (!GoveeIp.TryNormalize(request?.Ip, out var ip))
        {
            return BadRequest(new DeviceTestResult
            {
                Error = "Indtast en gyldig IPv4-adresse.",
                ErrorCode = "invalid_ip"
            });
        }

        if (!_lanClient.CanDiscover)
        {
            return Ok(new DeviceTestResult
            {
                Ip = ip,
                Error = "Jellyfin kan ikke lytte på UDP-port 4002. Porten er sandsynligvis optaget af et andet program.",
                ErrorCode = "udp_listen_failed"
            });
        }

        GoveeDeviceState? state;

        try
        {
            state = await _lanClient.GetStateAsync(ip, TimeSpan.FromMilliseconds(1500), cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return StatusCode(499);
        }

        if (state is null)
        {
            return Ok(new DeviceTestResult
            {
                Ip = ip,
                Error = "Ingen svar fra enheden. Kontroller IP-adressen, at LAN-kontrol er slået til i Govee Home, og at enheden er på samme netværk.",
                ErrorCode = "no_response"
            });
        }

        return Ok(new DeviceTestResult
        {
            Ip = ip,
            Reachable = true,
            IsOn = state.IsOn,
            Brightness = state.Brightness
        });
    }

    /// <summary>
    /// Lists Govee cloud devices that support cloud-only actions.
    /// </summary>
    /// <param name="refresh">Whether to bypass the short server-side cache.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The compatible cloud devices.</returns>
    [HttpPost("Cloud/Devices")]
    public async Task<ActionResult<CloudDevicesResult>> CloudDevices(
        [FromQuery] bool refresh,
        CancellationToken cancellationToken)
    {
        var apiKey = GetCloudApiKey();

        if (apiKey is null)
        {
            return Ok(new CloudDevicesResult
            {
                ErrorCode = "no_api_key",
                Error = "A Govee Developer API key is required for cloud actions."
            });
        }

        try
        {
            var devices = await _cloudClient.GetDevicesAsync(apiKey, refresh, cancellationToken).ConfigureAwait(false);
    var compatibleDevices = devices
        .Where(device =>
            device.SupportsMainLight
            || device.SupportsBackgroundLight
            || device.SupportsFan
            || device.SupportsLightScenes
            || device.SupportsColorTemperature)
                .Select(device => new CloudDeviceDto
                {
                    DeviceId = device.DeviceId,
                    Sku = device.Sku,
                    Name = device.DisplayName,
                    SupportsMainLight = device.SupportsMainLight,
            SupportsBackgroundLight = device.SupportsBackgroundLight,
            SupportsFan = device.SupportsFan,
            SupportsScenes = device.SupportsLightScenes,
            SupportsColorTemperature = device.SupportsColorTemperature
        })
                .OrderBy(device => device.Name, StringComparer.OrdinalIgnoreCase)
                .ThenBy(device => device.Sku, StringComparer.OrdinalIgnoreCase)
                .ToList();

            return Ok(new CloudDevicesResult
            {
                Devices = compatibleDevices
            });
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return StatusCode(499);
        }
        catch (GoveeCloudException ex)
        {
            _logger.LogWarning(ex, "Govee Cloud device request failed with {ErrorCode}.", ex.ErrorCode);

            return Ok(new CloudDevicesResult
            {
                Error = ex.Message,
                ErrorCode = ex.ErrorCode
            });
        }
    }

    /// <summary>
    /// Lists Govee Home light scenes for a cloud device.
    /// </summary>
    /// <param name="request">Request containing the device id and SKU.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The available scenes.</returns>
    [HttpPost("Cloud/Scenes")]
    public async Task<ActionResult<CloudScenesResult>> CloudScenes(
        [FromBody] CloudScenesRequest? request,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request?.DeviceId) || string.IsNullOrWhiteSpace(request.Sku))
        {
            return Ok(new CloudScenesResult
            {
                ErrorCode = "invalid_device",
                Error = "A cloud device id and SKU are required."
            });
        }

        var apiKey = GetCloudApiKey();

        if (apiKey is null)
        {
            return Ok(new CloudScenesResult
            {
                ErrorCode = "no_api_key",
                Error = "A Govee Developer API key is required for cloud actions."
            });
        }

        try
        {
            var scenes = await _cloudClient.GetScenesAsync(
                apiKey,
                request.Sku,
                request.DeviceId,
                request.Refresh,
                cancellationToken).ConfigureAwait(false);

            var sceneDtos = scenes
                .OrderBy(scene => string.Equals(scene.Source, "static", StringComparison.Ordinal) ? 0 : 1)
                .ThenBy(scene => scene.Name, StringComparer.OrdinalIgnoreCase)
                .Select(scene => new CloudSceneDto
                {
                    Key = scene.Type + "|" + scene.Instance + "|" + scene.ValueJson,
                    Name = scene.Name,
                    Type = scene.Type,
                    Instance = scene.Instance,
                    ValueJson = scene.ValueJson,
                    Source = scene.Source
                })
                .ToList();

            return Ok(new CloudScenesResult
            {
                Scenes = sceneDtos
            });
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return StatusCode(499);
        }
        catch (GoveeCloudException ex)
        {
            _logger.LogWarning(ex, "Govee Cloud scene request failed with {ErrorCode}.", ex.ErrorCode);

            return Ok(new CloudScenesResult
            {
                Error = ex.Message,
                ErrorCode = ex.ErrorCode
            });
        }
    }

    /// <summary>
    /// Queries the cloud-reported state of a device.
    /// </summary>
    /// <param name="request">Request containing the device id and SKU.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The cloud state that Govee reports, including unknown fields.</returns>
    [HttpPost("Cloud/Test")]
    public async Task<ActionResult<CloudTestResult>> CloudTest(
        [FromBody] CloudTestRequest? request,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request?.DeviceId) || string.IsNullOrWhiteSpace(request.Sku))
        {
            return Ok(new CloudTestResult
            {
                ErrorCode = "invalid_device",
                Error = "A cloud device id and SKU are required."
            });
        }

        var apiKey = GetCloudApiKey();

        if (apiKey is null)
        {
            return Ok(new CloudTestResult
            {
                DeviceId = request.DeviceId,
                Sku = request.Sku,
                ErrorCode = "no_api_key",
                Error = "A Govee Developer API key is required for cloud actions."
            });
        }

        try
        {
            var state = await _cloudClient.GetStateAsync(
                apiKey,
                request.Sku,
                request.DeviceId,
                true,
                cancellationToken).ConfigureAwait(false);

            return Ok(new CloudTestResult
            {
                DeviceId = request.DeviceId,
                Sku = request.Sku,
                Name = state.DeviceName,
                Online = state.Online,
                PowerOn = state.PowerOn,
                Brightness = state.Brightness,
                MainLightOn = state.MainLightOn,
                BackgroundLightOn = state.BackgroundLightOn,
                FanOn = state.FanOn
            });
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return StatusCode(499);
        }
        catch (GoveeCloudException ex)
        {
            _logger.LogWarning(ex, "Govee Cloud test request failed with {ErrorCode}.", ex.ErrorCode);

            return Ok(new CloudTestResult
            {
                DeviceId = request.DeviceId,
                Sku = request.Sku,
                Error = ex.Message,
                ErrorCode = ex.ErrorCode
            });
        }
    }

    /// <summary>
    /// Applies one rule's current, possibly unsaved, action for a few seconds and restores the previous state.
    /// This lets an administrator test a rule without starting playback. A test is rejected while the target
    /// device is already controlled by an active rule or another test.
    /// </summary>
    /// <param name="request">The rule fields to test.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The test outcome.</returns>
    [HttpPost("TestRule")]
    public async Task<ActionResult<RuleTestResult>> TestRule(
        [FromBody] RuleTestRequest? request,
        CancellationToken cancellationToken)
    {
        var testMapping = request?.Mapping;
        if (testMapping is null)
        {
            return BadRequest(new RuleTestResult
            {
                Error = "A rule is required.",
                ErrorCode = "invalid_rule"
            });
        }

        var mapping = new GoveeMapping
        {
            ConnectionType = testMapping.ConnectionType?.Trim() ?? string.Empty,
            DeviceIp = testMapping.DeviceIp?.Trim() ?? string.Empty,
            CloudDeviceId = testMapping.CloudDeviceId?.Trim() ?? string.Empty,
            CloudSku = testMapping.CloudSku?.Trim() ?? string.Empty,
            Action = testMapping.Action?.Trim() ?? string.Empty,
            ColorHex = testMapping.ColorHex?.Trim() ?? string.Empty,
            ColorTemperatureK = testMapping.ColorTemperatureK,
            SceneCode = testMapping.SceneCode,
            CloudRestoreMode = string.IsNullOrWhiteSpace(testMapping.CloudRestoreMode)
                ? "previous"
                : testMapping.CloudRestoreMode.Trim(),
            CloudSceneType = testMapping.CloudSceneType?.Trim() ?? string.Empty,
            CloudSceneInstance = testMapping.CloudSceneInstance?.Trim() ?? string.Empty,
            CloudSceneValue = testMapping.CloudSceneValue?.Trim() ?? string.Empty,
            CloudSceneName = testMapping.CloudSceneName?.Trim() ?? string.Empty,
            DimBrightness = testMapping.DimBrightness,
            RestoreBrightness = testMapping.RestoreBrightness,
            TimeWindowEnabled = testMapping.TimeWindowEnabled,
            ActiveFrom = testMapping.ActiveFrom?.Trim() ?? string.Empty,
            ActiveTo = testMapping.ActiveTo?.Trim() ?? string.Empty,
            Enabled = testMapping.Enabled
        };

        try
        {
            var outcome = string.Equals(mapping.ConnectionType, "cloud", StringComparison.OrdinalIgnoreCase)
                ? await _cloudPlaybackService.TestRuleAsync(mapping, cancellationToken).ConfigureAwait(false)
                : await _lanPlaybackService.TestRuleAsync(mapping, cancellationToken).ConfigureAwait(false);

            return Ok(new RuleTestResult
            {
                Success = outcome.Success,
                Error = outcome.Error,
                ErrorCode = outcome.ErrorCode,
                HoldMs = outcome.HoldMs,
                WithinTimeWindow = outcome.WithinTimeWindow,
                RuleEnabled = outcome.RuleEnabled,
                PluginEnabled = outcome.PluginEnabled
            });
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return StatusCode(499);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to test a Govee rule.");

            return Ok(new RuleTestResult
            {
                Error = "The rule test failed. Check the Jellyfin log.",
                ErrorCode = "apply_failed"
            });
        }
    }

    private static string? GetCloudApiKey()
    {
        var key = Plugin.Instance?.Configuration?.CloudApiKey;
        return string.IsNullOrWhiteSpace(key) ? null : key.Trim();
    }
}
