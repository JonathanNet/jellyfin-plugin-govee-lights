using System.Globalization;
using Jellyfin.Plugin.GoveeLights.Configuration;
using Jellyfin.Plugin.GoveeLights.Govee;
using MediaBrowser.Controller.Library;
using MediaBrowser.Controller.Session;
using MediaBrowser.Model.Plugins;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.GoveeLights.Services;

/// <summary>
/// Watches Jellyfin playback events and dims or restores mapped Govee devices.
/// All device commands run sequentially inside one background loop, which keeps
/// fades from overlapping and makes state transitions deterministic.
/// </summary>
public sealed class GoveePlaybackService : BackgroundService
{
    private static readonly TimeSpan StateQueryTimeout = TimeSpan.FromMilliseconds(750);
    private static readonly TimeSpan FallbackWakeInterval = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan EventDebounce = TimeSpan.FromMilliseconds(40);

    private readonly ISessionManager _sessionManager;
    private readonly GoveeLanClient _lanClient;
    private readonly ILogger<GoveePlaybackService> _logger;
    private readonly SemaphoreSlim _wake = new(0, 1);
    private readonly Dictionary<string, DeviceRuntimeState> _states = new(StringComparer.OrdinalIgnoreCase);

    private Plugin? _subscribedPlugin;

    /// <summary>
    /// Initializes a new instance of the <see cref="GoveePlaybackService"/> class.
    /// </summary>
    /// <param name="sessionManager">Jellyfin session manager.</param>
    /// <param name="lanClient">Govee LAN client.</param>
    /// <param name="logger">Logger instance.</param>
    public GoveePlaybackService(
        ISessionManager sessionManager,
        GoveeLanClient lanClient,
        ILogger<GoveePlaybackService> logger)
    {
        _sessionManager = sessionManager;
        _lanClient = lanClient;
        _logger = logger;
    }

    /// <inheritdoc />
    public override Task StartAsync(CancellationToken cancellationToken)
    {
        _sessionManager.PlaybackStart += OnPlaybackProgress;
        _sessionManager.PlaybackProgress += OnPlaybackProgress;
        _sessionManager.PlaybackStopped += OnPlaybackStopped;
        _sessionManager.SessionEnded += OnSessionEvent;

        _subscribedPlugin = Plugin.Instance;

        if (_subscribedPlugin is not null)
        {
            _subscribedPlugin.ConfigurationChanged += OnConfigurationChanged;
        }

        _logger.LogInformation("Govee Lights playback service started.");
        return base.StartAsync(cancellationToken);
    }

    /// <inheritdoc />
    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        Unsubscribe();

        // Stop the reconcile loop first, then restore any light that is still dimmed.
        await base.StopAsync(cancellationToken).ConfigureAwait(false);
        await RestoreAllDimmedAsync().ConfigureAwait(false);

