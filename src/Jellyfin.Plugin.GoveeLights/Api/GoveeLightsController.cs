using System.Net.Sockets;
using Jellyfin.Plugin.GoveeLights.Govee;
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
    private readonly ILogger<GoveeLightsController> _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="GoveeLightsController"/> class.
    /// </summary>
    /// <param name="lanClient">Govee LAN client.</param>
    /// <param name="logger">Logger instance.</param>
    public GoveeLightsController(GoveeLanClient lanClient, ILogger<GoveeLightsController> logger)
    {
        _lanClient = lanClient;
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
}
