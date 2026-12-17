using System.Text.Json;
using Jellyfin.Plugin.GoveeLights.Configuration;
using Jellyfin.Plugin.GoveeLights.Govee;
using MediaBrowser.Controller.Library;
using MediaBrowser.Controller.Session;
using MediaBrowser.Model.Plugins;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.GoveeLights.Services;

/// <summary>
/// Applies optional cloud-only Govee actions while Jellyfin is playing. LAN
/// brightness, color, local scenes and whole-device power stay in
/// <see cref="GoveePlaybackService"/>.
/// </summary>
public sealed class GoveeCloudPlaybackService : BackgroundService
{
    private static readonly TimeSpan FallbackWakeInterval = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan EventDebounce = TimeSpan.FromMilliseconds(40);
    private static readonly TimeSpan ConditionRetryDelay = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan ShutdownRestoreTimeout = TimeSpan.FromSeconds(15);
    private static readonly TimeSpan RuleTestHoldDuration = TimeSpan.FromSeconds(3);

    private readonly ISessionManager _sessionManager;
    private readonly GoveeCloudClient _cloudClient;
    private readonly ILogger<GoveeCloudPlaybackService> _logger;
    private readonly SemaphoreSlim _wake = new(0, 1);
    private readonly SemaphoreSlim _runGate = new(1, 1);
    private readonly Dictionary<string, CloudRuntimeState> _states = new(StringComparer.OrdinalIgnoreCase);

    private Plugin? _subscribedPlugin;

    /// <summary>
    /// Initializes a new instance of the <see cref="GoveeCloudPlaybackService"/> class.
    /// </summary>
    /// <param name="sessionManager">Jellyfin session manager.</param>
    /// <param name="cloudClient">Govee cloud client.</param>
    /// <param name="logger">Logger instance.</param>
    public GoveeCloudPlaybackService(
        ISessionManager sessionManager,
        GoveeCloudClient cloudClient,
        ILogger<GoveeCloudPlaybackService> logger)
    {
        _sessionManager = sessionManager;
        _cloudClient = cloudClient;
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

        _logger.LogInformation("Govee Lights cloud playback service started.");
        return base.StartAsync(cancellationToken);
    }

    /// <inheritdoc />
    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        Unsubscribe();

        await base.StopAsync(cancellationToken).ConfigureAwait(false);
        await RestoreAllAppliedAsync().ConfigureAwait(false);

