using System.Globalization;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.GoveeLights.Govee;

/// <summary>
/// Low-level Govee LAN API client.
///
/// Govee's LAN protocol uses UDP:
///   * 239.255.255.250:4001 for discovery requests,
///   * local port 4002 for scan and devStatus responses,
///   * port 4003 on the device for control commands.
///
/// This service keeps one socket bound to port 4002 for its entire lifetime so
/// discovery, state queries and control responses can all be received.
/// </summary>
public sealed class GoveeLanClient : IHostedService, IDisposable
{
    private const int DiscoveryPort = 4001;
    private const int ListenPort = 4002;
    private const int CommandPort = 4003;

    private static readonly IPAddress MulticastAddress = IPAddress.Parse("239.255.255.250");
    private static readonly byte[] ScanPayload = Encoding.UTF8.GetBytes("{\"msg\":{\"cmd\":\"scan\",\"data\":{\"account_topic\":\"reserve\"}}}");
    private static readonly TimeSpan ScanFreshness = TimeSpan.FromSeconds(10);

    private readonly ILogger<GoveeLanClient> _logger;
    private readonly object _sync = new();
    private readonly SemaphoreSlim _discoveryLock = new(1, 1);
    private readonly Dictionary<string, GoveeDeviceInfo> _devices = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, GoveeDeviceState> _states = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, List<TaskCompletionSource<GoveeDeviceState?>>> _stateWaiters = new(StringComparer.OrdinalIgnoreCase);
    private long _lastScanTicks;

    private Socket? _socket;
    private CancellationTokenSource? _receiveCts;
    private Task? _receiveTask;
    private DiscoverySession? _activeDiscovery;
    private bool _canListen;
    private bool _disposed;

    /// <summary>
    /// Initializes a new instance of the <see cref="GoveeLanClient"/> class.
    /// </summary>
    /// <param name="logger">Logger instance.</param>
    public GoveeLanClient(ILogger<GoveeLanClient> logger)
    {
        _logger = logger;
    }

    /// <summary>
    /// Gets a value indicating whether the client could bind UDP port 4002.
    /// Discovery requires this port to be free.
    /// </summary>
    public bool CanDiscover
    {
        get
        {
            lock (_sync)
            {
                return _canListen;
            }
        }
    }