        _logger.LogInformation("Govee Lights playback service stopped.");
    }

    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await ReconcileAsync(stoppingToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Govee Lights reconciliation failed.");
            }

            var wait = GetNextWakeDelay();

            try
            {
                await _wake.WaitAsync(wait, stoppingToken).ConfigureAwait(false);
                await Task.Delay(EventDebounce, stoppingToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
        }
    }

    private async Task ReconcileAsync(CancellationToken cancellationToken)
    {
        var config = Plugin.Instance?.Configuration ?? new PluginConfiguration();
        var activeSessions = GetActiveSessions();
        var enabled = config.Enabled;

        var mappingsByIp = new Dictionary<string, List<GoveeMapping>>(StringComparer.OrdinalIgnoreCase);

        if (enabled)
        {
            foreach (var mapping in config.Mappings ?? [])
            {
                if (mapping is null
                    || !mapping.Enabled
                    || !Guid.TryParse(mapping.UserId, out var mappingUserId)
                    || mappingUserId == Guid.Empty
                    || !GoveeIp.TryNormalize(mapping.DeviceIp, out var normalizedIp))
                {
                    continue;
                }

                if (!mappingsByIp.TryGetValue(normalizedIp, out var list))
                {
                    list = [];
                    mappingsByIp[normalizedIp] = list;
                }

                list.Add(mapping);
            }
        }

        var deviceIps = new HashSet<string>(_states.Keys, StringComparer.OrdinalIgnoreCase);
        deviceIps.UnionWith(mappingsByIp.Keys);

        foreach (var ip in deviceIps)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var now = DateTimeOffset.UtcNow;

            _states.TryGetValue(ip, out var state);
            mappingsByIp.TryGetValue(ip, out var deviceMappings);

            var activeMappings = deviceMappings?
                .Where(mapping => Guid.TryParse(mapping.UserId, out var userId)
                    && activeSessions.Any(session => session.UserIds.Contains(userId) && MatchesDevice(mapping, session)))
                .ToList() ?? [];

            if (activeMappings.Count > 0)
            {
                var desiredBrightness = activeMappings.Min(mapping => Math.Clamp(mapping.DimBrightness, 1, 100));

                if (state is null)
                {
                    state = new DeviceRuntimeState();
                    _states[ip] = state;
                }

                state.RestorePending = false;

                if (state.IsDimmed)
                {
                    if (state.DimTarget != desiredBrightness)
                    {
                        try
                        {
                            await FadeToDimTargetAsync(ip, state, desiredBrightness, config, cancellationToken).ConfigureAwait(false);
                        }
                        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                        {
                            throw;
                        }
                        catch (Exception ex)
                        {
                            _logger.LogError(ex, "Failed to adjust Govee device {Ip} to {Brightness}%.", ip, desiredBrightness);
                        }
                    }

                    continue;
                }

                if (now < state.SkipUntil)
                {
                    continue;
                }

                var rule = activeMappings
                    .OrderBy(mapping => Math.Clamp(mapping.DimBrightness, 1, 100))
                    .First();

                try
                {
                    await DimAsync(ip, state, rule, config, cancellationToken).ConfigureAwait(false);
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    state.SkipUntil = DateTimeOffset.UtcNow.AddSeconds(1);
                    _logger.LogError(ex, "Failed to dim Govee device {Ip}.", ip);
                }

                continue;
            }

            if (state is null)
            {
                continue;
            }

            if (!state.IsDimmed)
            {
                // Keep state only while it still has a mapping to match against.
                if (deviceMappings is null)
                {
                    _states.Remove(ip);
                }

                continue;
            }

            if (!state.RestorePending)
            {
                var delayMs = enabled ? Math.Clamp(config.RestoreDelayMs, 0, 30000) : 0;
                state.RestorePending = true;
                state.RestoreNotBefore = now.AddMilliseconds(delayMs);

                if (delayMs > 0)
                {
                    // Give a short grace period so a pause followed by resume, or a
                    // transition to the next episode, does not flash the light.
                    continue;
                }
            }
            else if (now < state.RestoreNotBefore)
            {
                continue;
            }

            try
            {
                await RestoreDeviceAsync(ip, state, config, null, cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                state.RestoreNotBefore = DateTimeOffset.UtcNow.AddSeconds(1);
                _logger.LogError(ex, "Failed to restore Govee device {Ip}.", ip);
            }

            if (!state.IsDimmed && deviceMappings is null)
            {
                _states.Remove(ip);
            }
        }
    }

    private async Task DimAsync(
        string ip,
        DeviceRuntimeState state,
        GoveeMapping mapping,
        PluginConfiguration config,
        CancellationToken cancellationToken)
    {
        var target = Math.Clamp(mapping.DimBrightness, 1, 100);
        var queryDevice = config.OnlyWhenLightIsOn || config.RestorePreviousBrightness;
        GoveeDeviceState? deviceState = null;

        if (queryDevice)
        {
            deviceState = await _lanClient.GetStateAsync(ip, StateQueryTimeout, cancellationToken).ConfigureAwait(false);
        }

        deviceState ??= _lanClient.GetCachedState(ip);

        if (deviceState is not null && config.OnlyWhenLightIsOn && !deviceState.IsOn)
        {
            state.SkipUntil = DateTimeOffset.UtcNow.AddSeconds(2);
            _logger.LogDebug("Govee device {Ip} is off; skipping dimming.", ip);
            return;
        }

        state.OriginalBrightness = deviceState?.Brightness;
        state.FallbackRestoreBrightness = Math.Clamp(mapping.RestoreBrightness, 1, 100);
        state.DimTarget = target;
        state.SkipUntil = default;
        state.CurrentBrightness = target;
        state.IsDimmed = true;
        state.RestorePending = false;

        try
        {
            await _lanClient.FadeBrightnessAsync(
                ip,
                deviceState?.Brightness,
                target,
                Math.Clamp(config.FadeDurationMs, 0, 10000),
                cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            // Keep the dimmed marker so shutdown can restore a partially sent fade.
            throw;
        }
        catch
        {
            state.IsDimmed = false;
            state.CurrentBrightness = null;
            throw;
        }

        _logger.LogInformation(
            "Dimmed Govee device {Ip} to {Target}% (previous brightness: {Previous}).",
            ip,
            target,
            state.OriginalBrightness?.ToString(CultureInfo.InvariantCulture) ?? "unknown");
    }

    private async Task FadeToDimTargetAsync(
        string ip,
        DeviceRuntimeState state,
        int target,
        PluginConfiguration config,
        CancellationToken cancellationToken)
    {
        await _lanClient.FadeBrightnessAsync(
            ip,
            state.CurrentBrightness,
            target,
            Math.Clamp(config.FadeDurationMs, 0, 10000),
            cancellationToken).ConfigureAwait(false);

        state.CurrentBrightness = target;
        state.DimTarget = target;

        _logger.LogInformation("Adjusted Govee device {Ip} to {Target}%.", ip, target);
    }

    private async Task RestoreDeviceAsync(
        string ip,
        DeviceRuntimeState state,
        PluginConfiguration config,
        int? fadeOverrideMs,
        CancellationToken cancellationToken)
    {
        var target = config.RestorePreviousBrightness && state.OriginalBrightness.HasValue
            ? state.OriginalBrightness.Value
            : state.FallbackRestoreBrightness ?? 100;

        target = Math.Clamp(target, 1, 100);
        var fadeMs = fadeOverrideMs ?? Math.Clamp(config.FadeDurationMs, 0, 10000);

        await _lanClient.FadeBrightnessAsync(
            ip,
            state.CurrentBrightness,
            target,
            fadeMs,
            cancellationToken).ConfigureAwait(false);

        state.IsDimmed = false;
        state.RestorePending = false;
        state.OriginalBrightness = null;
        state.FallbackRestoreBrightness = null;
        state.DimTarget = null;
        state.CurrentBrightness = target;

        _logger.LogInformation("Restored Govee device {Ip} to {Target}%.", ip, target);
    }

    private static bool MatchesDevice(GoveeMapping mapping, ActiveSession session)
    {
        return string.IsNullOrWhiteSpace(mapping.JellyfinDeviceId)
            || string.Equals(mapping.JellyfinDeviceId, session.DeviceId, StringComparison.Ordinal);
    }

    private List<ActiveSession> GetActiveSessions()
    {
        var activeSessions = new List<ActiveSession>();

        foreach (var session in _sessionManager.Sessions)
        {
            if (session.NowPlayingItem is null || session.PlayState is null || session.PlayState.IsPaused)
            {
                continue;
            }

            var userIds = new HashSet<Guid>();

            if (session.UserId != Guid.Empty)
            {
                userIds.Add(session.UserId);
            }

            if (session.AdditionalUsers is not null)
            {
                foreach (var additionalUser in session.AdditionalUsers)
                {
                    if (additionalUser.UserId != Guid.Empty)
                    {
                        userIds.Add(additionalUser.UserId);
                    }
                }
            }

            if (userIds.Count > 0)
            {
                activeSessions.Add(new ActiveSession(session.DeviceId ?? string.Empty, userIds));
            }
        }

        return activeSessions;
    }

    private TimeSpan GetNextWakeDelay()
    {
        var now = DateTimeOffset.UtcNow;
        var wait = FallbackWakeInterval;

        foreach (var state in _states.Values)
        {
            if (!state.IsDimmed || !state.RestorePending)
            {
                continue;
            }

            var remaining = state.RestoreNotBefore - now;
            if (remaining < TimeSpan.Zero)
            {
                remaining = TimeSpan.Zero;
            }

            if (remaining < wait)
            {
                wait = remaining;
            }
        }

        return wait < TimeSpan.FromMilliseconds(25)
            ? TimeSpan.FromMilliseconds(25)
            : wait;
    }

    private async Task RestoreAllDimmedAsync()
    {
        var config = Plugin.Instance?.Configuration ?? new PluginConfiguration();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));

        foreach (var pair in _states.Where(pair => pair.Value.IsDimmed).ToList())
        {
            try
            {
                await RestoreDeviceAsync(pair.Key, pair.Value, config, 250, timeout.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                _logger.LogWarning("Timed out while restoring Govee device {Ip} during shutdown.", pair.Key);
                break;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to restore Govee device {Ip} during shutdown.", pair.Key);
            }
        }
    }

    private void Unsubscribe()
    {
        _sessionManager.PlaybackStart -= OnPlaybackProgress;
        _sessionManager.PlaybackProgress -= OnPlaybackProgress;
        _sessionManager.PlaybackStopped -= OnPlaybackStopped;
        _sessionManager.SessionEnded -= OnSessionEvent;

        if (_subscribedPlugin is not null)
        {
            _subscribedPlugin.ConfigurationChanged -= OnConfigurationChanged;
            _subscribedPlugin = null;
        }
    }

    private void OnPlaybackProgress(object? sender, PlaybackProgressEventArgs eventArgs)
    {
        Signal();
    }

    private void OnPlaybackStopped(object? sender, PlaybackStopEventArgs eventArgs)
    {
        Signal();
    }

    private void OnSessionEvent(object? sender, SessionEventArgs eventArgs)
    {
        Signal();
    }

    private void OnConfigurationChanged(object? sender, BasePluginConfiguration configuration)
    {
        Signal();
    }

    private void Signal()
    {
        try
        {
            if (_wake.CurrentCount == 0)
            {
                _wake.Release();
            }
        }
        catch (SemaphoreFullException)
        {
            // A wake-up is already pending.
        }
        catch (ObjectDisposedException)
        {
            // The service is shutting down.
        }
    }

    private sealed class DeviceRuntimeState
    {
        public bool IsDimmed { get; set; }

        public bool RestorePending { get; set; }

        public DateTimeOffset RestoreNotBefore { get; set; }

        public DateTimeOffset SkipUntil { get; set; }

        public int? OriginalBrightness { get; set; }

        public int? FallbackRestoreBrightness { get; set; }

        public int? CurrentBrightness { get; set; }

        public int? DimTarget { get; set; }
    }

    private sealed class ActiveSession
    {
        public ActiveSession(string deviceId, HashSet<Guid> userIds)
        {
            DeviceId = deviceId;
            UserIds = userIds;
        }

        public string DeviceId { get; }

        public HashSet<Guid> UserIds { get; }
    }
}