        _logger.LogInformation("Govee Lights cloud playback service stopped.");
    }

    /// <summary>
    /// Applies one cloud rule's current action for a short time, then restores the state that was read before the
    /// test. The rule's enabled flag and time window are reported in the result but are bypassed so the action can
    /// be tested at any time. "Act only when the light is on" is still honored. If the device is already controlled
    /// by an active cloud rule or another test, the test is rejected. A test always restores the previous state,
    /// even when the rule's cloud restore mode is "Leave as is".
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

        if (!string.Equals(mapping.ConnectionType, "cloud", StringComparison.OrdinalIgnoreCase)
            || !TryCreateMappingAction(mapping, out var mappingAction)
            || mappingAction is null)
        {
            outcome.ErrorCode = "invalid_rule";
            outcome.Error = "The rule does not contain a valid cloud device, action, and required fields.";
            return outcome;
        }

        var apiKey = config.CloudApiKey?.Trim();
        if (string.IsNullOrWhiteSpace(apiKey))
        {
            outcome.ErrorCode = "no_api_key";
            outcome.Error = "A Govee Developer API key is required for cloud actions.";
            return outcome;
        }

        var desired = ResolveDesiredAction([mappingAction]);

        if (desired.Kind == CloudActionKind.Power)
        {
            // A manual test must always restore the component, regardless of the rule's "Leave as is" setting.
            desired = new DesiredCloudAction(
                desired.Target,
                desired.Kind,
                desired.Component,
                desired.PowerOn,
                "previous",
                desired.SceneType,
                desired.SceneInstance,
                desired.SceneValue,
                desired.SceneName,
                desired.FallbackRestoreBrightness,
                desired.Signature,
                desired.ColorTemperatureK);
        }

        await _runGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var deviceId = desired.Target.DeviceId;
            if (_states.Values.Any(state =>
                state.IsApplied
                && string.Equals(state.Target.DeviceId, deviceId, StringComparison.OrdinalIgnoreCase)))
            {
                outcome.ErrorCode = "busy";
                outcome.Error = "The device is currently controlled by an active cloud rule or another test.";
                return outcome;
            }

            var state = new CloudRuntimeState(desired.Target);
            var passStates = new Dictionary<string, GoveeCloudState>(StringComparer.OrdinalIgnoreCase);

            try
            {
                await ApplyInitialAsync(state, desired, config, apiKey, passStates, cancellationToken).ConfigureAwait(false);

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
            catch (GoveeCloudException ex)
            {
                _logger.LogWarning(ex, "Failed to test a Govee cloud rule on {DeviceId} ({Sku}).", deviceId, desired.Target.Sku);
                outcome.ErrorCode = ex.ErrorCode;
                outcome.Error = ex.Message;
                return outcome;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to test a Govee cloud rule on {DeviceId} ({Sku}).", deviceId, desired.Target.Sku);
                outcome.ErrorCode = "apply_failed";
                outcome.Error = "The rule action could not be applied. Check the connection and the Jellyfin log.";
                return outcome;
            }
            finally
            {
                if (state.IsApplied)
                {
                    using var restoreTimeout = new CancellationTokenSource(TimeSpan.FromSeconds(8));

                    try
                    {
                        await RestoreStateAsync(state, config, restoreTimeout.Token).ConfigureAwait(false);
                    }
                    catch (Exception ex)
                    {
                        _logger.LogError(ex, "Failed to restore Govee cloud device {DeviceId} after a rule test.", deviceId);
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
                _logger.LogError(ex, "Govee Lights cloud reconciliation failed.");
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
        var apiKey = config.CloudApiKey?.Trim();
        var hasApiKey = !string.IsNullOrWhiteSpace(apiKey);
        var localNow = RuleSchedule.GetTimeWindowNow(config);

        var activeGroups = new Dictionary<string, List<CloudMappingAction>>(StringComparer.OrdinalIgnoreCase);

        if (enabled && hasApiKey)
        {
            foreach (var mapping in config.Mappings ?? [])
            {
                if (mapping is null
                    || !mapping.Enabled
                    || !IsCloudMapping(mapping)
                    || !Guid.TryParse(mapping.UserId, out var userId)
                    || userId == Guid.Empty
                    || !TryCreateMappingAction(mapping, out var action)
                    || action is null
                    || !RuleSchedule.IsActive(mapping, localNow)
                    || !activeSessions.Any(session =>
                        session.UserIds.Contains(userId) && MatchesDevice(mapping, session)))
                {
                    continue;
                }

                if (!activeGroups.TryGetValue(action.Target.Key, out var group))
                {
                    group = [];
                    activeGroups[action.Target.Key] = group;
                }

                group.Add(action);
            }
        }

        var targetKeys = new HashSet<string>(_states.Keys, StringComparer.OrdinalIgnoreCase);
        targetKeys.UnionWith(activeGroups.Keys);
        var passStates = new Dictionary<string, GoveeCloudState>(StringComparer.OrdinalIgnoreCase);

        foreach (var targetKey in targetKeys.OrderBy(key => key, StringComparer.OrdinalIgnoreCase))
        {
            cancellationToken.ThrowIfCancellationRequested();

            activeGroups.TryGetValue(targetKey, out var activeActions);
            _states.TryGetValue(targetKey, out var state);

            if (activeActions is { Count: > 0 })
            {
                var target = activeActions[0].Target;

                if (state is null)
                {
                    state = new CloudRuntimeState(target);
                    _states[targetKey] = state;
                }

                var desired = ResolveDesiredAction(activeActions);
                state.RestorePending = false;

                if (!state.IsApplied)
                {
                    if (DateTimeOffset.UtcNow < state.SkipUntil)
                    {
                        continue;
                    }

                    try
                    {
                        await ApplyInitialAsync(
                            state,
                            desired,
                            config,
                            apiKey!,
                            passStates,
                            cancellationToken).ConfigureAwait(false);
                    }
                    catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                    {
                        throw;
                    }
                    catch (Exception ex)
                    {
                        HandleApplyFailure(state, ex, desired);
                    }

                    continue;
                }

                if (!string.Equals(state.ActionSignature, desired.Signature, StringComparison.Ordinal))
                {
                    if (DateTimeOffset.UtcNow < state.SkipUntil)
                    {
                        continue;
                    }

                    try
                    {
                        await ApplyTransitionAsync(
                            state,
                            desired,
                            apiKey!,
                            cancellationToken).ConfigureAwait(false);
                    }
                    catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                    {
                        throw;
                    }
                    catch (Exception ex)
                    {
                        HandleApplyFailure(state, ex, desired);
                    }

                    continue;
                }

                UpdateRestoreSettings(state, desired);
                continue;
            }

            if (state is null)
            {
                continue;
            }

            if (!state.IsApplied)
            {
                _states.Remove(targetKey);
                continue;
            }

            var now = DateTimeOffset.UtcNow;

            if (!state.RestorePending)
            {
                var delayMs = enabled ? Math.Clamp(config.RestoreDelayMs, 0, 30000) : 0;
                state.RestorePending = true;
                state.RestoreNotBefore = now.AddMilliseconds(delayMs);

                if (delayMs > 0)
                {
                    continue;
                }
            }
            else if (now < state.RestoreNotBefore)
            {
                continue;
            }

            try
            {
                await RestoreStateAsync(state, config, cancellationToken).ConfigureAwait(false);
                _states.Remove(targetKey);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                var retryDelay = GetRetryDelay(ex);
                state.RestoreNotBefore = DateTimeOffset.UtcNow.Add(retryDelay);
                _logger.LogWarning(
                    "Failed to restore Govee cloud state for {DeviceId} ({Sku}); retrying in {DelaySeconds} seconds. {ErrorCode}",
                    state.Target.DeviceId,
                    state.Target.Sku,
                    retryDelay.TotalSeconds,
                    GetErrorCode(ex));
            }
        }
    }

    private async Task ApplyInitialAsync(
        CloudRuntimeState state,
        DesiredCloudAction desired,
        PluginConfiguration config,
        string apiKey,
        Dictionary<string, GoveeCloudState> passStates,
        CancellationToken cancellationToken)
    {
        var cloudState = await GetCloudStateForPassAsync(
            apiKey,
            state.Target,
            passStates,
            cancellationToken).ConfigureAwait(false);

        if (cloudState.Online == false)
        {
            state.SkipUntil = DateTimeOffset.UtcNow.Add(ConditionRetryDelay);
            _logger.LogDebug(
                "Govee cloud device {DeviceId} reports offline; skipping {Action}.",
                state.Target.DeviceId,
                desired.Signature);
            return;
        }

        var lightIsKnownOff = desired.Kind == CloudActionKind.Power
            ? cloudState.PowerOn == false
            : cloudState.IsLightKnownOff();

        if (config.OnlyWhenLightIsOn && lightIsKnownOff)
        {
            state.SkipUntil = DateTimeOffset.UtcNow.Add(ConditionRetryDelay);
            _logger.LogDebug(
                "Govee cloud device {DeviceId} reports the light off; skipping {Action}.",
                state.Target.DeviceId,
                desired.Signature);
            return;
        }

        if (desired.Kind == CloudActionKind.Power)
        {
            var component = desired.Component
                ?? throw new InvalidOperationException("A cloud power action requires a component.");

            await _cloudClient.SetComponentPowerAsync(
                apiKey,
                state.Target.Sku,
                state.Target.DeviceId,
                component,
                desired.PowerOn,
                cancellationToken).ConfigureAwait(false);

            state.OriginalComponentOn = cloudState.GetComponentPower(component);
            state.CurrentPowerOn = desired.PowerOn;
            state.RestoreMode = desired.RestoreMode;
            state.RestorePowerOn = ComputeRestorePower(
                state.OriginalComponentOn,
                desired.PowerOn,
                desired.RestoreMode);
            state.FallbackRestoreBrightness = desired.FallbackRestoreBrightness;

            _logger.LogInformation(
                "Set Govee cloud component {Component} on {DeviceId} to {State}.",
                component,
                state.Target.DeviceId,
                desired.PowerOn ? "on" : "off");
        }
        else if (desired.Kind == CloudActionKind.ColorTemperature)
        {
            await _cloudClient.SetColorTemperatureAsync(
                apiKey,
                state.Target.Sku,
                state.Target.DeviceId,
                desired.ColorTemperatureK,
                cancellationToken).ConfigureAwait(false);

            state.OriginalState = cloudState;
            state.FallbackRestoreBrightness = desired.FallbackRestoreBrightness;

            _logger.LogInformation(
                "Set Govee cloud color temperature on {DeviceId} to {Kelvin} K.",
                state.Target.DeviceId,
                desired.ColorTemperatureK);
        }
        else
        {
            await ActivateCloudSceneAsync(apiKey, state.Target, desired, cancellationToken).ConfigureAwait(false);

            state.OriginalState = cloudState;
            state.FallbackRestoreBrightness = desired.FallbackRestoreBrightness;

            _logger.LogInformation(
                "Activated Govee Home scene {Scene} on {DeviceId}.",
                desired.SceneName,
                state.Target.DeviceId);
        }

        state.ApiKey = apiKey;
        state.IsApplied = true;
        state.ActionSignature = desired.Signature;
        state.RestorePending = false;
        state.SkipUntil = default;
    }

    private async Task ApplyTransitionAsync(
        CloudRuntimeState state,
        DesiredCloudAction desired,
        string apiKey,
        CancellationToken cancellationToken)
    {
        if (desired.Kind == CloudActionKind.Power)
        {
            var component = desired.Component
                ?? throw new InvalidOperationException("A cloud power action requires a component.");

            await _cloudClient.SetComponentPowerAsync(
                apiKey,
                state.Target.Sku,
                state.Target.DeviceId,
                component,
                desired.PowerOn,
                cancellationToken).ConfigureAwait(false);

            state.CurrentPowerOn = desired.PowerOn;
            state.RestoreMode = desired.RestoreMode;
            state.RestorePowerOn = ComputeRestorePower(
                state.OriginalComponentOn,
                desired.PowerOn,
                desired.RestoreMode);
            state.FallbackRestoreBrightness = desired.FallbackRestoreBrightness;

            _logger.LogInformation(
                "Adjusted Govee cloud component {Component} on {DeviceId} to {State}.",
                component,
                state.Target.DeviceId,
                desired.PowerOn ? "on" : "off");
        }
        else if (desired.Kind == CloudActionKind.ColorTemperature)
        {
            await _cloudClient.SetColorTemperatureAsync(
                apiKey,
                state.Target.Sku,
                state.Target.DeviceId,
                desired.ColorTemperatureK,
                cancellationToken).ConfigureAwait(false);

            state.FallbackRestoreBrightness = desired.FallbackRestoreBrightness;

            _logger.LogInformation(
                "Adjusted Govee cloud color temperature on {DeviceId} to {Kelvin} K.",
                state.Target.DeviceId,
                desired.ColorTemperatureK);
        }
        else
        {
            await ActivateCloudSceneAsync(apiKey, state.Target, desired, cancellationToken).ConfigureAwait(false);

            state.FallbackRestoreBrightness = desired.FallbackRestoreBrightness;

            _logger.LogInformation(
                "Changed Govee Home scene on {DeviceId} to {Scene}.",
                state.Target.DeviceId,
                desired.SceneName);
        }

        state.ApiKey = apiKey;
        state.ActionSignature = desired.Signature;
        state.SkipUntil = default;
    }

    private async Task ActivateCloudSceneAsync(
        string apiKey,
        CloudTarget target,
        DesiredCloudAction desired,
        CancellationToken cancellationToken)
    {
        using var sceneValue = JsonDocument.Parse(desired.SceneValue);

        await _cloudClient.ActivateSceneAsync(
            apiKey,
            target.Sku,
            target.DeviceId,
            desired.SceneType,
            desired.SceneInstance,
            sceneValue.RootElement,
            cancellationToken).ConfigureAwait(false);
    }

    private async Task<GoveeCloudState> GetCloudStateForPassAsync(
        string apiKey,
        CloudTarget target,
        Dictionary<string, GoveeCloudState> passStates,
        CancellationToken cancellationToken)
    {
        if (passStates.TryGetValue(target.DeviceId, out var cached))
        {
            return cached;
        }

        var state = await _cloudClient.GetStateAsync(
            apiKey,
            target.Sku,
            target.DeviceId,
            true,
            cancellationToken).ConfigureAwait(false);

        passStates[target.DeviceId] = state;
        return state;
    }

    private async Task RestoreStateAsync(
        CloudRuntimeState state,
        PluginConfiguration config,
        CancellationToken cancellationToken)
    {
        var apiKey = state.ApiKey;

        if (string.IsNullOrWhiteSpace(apiKey))
        {
            throw new GoveeCloudException(
                "no_api_key",
                "The Govee Developer API key is no longer available for restoration.");
        }

        if (state.Kind == CloudActionKind.Power)
        {
            var component = state.Component
                ?? throw new InvalidOperationException("A cloud power restore requires a component.");

            if (state.RestorePowerOn is bool restoreOn)
            {
                await _cloudClient.SetComponentPowerAsync(
                    apiKey,
                    state.Target.Sku,
                    state.Target.DeviceId,
                    component,
                    restoreOn,
                    cancellationToken).ConfigureAwait(false);

                _logger.LogInformation(
                    "Restored Govee cloud component {Component} on {DeviceId} to {State}.",
                    component,
                    state.Target.DeviceId,
                    restoreOn ? "on" : "off");
            }
            else
            {
                _logger.LogDebug(
                    "No restore was configured for Govee cloud component {Component} on {DeviceId}.",
                    component,
                    state.Target.DeviceId);
            }
        }
        else if (state.Kind == CloudActionKind.ColorTemperature)
        {
            await RestoreCloudColorTemperatureAsync(apiKey, state, cancellationToken).ConfigureAwait(false);
        }
        else
        {
            await RestoreCloudStateAsync(apiKey, state, config, cancellationToken).ConfigureAwait(false);
        }

        state.IsApplied = false;
        state.RestorePending = false;
        state.RestoreNotBefore = default;
        state.ActionSignature = null;
        state.OriginalComponentOn = null;
        state.OriginalState = null;
        state.RestorePowerOn = null;
        state.CurrentPowerOn = null;
        state.RestoreMode = "previous";
        state.FallbackRestoreBrightness = null;
        state.SkipUntil = default;
    }

    private async Task RestoreCloudColorTemperatureAsync(
        string apiKey,
        CloudRuntimeState state,
        CancellationToken cancellationToken)
    {
        var original = state.OriginalState;

        if (original is null)
        {
            _logger.LogDebug(
                "No previous cloud state is available for {DeviceId}; color-temperature restore skipped.",
                state.Target.DeviceId);
            return;
        }

        if (original.PowerOn == false)
        {
            await _cloudClient.SetPowerSwitchAsync(
                apiKey,
                state.Target.Sku,
                state.Target.DeviceId,
                false,
                cancellationToken).ConfigureAwait(false);

            _logger.LogInformation(
                "Restored Govee cloud device {DeviceId} to its previous off state.",
                state.Target.DeviceId);
            return;
        }

        if (original.MainLightOn == false)
        {
            await _cloudClient.SetComponentPowerAsync(
                apiKey,
                state.Target.Sku,
                state.Target.DeviceId,
                CloudPowerComponent.MainLight,
                false,
                cancellationToken).ConfigureAwait(false);

            _logger.LogInformation(
                "Restored Govee cloud main light on {DeviceId} to its previous off state.",
                state.Target.DeviceId);
            return;
        }

        if (original.ColorTemperatureK is > 0)
        {
            await _cloudClient.SetColorTemperatureAsync(
                apiKey,
                state.Target.Sku,
                state.Target.DeviceId,
                original.ColorTemperatureK.Value,
                cancellationToken).ConfigureAwait(false);

            _logger.LogInformation(
                "Restored Govee cloud color temperature on {DeviceId} to {Kelvin} K.",
                state.Target.DeviceId,
                original.ColorTemperatureK.Value);
        }
        else if (original.ColorRgb is > 0)
        {
            await _cloudClient.SetColorRgbAsync(
                apiKey,
                state.Target.Sku,
                state.Target.DeviceId,
                original.ColorRgb.Value,
                cancellationToken).ConfigureAwait(false);

            _logger.LogInformation(
                "Restored Govee cloud color on {DeviceId}.",
                state.Target.DeviceId);
        }
        else
        {
            _logger.LogDebug(
                "No previous color or color temperature is available for {DeviceId}; restore skipped.",
                state.Target.DeviceId);
        }
    }

    private async Task RestoreCloudStateAsync(
        string apiKey,
        CloudRuntimeState state,
        PluginConfiguration config,
        CancellationToken cancellationToken)
    {
        var original = state.OriginalState;

        if (original is null)
        {
            _logger.LogDebug(
                "No previous cloud state is available for {DeviceId}; restore skipped.",
                state.Target.DeviceId);
            return;
        }

        if (original.PowerOn == false)
        {
            await _cloudClient.SetPowerSwitchAsync(
                apiKey,
                state.Target.Sku,
                state.Target.DeviceId,
                false,
                cancellationToken).ConfigureAwait(false);

            _logger.LogInformation(
                "Restored Govee cloud device {DeviceId} to its previous off state.",
                state.Target.DeviceId);
            return;
        }

        if (original.PowerOn == true)
        {
            await _cloudClient.SetPowerSwitchAsync(
                apiKey,
                state.Target.Sku,
                state.Target.DeviceId,
                true,
                cancellationToken).ConfigureAwait(false);
        }

        if (original.ColorTemperatureK is > 0)
        {
            await _cloudClient.SetColorTemperatureAsync(
                apiKey,
                state.Target.Sku,
                state.Target.DeviceId,
                original.ColorTemperatureK.Value,
                cancellationToken).ConfigureAwait(false);
        }
        else if (original.ColorRgb is > 0)
        {
            await _cloudClient.SetColorRgbAsync(
                apiKey,
                state.Target.Sku,
                state.Target.DeviceId,
                original.ColorRgb.Value,
                cancellationToken).ConfigureAwait(false);
        }

        var brightness = config.RestorePreviousBrightness && original.Brightness.HasValue
            ? original.Brightness.Value
            : state.FallbackRestoreBrightness ?? 100;

        await _cloudClient.SetBrightnessAsync(
            apiKey,
            state.Target.Sku,
            state.Target.DeviceId,
            Math.Clamp(brightness, 1, 100),
            cancellationToken).ConfigureAwait(false);

        _logger.LogInformation(
            "Restored previous light state on Govee cloud device {DeviceId}.",
            state.Target.DeviceId);

        if (original.MainLightOn == false)
        {
            await _cloudClient.SetComponentPowerAsync(
                apiKey,
                state.Target.Sku,
                state.Target.DeviceId,
                CloudPowerComponent.MainLight,
                false,
                cancellationToken).ConfigureAwait(false);

            _logger.LogInformation(
                "Restored Govee cloud main light on {DeviceId} to its previous off state.",
                state.Target.DeviceId);
        }
    }

    private static void UpdateRestoreSettings(CloudRuntimeState state, DesiredCloudAction desired)
    {
        if (desired.Kind == CloudActionKind.Power)
        {
            if (!string.Equals(state.RestoreMode, desired.RestoreMode, StringComparison.Ordinal))
            {
                state.RestoreMode = desired.RestoreMode;
                state.RestorePowerOn = ComputeRestorePower(
                    state.OriginalComponentOn,
                    state.CurrentPowerOn ?? desired.PowerOn,
                    desired.RestoreMode);
            }
        }
        else
        {
            state.FallbackRestoreBrightness = desired.FallbackRestoreBrightness;
        }
    }

    private void HandleApplyFailure(CloudRuntimeState state, Exception ex, DesiredCloudAction desired)
    {
        var retryDelay = GetRetryDelay(ex);
        state.SkipUntil = DateTimeOffset.UtcNow.Add(retryDelay);

        _logger.LogWarning(
            "Failed to apply Govee cloud action {Action} on {DeviceId} ({Sku}); retrying in {DelaySeconds} seconds. {ErrorCode}",
            desired.Signature,
            state.Target.DeviceId,
            state.Target.Sku,
            retryDelay.TotalSeconds,
            GetErrorCode(ex));
    }

    private static TimeSpan GetRetryDelay(Exception ex)
    {
        if (ex is GoveeCloudException cloudException)
        {
            if (cloudException.RetryAfter.HasValue)
            {
                return ClampRetryDelay(cloudException.RetryAfter.Value);
            }

            return cloudException.ErrorCode switch
            {
                "invalid_api_key" or "no_api_key" => TimeSpan.FromSeconds(60),
                "rate_limited" => TimeSpan.FromSeconds(30),
                "cloud_unreachable" => TimeSpan.FromSeconds(15),
                "invalid_device" => TimeSpan.FromSeconds(30),
                _ => TimeSpan.FromSeconds(5)
            };
        }

        return TimeSpan.FromSeconds(5);
    }

    private static TimeSpan ClampRetryDelay(TimeSpan delay)
    {
        if (delay < TimeSpan.FromSeconds(1))
        {
            return TimeSpan.FromSeconds(1);
        }

        return delay > TimeSpan.FromSeconds(300)
            ? TimeSpan.FromSeconds(300)
            : delay;
    }

    private static string GetErrorCode(Exception ex)
    {
        return ex is GoveeCloudException cloudException ? cloudException.ErrorCode : "unexpected_error";
    }

    private static DesiredCloudAction ResolveDesiredAction(IReadOnlyList<CloudMappingAction> activeActions)
    {
        var target = activeActions[0].Target;

        if (target.Kind == CloudActionKind.Power)
        {
            var selected = activeActions.FirstOrDefault(action =>
                    action.Kind == CloudActionKind.Power
                    && action.Component == target.Component
                    && !action.PowerOn)
                ?? activeActions.FirstOrDefault(action =>
                    action.Kind == CloudActionKind.Power
                    && action.Component == target.Component);

            if (selected is null)
            {
                throw new InvalidOperationException("No Govee cloud power action could be resolved.");
            }

            return new DesiredCloudAction(
                target,
                CloudActionKind.Power,
                selected.Component,
                selected.PowerOn,
                selected.RestoreMode,
                string.Empty,
                string.Empty,
                string.Empty,
                string.Empty,
                ClampBrightness(selected.Mapping.RestoreBrightness),
                "cloud-power:" + (selected.PowerOn ? "on" : "off"));
        }

        if (target.Kind == CloudActionKind.ColorTemperature)
        {
            var temperature = activeActions.FirstOrDefault(action =>
                action.Kind == CloudActionKind.ColorTemperature);

            if (temperature is null)
            {
                throw new InvalidOperationException("No Govee cloud color-temperature action could be resolved.");
            }

            return new DesiredCloudAction(
                target,
                CloudActionKind.ColorTemperature,
                null,
                false,
                temperature.RestoreMode,
                string.Empty,
                string.Empty,
                string.Empty,
                string.Empty,
                ClampBrightness(temperature.Mapping.RestoreBrightness),
                "cloud-temperature:" + temperature.ColorTemperatureK.ToString(System.Globalization.CultureInfo.InvariantCulture),
                temperature.ColorTemperatureK);
        }

        var scene = activeActions.FirstOrDefault(action => action.Kind == CloudActionKind.Scene);

        if (scene is null)
        {
            throw new InvalidOperationException("No Govee Home scene action could be resolved.");
        }

        return new DesiredCloudAction(
            target,
            CloudActionKind.Scene,
            null,
            false,
            scene.RestoreMode,
            scene.SceneType,
            scene.SceneInstance,
            scene.SceneValue,
            scene.SceneName,
            ClampBrightness(scene.Mapping.RestoreBrightness),
            "cloud-scene:" + scene.SceneType + ":" + scene.SceneInstance + ":" + scene.SceneValue);
    }

    private static bool? ComputeRestorePower(bool? originalPower, bool targetPower, string restoreMode)
    {
        return restoreMode switch
        {
            "on" => true,
            "off" => false,
            "none" => null,
            _ => originalPower ?? !targetPower
        };
    }

    private static bool TryCreateMappingAction(GoveeMapping mapping, out CloudMappingAction? action)
    {
        action = null;

        if (!IsCloudMapping(mapping))
        {
            return false;
        }

        var deviceId = mapping.CloudDeviceId?.Trim() ?? string.Empty;
        var sku = mapping.CloudSku?.Trim() ?? string.Empty;

        if (deviceId.Length == 0 || sku.Length == 0)
        {
            return false;
        }

        var restoreMode = NormalizeRestoreMode(mapping.CloudRestoreMode);
        var actionName = mapping.Action?.Trim() ?? string.Empty;

        if (string.Equals(actionName, "cloudColorTemperature", StringComparison.OrdinalIgnoreCase))
        {
            var temperatureTarget = new CloudTarget(deviceId, sku, CloudActionKind.ColorTemperature, null);
            action = new CloudMappingAction(
                mapping,
                temperatureTarget,
                false,
                restoreMode,
                string.Empty,
                string.Empty,
                string.Empty,
                string.Empty,
                Math.Clamp(mapping.ColorTemperatureK, 1000, 10000));
            return true;
        }

        if (string.Equals(actionName, "cloudScene", StringComparison.OrdinalIgnoreCase))
        {
            var sceneType = mapping.CloudSceneType?.Trim() ?? string.Empty;
            var sceneInstance = mapping.CloudSceneInstance?.Trim() ?? string.Empty;
            var sceneValue = mapping.CloudSceneValue?.Trim() ?? string.Empty;

            if (sceneType.Length == 0
                || sceneInstance.Length == 0
                || sceneValue.Length == 0
                || !IsValidJson(sceneValue))
            {
                return false;
            }

            var sceneName = string.IsNullOrWhiteSpace(mapping.CloudSceneName)
                ? "Govee Home scene"
                : mapping.CloudSceneName.Trim();
            var sceneTarget = new CloudTarget(deviceId, sku, CloudActionKind.Scene, null);
            action = new CloudMappingAction(
                mapping,
                sceneTarget,
                false,
                restoreMode,
                sceneType,
                sceneInstance,
                sceneValue,
                sceneName);
            return true;
        }

        CloudPowerComponent? component;
        bool powerOn;

        if (string.Equals(actionName, "cloudMainOff", StringComparison.OrdinalIgnoreCase)
            || string.Equals(actionName, "cloudMainOn", StringComparison.OrdinalIgnoreCase))
        {
            component = CloudPowerComponent.MainLight;
            powerOn = string.Equals(actionName, "cloudMainOn", StringComparison.OrdinalIgnoreCase);
        }
        else if (string.Equals(actionName, "cloudBackgroundOff", StringComparison.OrdinalIgnoreCase)
            || string.Equals(actionName, "cloudBackgroundOn", StringComparison.OrdinalIgnoreCase))
        {
            component = CloudPowerComponent.BackgroundLight;
            powerOn = string.Equals(actionName, "cloudBackgroundOn", StringComparison.OrdinalIgnoreCase);
        }
        else if (string.Equals(actionName, "cloudFanOff", StringComparison.OrdinalIgnoreCase)
            || string.Equals(actionName, "cloudFanOn", StringComparison.OrdinalIgnoreCase))
        {
            component = CloudPowerComponent.Fan;
            powerOn = string.Equals(actionName, "cloudFanOn", StringComparison.OrdinalIgnoreCase);
        }
        else
        {
            return false;
        }

        var target = new CloudTarget(deviceId, sku, CloudActionKind.Power, component);
        action = new CloudMappingAction(
            mapping,
            target,
            powerOn,
            restoreMode,
            string.Empty,
            string.Empty,
            string.Empty,
            string.Empty);
        return true;
    }

    private static bool IsCloudMapping(GoveeMapping mapping)
    {
        return string.Equals(mapping.ConnectionType, "cloud", StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsValidJson(string value)
    {
        try
        {
            using var document = JsonDocument.Parse(value);
            return document.RootElement.ValueKind != JsonValueKind.Undefined;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    private static string NormalizeRestoreMode(string? value)
    {
        var mode = value?.Trim() ?? string.Empty;

        if (string.Equals(mode, "on", StringComparison.OrdinalIgnoreCase))
        {
            return "on";
        }

        if (string.Equals(mode, "off", StringComparison.OrdinalIgnoreCase))
        {
            return "off";
        }

        if (string.Equals(mode, "none", StringComparison.OrdinalIgnoreCase))
        {
            return "none";
        }

        return "previous";
    }

    private static int ClampBrightness(int value)
    {
        return Math.Clamp(value, 1, 100);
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
        using var timeout = new CancellationTokenSource(ShutdownRestoreTimeout);

        foreach (var state in _states.Values.Where(state => state.IsApplied).ToList())
        {
            try
            {
                await RestoreStateAsync(state, config, timeout.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                _logger.LogWarning(
                    "Timed out while restoring Govee cloud state for {DeviceId} during shutdown.",
                    state.Target.DeviceId);
                break;
            }
            catch (Exception ex)
            {
                _logger.LogError(
                    ex,
                    "Failed to restore Govee cloud state for {DeviceId} during shutdown.",
                    state.Target.DeviceId);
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

    private enum CloudActionKind
    {
        Power,
        ColorTemperature,
        Scene
    }

    private sealed class CloudTarget
    {
        public CloudTarget(
            string deviceId,
            string sku,
            CloudActionKind kind,
            CloudPowerComponent? component)
        {
            DeviceId = deviceId;
            Sku = sku;
            Kind = kind;
            Component = component;
            Key = kind switch
            {
                CloudActionKind.Scene => deviceId + "|scene",
                CloudActionKind.ColorTemperature => deviceId + "|colorTemperature",
                _ => deviceId + "|power|" + component
            };
        }

        public string DeviceId { get; }

        public string Sku { get; }

        public CloudActionKind Kind { get; }

        public CloudPowerComponent? Component { get; }

        public string Key { get; }
    }

    private sealed class CloudMappingAction
    {
        public CloudMappingAction(
            GoveeMapping mapping,
            CloudTarget target,
            bool powerOn,
            string restoreMode,
            string sceneType,
            string sceneInstance,
            string sceneValue,
            string sceneName,
            int colorTemperatureK = 0)
        {
            Mapping = mapping;
            Target = target;
            Kind = target.Kind;
            Component = target.Component;
            PowerOn = powerOn;
            RestoreMode = restoreMode;
            SceneType = sceneType;
            SceneInstance = sceneInstance;
            SceneValue = sceneValue;
            SceneName = sceneName;
            ColorTemperatureK = colorTemperatureK;
        }

        public GoveeMapping Mapping { get; }

        public CloudTarget Target { get; }

        public CloudActionKind Kind { get; }

        public CloudPowerComponent? Component { get; }

        public bool PowerOn { get; }

        public string RestoreMode { get; }

        public string SceneType { get; }

        public string SceneInstance { get; }

        public string SceneValue { get; }

        public string SceneName { get; }

        public int ColorTemperatureK { get; }
    }

    private sealed class DesiredCloudAction
    {
        public DesiredCloudAction(
            CloudTarget target,
            CloudActionKind kind,
            CloudPowerComponent? component,
            bool powerOn,
            string restoreMode,
            string sceneType,
            string sceneInstance,
            string sceneValue,
            string sceneName,
            int fallbackRestoreBrightness,
            string signature,
            int colorTemperatureK = 0)
        {
            Target = target;
            Kind = kind;
            Component = component;
            PowerOn = powerOn;
            RestoreMode = restoreMode;
            SceneType = sceneType;
            SceneInstance = sceneInstance;
            SceneValue = sceneValue;
            SceneName = sceneName;
            FallbackRestoreBrightness = fallbackRestoreBrightness;
            Signature = signature;
            ColorTemperatureK = colorTemperatureK;
        }

        public CloudTarget Target { get; }

        public CloudActionKind Kind { get; }

        public CloudPowerComponent? Component { get; }

        public bool PowerOn { get; }

        public string RestoreMode { get; }

        public string SceneType { get; }

        public string SceneInstance { get; }

        public string SceneValue { get; }

        public string SceneName { get; }

        public int FallbackRestoreBrightness { get; }

        public string Signature { get; }

        public int ColorTemperatureK { get; }
    }

    private sealed class CloudRuntimeState
    {
        public CloudRuntimeState(CloudTarget target)
        {
            Target = target;
        }

        public CloudTarget Target { get; }

        public CloudActionKind Kind => Target.Kind;

        public CloudPowerComponent? Component => Target.Component;

        public string ApiKey { get; set; } = string.Empty;

        public bool IsApplied { get; set; }

        public bool RestorePending { get; set; }

        public DateTimeOffset RestoreNotBefore { get; set; }

        public DateTimeOffset SkipUntil { get; set; }

        public string? ActionSignature { get; set; }

        public bool? OriginalComponentOn { get; set; }

        public bool? CurrentPowerOn { get; set; }

        public bool? RestorePowerOn { get; set; }

        public string RestoreMode { get; set; } = "previous";

        public GoveeCloudState? OriginalState { get; set; }

        public int? FallbackRestoreBrightness { get; set; }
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