    /// <summary>
    /// Gets the devices from the most recent discovery runs.
    /// </summary>
    /// <returns>Known devices ordered by IP address.</returns>
    public IReadOnlyList<GoveeDeviceInfo> GetCachedDevices()
    {
        lock (_sync)
        {
            return _devices.Values
                .OrderBy(i => i.Ip, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }
    }

    /// <summary>
    /// Gets the last state reported by a device, if any.
    /// </summary>
    /// <param name="ip">Device IPv4 address.</param>
    /// <returns>The cached state or <c>null</c>.</returns>
    public GoveeDeviceState? GetCachedState(string ip)
    {
        lock (_sync)
        {
            return _states.TryGetValue(ip, out var state) ? state : null;
        }
    }

    /// <inheritdoc />
    public Task StartAsync(CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        OpenSocket();
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public async Task StopAsync(CancellationToken cancellationToken)
    {
        CancellationTokenSource? receiveCts;
        Task? receiveTask;

        lock (_sync)
        {
            receiveCts = _receiveCts;
            receiveTask = _receiveTask;
        }

        receiveCts?.Cancel();

        if (receiveTask is not null)
        {
            try
            {
                await receiveTask.WaitAsync(TimeSpan.FromSeconds(2), CancellationToken.None).ConfigureAwait(false);
            }
            catch (TimeoutException)
            {
                _logger.LogDebug("Timed out while stopping the Govee UDP listener.");
            }
            catch (OperationCanceledException)
            {
                // Expected during shutdown.
            }
        }

        lock (_sync)
        {
            foreach (var waiters in _stateWaiters.Values)
            {
                foreach (var waiter in waiters)
                {
                    waiter.TrySetResult(null);
                }
            }

            _stateWaiters.Clear();
            _socket?.Dispose();
            _socket = null;
            _receiveCts?.Dispose();
            _receiveCts = null;
            _receiveTask = null;
            _canListen = false;
        }
    }

    /// <summary>
    /// Scans the local network for Govee devices that have LAN control enabled.
    /// </summary>
    /// <param name="duration">How long to listen for responses.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The devices that responded during this scan.</returns>
    public async Task<IReadOnlyList<GoveeDeviceInfo>> DiscoverAsync(TimeSpan duration, CancellationToken cancellationToken)
    {
        if (!CanDiscover)
        {
            throw new InvalidOperationException(
                "Jellyfin kunne ikke lytte på UDP-port 4002. Luk eventuelle andre Govee-programmer, og genstart Jellyfin.");
        }

        if (duration < TimeSpan.FromMilliseconds(500))
        {
            duration = TimeSpan.FromMilliseconds(500);
        }
        else if (duration > TimeSpan.FromSeconds(15))
        {
            duration = TimeSpan.FromSeconds(15);
        }

        await _discoveryLock.WaitAsync(cancellationToken).ConfigureAwait(false);

        var session = new DiscoverySession();
        lock (_sync)
        {
            _activeDiscovery = session;
        }

        try
        {
            var end = DateTimeOffset.UtcNow + duration;
            var anySent = false;

            while (DateTimeOffset.UtcNow < end)
            {
                cancellationToken.ThrowIfCancellationRequested();

                if (SendMulticastScan())
                {
                    anySent = true;
                }

                var remaining = end - DateTimeOffset.UtcNow;
                if (remaining <= TimeSpan.Zero)
                {
                    break;
                }

                var delay = remaining < TimeSpan.FromMilliseconds(700)
                    ? remaining
                    : TimeSpan.FromMilliseconds(700);
                await Task.Delay(delay, cancellationToken).ConfigureAwait(false);
            }

            if (!anySent && GetLocalIPv4Addresses().Count == 0)
            {
                // A last attempt without setting an interface; gives a clear error on hosts with no LAN.
                anySent = SendMulticastScan();
            }

            if (!anySent)
            {
                throw new InvalidOperationException(
                    "Kunne ikke sende UDP-scanning på netværket. Kontroller, at Jellyfin-serveren har adgang til LAN'et.");
            }

            // Allow the final scan's responses to arrive.
            await Task.Delay(200, cancellationToken).ConfigureAwait(false);

            lock (_sync)
            {
                return session.Hits
                    .Select(ip => _devices.TryGetValue(ip, out var device) ? device : null)
                    .Where(device => device is not null)
                    .Select(device => device!)
                    .OrderBy(device => device.Ip, StringComparer.OrdinalIgnoreCase)
                    .ToList();
            }
        }
        finally
        {
            lock (_sync)
            {
                if (ReferenceEquals(_activeDiscovery, session))
                {
                    _activeDiscovery = null;
                }
            }

            _discoveryLock.Release();
        }
    }

    /// <summary>
    /// Asks one device for its current state.
    /// </summary>
    /// <param name="ip">Device IPv4 address.</param>
    /// <param name="timeout">How long to wait for a response.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The state reported by the device, or <c>null</c> when it does not answer.</returns>
    public async Task<GoveeDeviceState?> GetStateAsync(string ip, TimeSpan timeout, CancellationToken cancellationToken)
    {
        if (!GoveeIp.TryNormalize(ip, out var normalizedIp))
        {
            return null;
        }

        if (!CanDiscover)
        {
            // Responses are sent to UDP port 4002, which we could not bind.
            return null;
        }

        var waiter = new TaskCompletionSource<GoveeDeviceState?>(TaskCreationOptions.RunContinuationsAsynchronously);

        lock (_sync)
        {
            if (!_stateWaiters.TryGetValue(normalizedIp, out var waiters))
            {
                waiters = [];
                _stateWaiters[normalizedIp] = waiters;
            }

            waiters.Add(waiter);
        }

        try
        {
            var scanSent = EnsureRecentScan();
            if (scanSent)
            {
                // Govee devices use the most recent scan as an active LAN
                // registration before answering devStatus requests.
                await Task.Delay(100, cancellationToken).ConfigureAwait(false);
            }

            SendUnicast(normalizedIp, BuildCommand("devStatus", new { }));
            _logger.LogDebug("Sent Govee devStatus query to {Ip}.", normalizedIp);

            try
            {
                return await waiter.Task.WaitAsync(timeout, cancellationToken).ConfigureAwait(false);
            }
            catch (TimeoutException)
            {
                return null;
            }
        }
        finally
        {
            lock (_sync)
            {
                if (_stateWaiters.TryGetValue(normalizedIp, out var waiters))
                {
                    waiters.Remove(waiter);
                    if (waiters.Count == 0)
                    {
                        _stateWaiters.Remove(normalizedIp);
                    }
                }
            }
        }
    }

    /// <summary>
    /// Sends a brightness command to a device.
    /// </summary>
    /// <param name="ip">Device IPv4 address.</param>
    /// <param name="brightness">Brightness percentage (1-100).</param>
    public void SendBrightness(string ip, int brightness)
    {
        if (!GoveeIp.TryNormalize(ip, out var normalizedIp))
        {
            throw new ArgumentException("Invalid Govee device IPv4 address.", nameof(ip));
        }

        brightness = Math.Clamp(brightness, 1, 100);
        SendUnicast(normalizedIp, BuildCommand("brightness", new { value = brightness }));

        // Keep our cached state in sync when we have seen the device before.
        UpdateCachedState(normalizedIp, state => state.Brightness = brightness);
    }

    /// <summary>
    /// Sends a power on/off command to a device.
    /// </summary>
    /// <param name="ip">Device IPv4 address.</param>
    /// <param name="on">Whether the device should be on.</param>
    public void SendPower(string ip, bool on)
    {
        if (!GoveeIp.TryNormalize(ip, out var normalizedIp))
        {
            throw new ArgumentException("Invalid Govee device IPv4 address.", nameof(ip));
        }

        SendUnicast(normalizedIp, BuildCommand("turn", new { value = on ? 1 : 0 }));
        UpdateCachedState(normalizedIp, state => state.IsOn = on);
    }

    /// <summary>
    /// Sends an RGB color command to a device.
    /// </summary>
    /// <param name="ip">Device IPv4 address.</param>
    /// <param name="red">Red channel (0-255).</param>
    /// <param name="green">Green channel (0-255).</param>
    /// <param name="blue">Blue channel (0-255).</param>
    public void SendColor(string ip, int red, int green, int blue)
    {
        if (!GoveeIp.TryNormalize(ip, out var normalizedIp))
        {
            throw new ArgumentException("Invalid Govee device IPv4 address.", nameof(ip));
        }

        red = Math.Clamp(red, 0, 255);
        green = Math.Clamp(green, 0, 255);
        blue = Math.Clamp(blue, 0, 255);
        SendUnicast(
            normalizedIp,
            BuildCommand("colorwc", new
            {
                color = new { r = red, g = green, b = blue },
                colorTemInKelvin = 0
            }));

        UpdateCachedState(normalizedIp, state =>
        {
            state.Color = new GoveeColor { R = red, G = green, B = blue };
            state.ColorTemperature = null;
        });
    }

    /// <summary>
    /// Sends a color-temperature command to a device.
    /// </summary>
    /// <param name="ip">Device IPv4 address.</param>
    /// <param name="kelvin">Color temperature in kelvin.</param>
    public void SendColorTemperature(string ip, int kelvin)
    {
        if (!GoveeIp.TryNormalize(ip, out var normalizedIp))
        {
            throw new ArgumentException("Invalid Govee device IPv4 address.", nameof(ip));
        }

        kelvin = Math.Clamp(kelvin, 1000, 10000);
        SendUnicast(
            normalizedIp,
            BuildCommand("colorwc", new
            {
                color = new { r = 0, g = 0, b = 0 },
                colorTemInKelvin = kelvin
            }));

        UpdateCachedState(normalizedIp, state =>
        {
            state.Color = new GoveeColor();
            state.ColorTemperature = kelvin;
        });
    }

    /// <summary>
    /// Sends a locally supported scene command to a device.
    /// </summary>
    /// <param name="ip">Device IPv4 address.</param>
    /// <param name="sceneCode">Scene code from the device's local scene set.</param>
    public void SendScene(string ip, int sceneCode)
    {
        if (!GoveeIp.TryNormalize(ip, out var normalizedIp))
        {
            throw new ArgumentException("Invalid Govee device IPv4 address.", nameof(ip));
        }

        if (sceneCode is < 0 or > 255)
        {
            throw new ArgumentOutOfRangeException(nameof(sceneCode), "A scene code must fit in one byte.");
        }

        var payload = new byte[19];
        payload[0] = 0x33;
        payload[1] = 0x05;
        payload[2] = 0x04;
        payload[3] = (byte)sceneCode;

        byte checksum = 0;
        foreach (var value in payload)
        {
            checksum ^= value;
        }

        var frame = new byte[20];
        Array.Copy(payload, frame, payload.Length);
        frame[19] = checksum;
        var command = new[] { Convert.ToBase64String(frame) };
        SendUnicast(normalizedIp, BuildCommand("ptReal", new { command }));
    }

    /// <summary>
    /// Fades a device to a target brightness by sending a series of LAN commands.
    /// </summary>
    /// <param name="ip">Device IPv4 address.</param>
    /// <param name="from">The starting brightness when known.</param>
    /// <param name="to">The target brightness (1-100).</param>
    /// <param name="durationMs">Fade duration in milliseconds. 0 changes instantly.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A task that completes when the target has been sent.</returns>
    public async Task FadeBrightnessAsync(
        string ip,
        int? from,
        int to,
        int durationMs,
        CancellationToken cancellationToken)
    {
        var target = Math.Clamp(to, 1, 100);
        var start = from.HasValue ? Math.Clamp(from.Value, 1, 100) : target;

        if (durationMs <= 0 || start == target)
        {
            SendBrightness(ip, target);
            await Task.Delay(60, cancellationToken).ConfigureAwait(false);
            SendBrightness(ip, target);
            return;
        }

        var steps = Math.Clamp(durationMs / 60, 1, 40);
        var stepDelay = Math.Max(1, durationMs / steps);
        var lastSent = start;

        for (var step = 1; step <= steps; step++)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var value = start + (int)Math.Round(
                (target - start) * (double)step / steps,
                MidpointRounding.AwayFromZero);

            value = Math.Clamp(value, 1, 100);

            if (value != lastSent || step == steps)
            {
                SendBrightness(ip, value);
                lastSent = value;
            }

            if (step < steps)
            {
                await Task.Delay(stepDelay, cancellationToken).ConfigureAwait(false);
            }
        }

        // Re-send the final value; Govee's LAN protocol is UDP and has no acknowledgement.
        await Task.Delay(60, cancellationToken).ConfigureAwait(false);
        SendBrightness(ip, target);
    }

    /// <inheritdoc />
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;

        lock (_sync)
        {
            _receiveCts?.Cancel();
            _socket?.Dispose();
            _socket = null;
            _receiveCts?.Dispose();
            _receiveCts = null;
            _receiveTask = null;
        }

        _discoveryLock.Dispose();
        GC.SuppressFinalize(this);
    }

