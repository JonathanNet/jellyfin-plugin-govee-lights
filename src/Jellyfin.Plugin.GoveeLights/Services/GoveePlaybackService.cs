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
    private static readonly TimeSpan RuleTestHoldDuration = TimeSpan.FromSeconds(3);

    private readonly ISessionManager _sessionManager;
    private readonly GoveeLanClient _lanClient;
    private readonly ILogger<GoveePlaybackService> _logger;
    private readonly SemaphoreSlim _wake = new(0, 1);
    private readonly SemaphoreSlim _runGate = new(1, 1);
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
        await RestoreAllAppliedAsync().ConfigureAwait(false);

        _logger.LogInformation("Govee Lights playback service stopped.");
    }

    /// <summary>
    /// Applies one rule's current action for a short time, then restores the state that was read before the test.
    /// The rule's enabled flag and time window are reported in the result but are bypassed so the action can be
    /// tested at any time. "Act only when the light is on" is still honored. If the device is already controlled
    /// by an active rule or another test, the test is rejected.
    /// </summary>
    /// <param name="mapping">The current (possibly unsaved) rule fields from the configuration page.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The test outcome, including why it was skipped if it could not run.</returns>
    public async Task<RuleTestOutcome> TestRuleAsync(
        GoveeMapping mapping,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(mapping);

        var config = Plugin.Instance?.Configuration ?? new PluginConfiguration();
        var outcome = new RuleTestOutcome
        {
            HoldMs = (int)RuleTestHoldDuration.TotalMilliseconds,
            WithinTimeWindow = RuleSchedule.IsActive(mapping, RuleSchedule.GetTimeWindowNow(config)),
            RuleEnabled = mapping.Enabled,
            PluginEnabled = config.Enabled
        };

        if (!string.Equals(mapping.ConnectionType, "lan", StringComparison.OrdinalIgnoreCase)
            || !GoveeIp.TryNormalize(mapping.DeviceIp, out var ip)
            || !IsValidLanTestAction(mapping))
        {
            outcome.ErrorCode = "invalid_rule";
            outcome.Error = "The rule does not contain a valid LAN device, action, and required fields.";
            return outcome;
        }

        await _runGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (_states.TryGetValue(ip, out var existingState) && existingState.IsApplied)
            {
                outcome.ErrorCode = "busy";
                outcome.Error = "The device is currently controlled by an active rule or another test.";
                return outcome;
            }

            var state = new DeviceRuntimeState();
            var desired = ResolveDesiredAction([mapping]);

            try
            {
                await ApplyActionAsync(ip, state, desired, config, true, cancellationToken).ConfigureAwait(false);

                if (!state.IsApplied)
                {
                    outcome.ErrorCode = "not_applied";
                    outcome.Error = "The rule was not applied. The device may be off or unavailable, or the rule is limited to act only when the light is on.";
                    return outcome;
                }

                await Task.Delay(RuleTestHoldDuration, cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to test a Govee LAN rule on {Ip}.", ip);
                outcome.ErrorCode = "apply_failed";
                outcome.Error = "The rule action could not be applied. Check the connection and the Jellyfin log.";
                return outcome;
            }
            finally
            {
                if (state.IsApplied)
                {
                    using var restoreTimeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));

                    try
                    {
                        await RestoreDeviceAsync(ip, state, config, 250, restoreTimeout.Token).ConfigureAwait(false);
                    }
                    catch (Exception ex)
                    {
                        _logger.LogError(ex, "Failed to restore Govee device {Ip} after a rule test.", ip);
                        outcome.ErrorCode = "restore_failed";
                        outcome.Error = "The rule action was tested, but the previous state could not be restored.";
                    }
                }
            }

            outcome.Success = outcome.ErrorCode is null;
            return outcome;
        }
        finally
        {
            _runGate.Release();
            Signal();
        }
    }

    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await _runGate.WaitAsync(stoppingToken).ConfigureAwait(false);

                try
                {
                    await ReconcileAsync(stoppingToken).ConfigureAwait(false);
                }
                finally
                {
                    _runGate.Release();
                }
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
        var localNow = RuleSchedule.GetTimeWindowNow(config);

        if (enabled)
        {
            foreach (var mapping in config.Mappings ?? [])
            {
                if (mapping is null
                    || !mapping.Enabled
                    || string.Equals(mapping.ConnectionType, "cloud", StringComparison.OrdinalIgnoreCase)
                    || !Guid.TryParse(mapping.UserId, out var mappingUserId)
                    || mappingUserId == Guid.Empty
                    || !GoveeIp.TryNormalize(mapping.DeviceIp, out var normalizedIp)
                    || !RuleSchedule.IsActive(mapping, localNow))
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
                if (state is null)
                {
                    state = new DeviceRuntimeState();
                    _states[ip] = state;
                }

                var desired = ResolveDesiredAction(activeMappings);
                state.RestorePending = false;
                state.FallbackRestoreBrightness = desired.RestoreBrightness;

                if (!state.IsApplied)
                {
                    if (now < state.SkipUntil)
                    {
                        continue;
                    }

                    try
                    {
                        await ApplyActionAsync(ip, state, desired, config, true, cancellationToken).ConfigureAwait(false);
                    }
                    catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                    {
                        throw;
                    }
                    catch (Exception ex)
                    {
                        state.SkipUntil = DateTimeOffset.UtcNow.AddSeconds(1);
                        _logger.LogError(ex, "Failed to apply Govee action {Action} to {Ip}.", desired.Action, ip);
                    }

                    continue;
                }

                if (!string.Equals(state.ActionSignature, desired.Signature, StringComparison.Ordinal)
                    && now >= state.SkipUntil)
                {
                    try
                    {
                        await ApplyActionAsync(ip, state, desired, config, false, cancellationToken).ConfigureAwait(false);
                    }
                    catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                    {
                        throw;
                    }
                    catch (Exception ex)
                    {
                        state.SkipUntil = DateTimeOffset.UtcNow.AddSeconds(1);
                        _logger.LogError(ex, "Failed to change Govee action on {Ip} to {Action}.", ip, desired.Action);
                    }
                }

                continue;
            }

            if (state is null)
            {
                continue;
            }

            if (!state.IsApplied)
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

            if (!state.IsApplied && deviceMappings is null)
            {
                _states.Remove(ip);
            }
        }
    }

    private async Task ApplyActionAsync(
        string ip,
        DeviceRuntimeState state,
        DesiredAction desired,
        PluginConfiguration config,
        bool initial,
        CancellationToken cancellationToken)
    {
        GoveeDeviceState? deviceState = null;

        if (initial)
        {
            var queryDevice = desired.Action != AdvancedAction.Dim
                || config.OnlyWhenLightIsOn
                || config.RestorePreviousBrightness;

            if (queryDevice)
            {
                deviceState = await _lanClient.GetStateAsync(ip, StateQueryTimeout, cancellationToken).ConfigureAwait(false);

                if (deviceState is null && config.OnlyWhenLightIsOn)
                {
                    state.SkipUntil = DateTimeOffset.UtcNow.AddSeconds(2);
                    _logger.LogDebug(
                        "Govee device {Ip} did not report its state; skipping {Action} because a light-on guard is enabled.",
                        ip,
                        desired.Action);
                    return;
                }
            }

            deviceState ??= _lanClient.GetCachedState(ip);

            if (deviceState is not null && config.OnlyWhenLightIsOn && !deviceState.IsOn)
            {
                state.SkipUntil = DateTimeOffset.UtcNow.AddSeconds(2);
                _logger.LogDebug("Govee device {Ip} is off; skipping {Action}.", ip, desired.Action);
                return;
            }

            if (desired.Action == AdvancedAction.Off && (deviceState is null || !deviceState.IsOn))
            {
                state.SkipUntil = DateTimeOffset.UtcNow.AddSeconds(2);
                _logger.LogDebug("Govee device {Ip} is not known to be on; skipping power-off.", ip);
                return;
            }

            state.OriginalState = deviceState;
            state.OriginalBrightness = deviceState?.Brightness;
            state.ColorChanged = false;
            state.PowerChanged = false;
            state.CurrentPowerOff = false;
            state.CurrentBrightness = deviceState?.Brightness;
            state.CurrentColorHex = null;
            state.CurrentColorTemperature = null;
            state.ActionSignature = string.Empty;
            state.IsApplied = true;
            state.RestorePending = false;
            state.SkipUntil = default;

            if (deviceState is not null && !deviceState.IsOn && desired.Action != AdvancedAction.Off)
            {
                // The user explicitly allowed actions while the light is off.
                _lanClient.SendPower(ip, true);
                state.PowerChanged = true;
                await Task.Delay(80, cancellationToken).ConfigureAwait(false);
            }
        }
        else if (state.CurrentPowerOff && desired.Action != AdvancedAction.Off)
        {
            _lanClient.SendPower(ip, true);
            state.CurrentPowerOff = false;
            await Task.Delay(80, cancellationToken).ConfigureAwait(false);
        }

        switch (desired.Action)
        {
            case AdvancedAction.Dim:
                await ApplyDimActionAsync(ip, state, desired, config, initial, cancellationToken).ConfigureAwait(false);
                break;
            case AdvancedAction.Color:
                await ApplyColorActionAsync(ip, state, desired, config, initial, cancellationToken).ConfigureAwait(false);
                break;
            case AdvancedAction.ColorTemperature:
                await ApplyColorTemperatureActionAsync(ip, state, desired, config, initial, cancellationToken).ConfigureAwait(false);
                break;
            case AdvancedAction.Scene:
                await ApplySceneActionAsync(ip, state, desired, cancellationToken).ConfigureAwait(false);
                break;
            case AdvancedAction.Off:
                ApplyOffAction(ip, state);
                break;
            default:
                throw new InvalidOperationException("Unsupported Govee action.");
        }

        state.ActionSignature = desired.Signature;
        state.SkipUntil = default;
    }

    private async Task ApplyDimActionAsync(
        string ip,
        DeviceRuntimeState state,
        DesiredAction desired,
        PluginConfiguration config,
        bool initial,
        CancellationToken cancellationToken)
    {
        if (state.ColorChanged)
        {
            var restored = await RestorePreviousColorAsync(ip, state, cancellationToken).ConfigureAwait(false);
            if (restored)
            {
                state.ColorChanged = false;
            }
        }

        await FadeToTargetAsync(ip, state, desired.Brightness, config, cancellationToken).ConfigureAwait(false);

        if (initial)
        {
            _logger.LogInformation(
                "Dimmed Govee device {Ip} to {Target}% (previous brightness: {Previous}).",
                ip,
                desired.Brightness,
                state.OriginalBrightness?.ToString(CultureInfo.InvariantCulture) ?? "unknown");
        }
        else
        {
            _logger.LogInformation("Adjusted Govee device {Ip} to {Target}%.", ip, desired.Brightness);
        }
    }

    private async Task ApplyColorActionAsync(
        string ip,
        DeviceRuntimeState state,
        DesiredAction desired,
        PluginConfiguration config,
        bool initial,
        CancellationToken cancellationToken)
    {
        if (!TryGetRgb(desired.ColorHex, out var red, out var green, out var blue))
        {
            throw new InvalidOperationException("The configured color is invalid.");
        }

        if (!string.Equals(state.CurrentColorHex, desired.ColorHex, StringComparison.Ordinal))
        {
            _lanClient.SendColor(ip, red, green, blue);
            state.ColorChanged = true;
            state.CurrentColorHex = desired.ColorHex;
            state.CurrentColorTemperature = null;
            await Task.Delay(80, cancellationToken).ConfigureAwait(false);
        }

        await FadeToTargetAsync(ip, state, desired.Brightness, config, cancellationToken).ConfigureAwait(false);

        if (initial)
        {
            _logger.LogInformation(
                "Set Govee device {Ip} to color {Color} at {Target}%.",
                ip,
                desired.ColorHex,
                desired.Brightness);
        }
        else
        {
            _logger.LogInformation(
                "Adjusted Govee device {Ip} to color {Color} at {Target}%.",
                ip,
                desired.ColorHex,
                desired.Brightness);
        }
    }

    private async Task ApplyColorTemperatureActionAsync(
        string ip,
        DeviceRuntimeState state,
        DesiredAction desired,
        PluginConfiguration config,
        bool initial,
        CancellationToken cancellationToken)
    {
        var kelvin = Math.Clamp(desired.ColorTemperatureK, 1000, 10000);

        if (state.CurrentColorTemperature != kelvin)
        {
            _lanClient.SendColorTemperature(ip, kelvin);
            state.ColorChanged = true;
            state.CurrentColorHex = null;
            state.CurrentColorTemperature = kelvin;
            await Task.Delay(80, cancellationToken).ConfigureAwait(false);
        }

        await FadeToTargetAsync(ip, state, desired.Brightness, config, cancellationToken).ConfigureAwait(false);

        if (initial)
        {
            _logger.LogInformation(
                "Set Govee device {Ip} to color temperature {Kelvin} K at {Target}%.",
                ip,
                kelvin,
                desired.Brightness);
        }
        else
        {
            _logger.LogInformation(
                "Adjusted Govee device {Ip} to color temperature {Kelvin} K at {Target}%.",
                ip,
                kelvin,
                desired.Brightness);
        }
    }

    private async Task ApplySceneActionAsync(
        string ip,
        DeviceRuntimeState state,
        DesiredAction desired,
        CancellationToken cancellationToken)
    {
        _lanClient.SendScene(ip, desired.SceneCode);
        state.ColorChanged = true;
        state.CurrentColorHex = null;
        state.CurrentColorTemperature = null;
        state.CurrentBrightness = null;
        await Task.Delay(100, cancellationToken).ConfigureAwait(false);

        _logger.LogInformation(
            "Activated local scene {SceneCode} on Govee device {Ip}.",
            desired.SceneCode,
            ip);
    }

    private void ApplyOffAction(string ip, DeviceRuntimeState state)
    {
        _lanClient.SendPower(ip, false);
        state.PowerChanged = true;
        state.CurrentPowerOff = true;
        state.CurrentBrightness = null;
        state.CurrentColorHex = null;
        state.CurrentColorTemperature = null;

        _logger.LogInformation("Turned off Govee device {Ip}.", ip);
    }

    private async Task FadeToTargetAsync(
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
    }

    private async Task<bool> RestorePreviousColorAsync(
        string ip,
        DeviceRuntimeState state,
        CancellationToken cancellationToken)
    {
        var original = state.OriginalState;
        if (original is null)
        {
            return false;
        }

        if (original.ColorTemperature is > 0)
        {
            _lanClient.SendColorTemperature(ip, original.ColorTemperature.Value);
            state.CurrentColorHex = null;
            state.CurrentColorTemperature = original.ColorTemperature.Value;
            await Task.Delay(80, cancellationToken).ConfigureAwait(false);
            return true;
        }

        if (original.Color is { } color && (color.R != 0 || color.G != 0 || color.B != 0))
        {
            _lanClient.SendColor(ip, color.R, color.G, color.B);
            state.CurrentColorHex = FormatColor(color.R, color.G, color.B);
            state.CurrentColorTemperature = null;
            await Task.Delay(80, cancellationToken).ConfigureAwait(false);
            return true;
        }

        return false;
    }

    private static DesiredAction ResolveDesiredAction(IReadOnlyList<GoveeMapping> activeMappings)
    {
        var off = activeMappings.FirstOrDefault(
            mapping => string.Equals(mapping.Action, "off", StringComparison.OrdinalIgnoreCase));
        if (off is not null)
        {
            return new DesiredAction(
                AdvancedAction.Off,
                0,
                string.Empty,
                0,
                "off",
                ClampBrightness(off.RestoreBrightness));
        }

        var scene = activeMappings.FirstOrDefault(
            mapping => string.Equals(mapping.Action, "scene", StringComparison.OrdinalIgnoreCase)
                && mapping.SceneCode is > 0 and <= 255);
        if (scene is not null)
        {
            return new DesiredAction(
                AdvancedAction.Scene,
                0,
                string.Empty,
                scene.SceneCode,
                $"scene:{scene.SceneCode}",
                ClampBrightness(scene.RestoreBrightness));
        }

        GoveeMapping? colorMapping = null;
        var colorBrightness = int.MaxValue;
        var colorHex = string.Empty;

        foreach (var mapping in activeMappings)
        {
            if (!string.Equals(mapping.Action, "color", StringComparison.OrdinalIgnoreCase)
                || !TryNormalizeColorHex(mapping.ColorHex, out var normalized))
            {
                continue;
            }

            var brightness = ClampBrightness(mapping.DimBrightness);
            if (colorMapping is null || brightness < colorBrightness)
            {
                colorMapping = mapping;
                colorBrightness = brightness;
                colorHex = normalized;
            }
        }

        if (colorMapping is not null)
        {
            return new DesiredAction(
                AdvancedAction.Color,
                colorBrightness,
                colorHex,
                0,
                $"color:{colorHex}:{colorBrightness}",
                ClampBrightness(colorMapping.RestoreBrightness));
        }

        GoveeMapping? temperatureMapping = null;
        var temperatureBrightness = int.MaxValue;
        var temperatureKelvin = 0;

        foreach (var mapping in activeMappings)
        {
            if (!string.Equals(mapping.Action, "colorTemperature", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var brightness = ClampBrightness(mapping.DimBrightness);
            if (temperatureMapping is null || brightness < temperatureBrightness)
            {
                temperatureMapping = mapping;
                temperatureBrightness = brightness;
                temperatureKelvin = Math.Clamp(mapping.ColorTemperatureK, 1000, 10000);
            }
        }

        if (temperatureMapping is not null)
        {
            return new DesiredAction(
                AdvancedAction.ColorTemperature,
                temperatureBrightness,
                string.Empty,
                0,
                $"colorTemperature:{temperatureKelvin}:{temperatureBrightness}",
                ClampBrightness(temperatureMapping.RestoreBrightness),
                temperatureKelvin);
        }

        var dim = activeMappings.OrderBy(mapping => ClampBrightness(mapping.DimBrightness)).First();
        var dimBrightness = ClampBrightness(dim.DimBrightness);
        return new DesiredAction(
            AdvancedAction.Dim,
            dimBrightness,
            string.Empty,
            0,
            $"dim:{dimBrightness}",
            ClampBrightness(dim.RestoreBrightness));
    }

    private static int ClampBrightness(int value)
    {
        return Math.Clamp(value, 1, 100);
    }

    private static bool IsValidLanTestAction(GoveeMapping mapping)
    {
        var action = mapping.Action?.Trim() ?? string.Empty;

        if (string.Equals(action, "dim", StringComparison.OrdinalIgnoreCase)
            || string.Equals(action, "off", StringComparison.OrdinalIgnoreCase)
            || string.Equals(action, "colorTemperature", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        if (string.Equals(action, "color", StringComparison.OrdinalIgnoreCase))
        {
            return TryNormalizeColorHex(mapping.ColorHex, out _);
        }

        return string.Equals(action, "scene", StringComparison.OrdinalIgnoreCase)
            && mapping.SceneCode is > 0 and <= 255;
    }

    private static bool TryNormalizeColorHex(string? value, out string normalized)
    {
        normalized = string.Empty;

        if (string.IsNullOrWhiteSpace(value))
        {
            return false;
        }

        var text = value.Trim();
        if (text.Length == 7 && text[0] == '#')
        {
            text = text.Substring(1);
        }

        if (text.Length != 6
            || !uint.TryParse(text, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var number))
        {
            return false;
        }

        normalized = "#" + number.ToString("X6", CultureInfo.InvariantCulture);
        return true;
    }

    private static bool TryGetRgb(string? colorHex, out int red, out int green, out int blue)
    {
        red = 0;
        green = 0;
        blue = 0;

        if (!TryNormalizeColorHex(colorHex, out var normalized))
        {
            return false;
        }

        red = Convert.ToInt32(normalized.Substring(1, 2), 16);
        green = Convert.ToInt32(normalized.Substring(3, 2), 16);
        blue = Convert.ToInt32(normalized.Substring(5, 2), 16);
        return true;
    }

    private static string FormatColor(int red, int green, int blue)
    {
        return $"#{red:X2}{green:X2}{blue:X2}";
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
        var originalOn = state.OriginalState?.IsOn;

        if (state.PowerChanged && originalOn == false)
        {
            _lanClient.SendPower(ip, false);
            await Task.Delay(80, cancellationToken).ConfigureAwait(false);
            _logger.LogInformation("Restored Govee device {Ip} to its previous off state.", ip);
        }
        else
        {
            if (state.PowerChanged)
            {
                _lanClient.SendPower(ip, true);
                await Task.Delay(80, cancellationToken).ConfigureAwait(false);
            }

            if (state.ColorChanged)
            {
                var colorRestored = await RestorePreviousColorAsync(ip, state, cancellationToken).ConfigureAwait(false);
                if (!colorRestored)
                {
                    _logger.LogDebug("Previous color for Govee device {Ip} was unknown; color was not restored.", ip);
                }
            }

            await _lanClient.FadeBrightnessAsync(
                ip,
                state.CurrentBrightness,
                target,
                fadeMs,
                cancellationToken).ConfigureAwait(false);

            _logger.LogInformation("Restored Govee device {Ip} to {Target}%.", ip, target);
        }

        state.IsApplied = false;
        state.RestorePending = false;
        state.OriginalState = null;
        state.OriginalBrightness = null;
        state.FallbackRestoreBrightness = null;
        state.CurrentBrightness = target;
        state.ActionSignature = null;
        state.ColorChanged = false;
        state.PowerChanged = false;
        state.CurrentPowerOff = false;
        state.CurrentColorHex = null;
        state.CurrentColorTemperature = null;
        state.SkipUntil = default;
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
            if (!state.IsApplied || !state.RestorePending)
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

    private async Task RestoreAllAppliedAsync()
    {
        var config = Plugin.Instance?.Configuration ?? new PluginConfiguration();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));

        foreach (var pair in _states.Where(pair => pair.Value.IsApplied).ToList())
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

    private enum AdvancedAction
    {
        Dim,
        Color,
        ColorTemperature,
        Scene,
        Off
    }

    private sealed class DesiredAction
    {
        public DesiredAction(
            AdvancedAction action,
            int brightness,
            string colorHex,
            int sceneCode,
            string signature,
            int restoreBrightness,
            int colorTemperatureK = 0)
        {
            Action = action;
            Brightness = brightness;
            ColorHex = colorHex;
            SceneCode = sceneCode;
            Signature = signature;
            RestoreBrightness = restoreBrightness;
            ColorTemperatureK = colorTemperatureK;
        }

        public AdvancedAction Action { get; }

        public int Brightness { get; }

        public string ColorHex { get; }

        public int SceneCode { get; }

        public string Signature { get; }

        public int RestoreBrightness { get; }

        public int ColorTemperatureK { get; }
    }

    private sealed class DeviceRuntimeState
    {
        public bool IsApplied { get; set; }

        public bool RestorePending { get; set; }

        public DateTimeOffset RestoreNotBefore { get; set; }

        public DateTimeOffset SkipUntil { get; set; }

        public GoveeDeviceState? OriginalState { get; set; }

        public int? OriginalBrightness { get; set; }

        public int? FallbackRestoreBrightness { get; set; }

        public int? CurrentBrightness { get; set; }

        public string? ActionSignature { get; set; }

        public bool ColorChanged { get; set; }

        public bool PowerChanged { get; set; }

        public bool CurrentPowerOff { get; set; }

        public string? CurrentColorHex { get; set; }

        public int? CurrentColorTemperature { get; set; }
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