    private void OpenSocket()
    {
        Socket socket;

        try
        {
            socket = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
            socket.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
        }
        catch (SocketException ex)
        {
            _logger.LogError(ex, "Could not create the Govee UDP socket. Govee lights will not be controlled.");
            return;
        }

        try
        {
            socket.Bind(new IPEndPoint(IPAddress.Any, ListenPort));
            _canListen = true;

            foreach (var address in GetLocalIPv4Addresses())
            {
                try
                {
                    socket.SetSocketOption(
                        SocketOptionLevel.IP,
                        SocketOptionName.AddMembership,
                        new MulticastOption(MulticastAddress, address));
                }
                catch (SocketException ex)
                {
                    _logger.LogDebug(ex, "Could not join the Govee multicast group on {Address}.", address);
                }
            }

            _logger.LogInformation("Govee LAN listener started on UDP port {Port}.", ListenPort);
        }
        catch (SocketException ex)
        {
            _canListen = false;
            _logger.LogWarning(
                ex,
                "UDP port {Port} is unavailable. Govee discovery and state queries will not work; brightness control still works. Close other Govee LAN applications if needed.",
                ListenPort);

            try
            {
                socket.Bind(new IPEndPoint(IPAddress.Any, 0));
            }
            catch (SocketException fallbackEx)
            {
                _logger.LogError(fallbackEx, "Could not bind any UDP socket for Govee LAN control.");
                socket.Dispose();
                return;
            }
        }

        Socket? oldSocket;
        CancellationTokenSource? oldCts;

        lock (_sync)
        {
            oldSocket = _socket;
            oldCts = _receiveCts;
            _socket = socket;
            _receiveCts = new CancellationTokenSource();
            _receiveTask = Task.Run(() => ReceiveLoopAsync(socket, _receiveCts.Token), CancellationToken.None);
        }

        oldCts?.Cancel();
        oldCts?.Dispose();
        oldSocket?.Dispose();
    }

    private async Task ReceiveLoopAsync(Socket socket, CancellationToken cancellationToken)
    {
        var buffer = new byte[65535];
        var remote = new IPEndPoint(IPAddress.Any, 0);

        while (!cancellationToken.IsCancellationRequested)
        {
            try
            {
                var result = await socket.ReceiveFromAsync(
                    new ArraySegment<byte>(buffer),
                    SocketFlags.None,
                    remote,
                    cancellationToken).ConfigureAwait(false);

                HandleDatagram(buffer.AsMemory(0, result.ReceivedBytes), (IPEndPoint)result.RemoteEndPoint);
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch (ObjectDisposedException)
            {
                break;
            }
            catch (SocketException ex)
            {
                if (cancellationToken.IsCancellationRequested)
                {
                    break;
                }

                _logger.LogDebug(ex, "Govee UDP receive error.");

                try
                {
                    await Task.Delay(100, cancellationToken).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    break;
                }
            }
        }
    }

    private void HandleDatagram(ReadOnlyMemory<byte> payload, IPEndPoint remote)
    {
        try
        {
            using var document = JsonDocument.Parse(payload);
            var root = document.RootElement;

            if (!TryGetProperty(root, "msg", out var message) || message.ValueKind != JsonValueKind.Object)
            {
                return;
            }

            if (!TryGetProperty(message, "cmd", out var commandElement) || commandElement.ValueKind != JsonValueKind.String)
            {
                return;
            }

            if (!TryGetProperty(message, "data", out var data) || data.ValueKind != JsonValueKind.Object)
            {
                return;
            }

            var command = commandElement.GetString();

            if (string.Equals(command, "scan", StringComparison.OrdinalIgnoreCase))
            {
                HandleScanResponse(data, remote);
            }
            else if (string.Equals(command, "devStatus", StringComparison.OrdinalIgnoreCase))
            {
                _logger.LogDebug("Received Govee devStatus from {Remote}.", remote);
                HandleDeviceStatus(data, remote);
            }
        }
        catch (Exception ex)
        {
            // Never let a malformed or unexpected packet stop the receive loop.
            _logger.LogDebug(ex, "Ignored malformed Govee datagram from {Remote}.", remote);
        }
    }

    private void HandleScanResponse(JsonElement data, IPEndPoint remote)
    {
        var ip = GetString(data, "ip") ?? remote.Address.ToString();

        if (!GoveeIp.TryNormalize(ip, out var normalizedIp))
        {
            return;
        }

        var deviceId = GetString(data, "device");

        if (string.IsNullOrWhiteSpace(deviceId))
        {
            return;
        }

        var info = new GoveeDeviceInfo
        {
            Ip = normalizedIp,
            DeviceId = deviceId,
            Sku = GetString(data, "sku") ?? string.Empty,
            BleVersionHard = GetString(data, "bleVersionHard") ?? string.Empty,
            BleVersionSoft = GetString(data, "bleVersionSoft") ?? string.Empty,
            WifiVersionHard = GetString(data, "wifiVersionHard") ?? string.Empty,
            WifiVersionSoft = GetString(data, "wifiVersionSoft") ?? string.Empty
        };

        lock (_sync)
        {
            _devices[normalizedIp] = info;
            _activeDiscovery?.Hits.Add(normalizedIp);
        }
    }

    private void HandleDeviceStatus(JsonElement data, IPEndPoint remote)
    {
        if (!GoveeIp.TryNormalize(remote.Address.ToString(), out var ip))
        {
            return;
        }

        if (!TryGetProperty(data, "brightness", out _) || !TryGetProperty(data, "onOff", out _))
        {
            return;
        }

        int? colorTemperature = null;

        if (TryGetProperty(data, "colorTemInKelvin", out _))
        {
            var kelvin = GetInt(data, "colorTemInKelvin", 0);
            colorTemperature = kelvin > 0 ? kelvin : null;
        }

        var color = new GoveeColor();

        if (TryGetProperty(data, "color", out var colorElement)
            && colorElement.ValueKind == JsonValueKind.Object)
        {
            color = new GoveeColor
            {
                R = Math.Clamp(GetInt(colorElement, "r", 0), 0, 255),
                G = Math.Clamp(GetInt(colorElement, "g", 0), 0, 255),
                B = Math.Clamp(GetInt(colorElement, "b", 0), 0, 255)
            };
        }

        var state = new GoveeDeviceState
        {
            IsOn = GetInt(data, "onOff", 0) == 1,
            Brightness = Math.Clamp(GetInt(data, "brightness", 100), 1, 100),
            Color = color,
            ColorTemperature = colorTemperature
        };

        List<TaskCompletionSource<GoveeDeviceState?>>? waiters;

        lock (_sync)
        {
            _states[ip] = state;

            if (_stateWaiters.TryGetValue(ip, out var list))
            {
                waiters = list;
                _stateWaiters.Remove(ip);
            }
            else
            {
                waiters = null;
            }
        }

        if (waiters is not null)
        {
            foreach (var waiter in waiters)
            {
                waiter.TrySetResult(state);
            }
        }

        _logger.LogDebug(
            "Processed Govee devStatus for {Ip}: on={IsOn}, brightness={Brightness}.",
            ip,
            state.IsOn,
            state.Brightness);
    }

    private bool SendMulticastScan()
    {
        Socket? socket;

        lock (_sync)
        {
            socket = _socket;
        }

        if (socket is null)
        {
            return false;
        }

        var sent = false;
        var endpoint = new IPEndPoint(MulticastAddress, DiscoveryPort);

        foreach (var address in GetLocalIPv4Addresses())
        {
            try
            {
                socket.SetSocketOption(
                    SocketOptionLevel.IP,
                    SocketOptionName.MulticastInterface,
                    address.GetAddressBytes());
                socket.SendTo(ScanPayload, endpoint);
                sent = true;
            }
            catch (SocketException ex)
            {
                _logger.LogDebug(ex, "Govee scan failed on interface {Address}.", address);
            }
            catch (ObjectDisposedException)
            {
                return false;
            }
        }

        if (!sent)
        {
            try
            {
                socket.SendTo(ScanPayload, endpoint);
                sent = true;
            }
            catch (SocketException ex)
            {
                _logger.LogDebug(ex, "Govee scan failed on the default interface.");
            }
            catch (ObjectDisposedException)
            {
                return false;
            }
        }

        if (sent)
        {
            Interlocked.Exchange(ref _lastScanTicks, DateTimeOffset.UtcNow.UtcTicks);
        }

        return sent;
    }

    private bool EnsureRecentScan()
    {
        var now = DateTimeOffset.UtcNow.UtcTicks;
        var last = Interlocked.Read(ref _lastScanTicks);

        if (now - last < ScanFreshness.Ticks)
        {
            return false;
        }

        return SendMulticastScan();
    }

    private void SendUnicast(string ip, byte[] payload)
    {
        var endpoint = new IPEndPoint(IPAddress.Parse(ip), CommandPort);
        Socket? socket;

        lock (_sync)
        {
            socket = _socket;
        }

        if (socket is not null)
        {
            try
            {
                socket.SendTo(payload, endpoint);
                return;
            }
            catch (SocketException ex)
            {
                _logger.LogDebug(ex, "Failed to send through the shared Govee socket; retrying with a temporary socket.");
            }
            catch (ObjectDisposedException)
            {
                // Fall through to a temporary socket.
            }
        }

        using var temporary = new UdpClient();
        temporary.Send(payload, payload.Length, endpoint);
    }

    private void UpdateCachedState(string ip, Action<GoveeDeviceState> update)
    {
        lock (_sync)
        {
            if (!_states.TryGetValue(ip, out var state))
            {
                return;
            }

            var copy = new GoveeDeviceState
            {
                IsOn = state.IsOn,
                Brightness = state.Brightness,
                Color = new GoveeColor
                {
                    R = state.Color.R,
                    G = state.Color.G,
                    B = state.Color.B
                },
                ColorTemperature = state.ColorTemperature
            };

            update(copy);
            _states[ip] = copy;
        }
    }

    private List<IPAddress> GetLocalIPv4Addresses()
    {
        var addresses = new List<IPAddress>();

        try
        {
            foreach (var networkInterface in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (networkInterface.OperationalStatus != OperationalStatus.Up
                    || networkInterface.NetworkInterfaceType == NetworkInterfaceType.Loopback)
                {
                    continue;
                }

                foreach (var unicast in networkInterface.GetIPProperties().UnicastAddresses)
                {
                    if (unicast.Address.AddressFamily == AddressFamily.InterNetwork
                        && !IPAddress.IsLoopback(unicast.Address))
                    {
                        addresses.Add(unicast.Address);
                    }
                }
            }
        }
        catch (NetworkInformationException ex)
        {
            _logger.LogDebug(ex, "Could not enumerate network interfaces for Govee discovery.");
        }

        return addresses;
    }

    private static byte[] BuildCommand(string command, object data)
    {
        return JsonSerializer.SerializeToUtf8Bytes(new
        {
            msg = new
            {
                cmd = command,
                data
            }
        });
    }

    private static bool TryGetProperty(JsonElement element, string name, out JsonElement value)
    {
        if (element.ValueKind == JsonValueKind.Object)
        {
            foreach (var property in element.EnumerateObject())
            {
                if (string.Equals(property.Name, name, StringComparison.OrdinalIgnoreCase))
                {
                    value = property.Value;
                    return true;
                }
            }
        }

        value = default;
        return false;
    }

    private static string? GetString(JsonElement element, string name)
    {
        if (!TryGetProperty(element, name, out var value))
        {
            return null;
        }

        return value.ValueKind switch
        {
            JsonValueKind.String => value.GetString(),
            JsonValueKind.Number => value.GetRawText(),
            _ => null
        };
    }

    private static int GetInt(JsonElement element, string name, int fallback)
    {
        if (!TryGetProperty(element, name, out var value))
        {
            return fallback;
        }

        if (value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var number))
        {
            return number;
        }

        if (value.ValueKind == JsonValueKind.String
            && int.TryParse(value.GetString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out number))
        {
            return number;
        }

        return fallback;
    }

    private sealed class DiscoverySession
    {
        public HashSet<string> Hits { get; } = new(StringComparer.OrdinalIgnoreCase);
    }
}
