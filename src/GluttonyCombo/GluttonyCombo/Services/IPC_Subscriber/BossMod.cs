#region

using Dalamud;
using Dalamud.Plugin.Ipc;
using ECommons;
using ECommons.DalamudServices;
using ECommons.EzIpcManager;
using ECommons.Logging;
using ECommons.Reflection;
using GluttonyCombo.Services.IPC;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Numerics;
using System.Runtime.CompilerServices;

// ReSharper disable InlineTemporaryVariable

#endregion

namespace GluttonyCombo.Services.IPC_Subscriber;

internal sealed class BossModIPC(
    string pluginName,
    Version validVersion)
    : ReusableIPC(pluginName, validVersion)
{
    private bool IsRebornInstance => PluginName.Contains("Reborn", StringComparison.Ordinal);

    // BMR IPCV2 (7.5.8.40+) registers all endpoints under "BossModReborn." and removes Presets.* / AI.GetPreset.
    // Original BossMod (vbm) and BMR <= 7.5.8.39 register under "BossMod.".
    private ICallGateSubscriber<(int, int)>? _v2ApiVersion;
    private ICallGateSubscriber<bool>? _v2HasEntries;
    private ICallGateSubscriber<DateTime>? _v2LastModified;
    private ICallGateSubscriber<Vector3, Vector3, bool>? _v2IsDashSafe;
    private ICallGateSubscriber<Vector3, Vector3, bool>? _legacyIsDashSafe;
    private ICallGateSubscriber<string?, string?>? _v2ConfigGet;
    private ICallGateSubscriber<List<string>, bool, List<string>>? _v2Configuration;
    private ICallGateSubscriber<List<string>, List<string>>? _v2SetTransient;
    private ICallGateSubscriber<bool>? _v2AiIsEnabled;
    private ICallGateSubscriber<bool>? _v2PlanExecutedByBossMod;
    private ICallGateSubscriber<bool>? _v2PlanIsSuspended;

    internal bool IsIpcV2
    {
        get
        {
            if (!IsRebornInstance)
                return false;
            _v2ApiVersion ??= Svc.PluginInterface.GetIpcSubscriber<(int, int)>("BossModReborn.ApiVersion");
            return _v2ApiVersion.HasFunction;
        }
    }

    private string? ReadV2Config(string path)
    {
        _v2ConfigGet ??= Svc.PluginInterface.GetIpcSubscriber<string?, string?>("BossModReborn.Config.Get");
        return _v2ConfigGet.HasFunction
            ? IpcStallTrace.Time("Config.Get", () => _v2ConfigGet.InvokeFunc(path))
            : null;
    }

    private bool ReadV2AiEnabled()
    {
        _v2AiIsEnabled ??= Svc.PluginInterface.GetIpcSubscriber<bool>("BossModReborn.AI.IsEnabled");
        return _v2AiIsEnabled.HasFunction && IpcStallTrace.Time("AI.IsEnabled", _v2AiIsEnabled.InvokeFunc);
    }

    private bool IsPluginLoaded()
    {
        if (PluginIsLoaded)
            return true;

        PluginLog.Debug($"[ConflictingPlugins] [{PluginName}] " +
                        $"Plugin is not loaded.");
        return false;
    }

    private bool HasAutomaticActionsQueuedCore()
    {
        if (!IsEnabled)
        {
            PluginLog.Debug($"[ConflictingPlugins] [{PluginName}] " +
                            $"IPC is not enabled.");
            return false;
        }

        try
        {
            bool hasEntries;
            if (IsRebornInstance)
            {
                _v2HasEntries ??= Svc.PluginInterface.GetIpcSubscriber<bool>("BossModReborn.Rotation.ActionQueue.HasEntries");
                hasEntries = _v2HasEntries.HasFunction
                    ? IpcStallTrace.Time("ActionQueue.HasEntries", _v2HasEntries.InvokeFunc)
                    : IpcStallTrace.Time("ActionQueue.HasEntries", _hasEntries);
            }
            else
            {
                hasEntries = IpcStallTrace.Time("ActionQueue.HasEntries", _hasEntries);
            }
            PluginLog.Verbose(
                $"[ConflictingPlugins] [{PluginName}] `ActionQueue.HasEntries`: " +
                hasEntries);
            return hasEntries;
        }
        catch (Exception e)
        {
            PluginLog.Warning($"[ConflictingPlugins] [{PluginName}] " +
                              $"`ActionQueue.HasEntries` failed:" +
                              e.ToStringFull());
            return false;
        }
    }

    // Upstream (WrathCombo c06bf39277 "swap to vbm ipc's"): every non-reborn BossMod read goes through
    // BossMod's own vbm IPC surface instead of the TickService reflection walk. The fork keeps its
    // IpcStallTrace timing on the call.
    private bool CallIpc(Func<bool> ipc, string name)
    {
        if (!IsEnabled)
        {
            PluginLog.Debug($"[ConflictingPlugins] [{PluginName}] " +
                            $"IPC is not enabled.");
            return false;
        }

        try
        {
            var result = IpcStallTrace.Time(name, ipc);
            PluginLog.Verbose(
                $"[ConflictingPlugins] [{PluginName}] `{name}`: {result}");
            return result;
        }
        catch (Exception e)
        {
            PluginLog.Warning($"[ConflictingPlugins] [{PluginName}] " +
                              $"`{name}` failed: " +
                              e.ToStringFull());
            return false;
        }
    }

    private object? GetManualQueueConfig(object? amex)
    {
        if (amex is null)
        {
            PluginLog.Debug(
                $"[ConflictingPlugins] [{PluginName}] Could not access AMEx field");
            return null;
        }

        var manualQueue = amex.GetFoP("_manualQueue");
        if (manualQueue is null)
        {
            PluginLog.Debug(
                $"[ConflictingPlugins] [{PluginName}] Could not access AMEx.Manual field");
            return null;
        }

        var manualQueueConfig = manualQueue.GetFoP("_config");
        if (manualQueueConfig is null)
            PluginLog.Debug(
                $"[ConflictingPlugins] [{PluginName}] Could not access AMEx.Manual.Config field");

        return manualQueueConfig;
    }

    private bool IsManualQueueSettingEnabled(
        object? amex,
        string settingName,
        string settingLogName)
    {
        var manualQueueConfig = GetManualQueueConfig(amex);
        if (manualQueueConfig is null)
            return false;

        var enabled = manualQueueConfig.GetFoP<bool>(settingName);
        PluginLog.Verbose(
            $"[ConflictingPlugins] [{PluginName}] `{settingLogName}`: {enabled}");
        return enabled;
    }

    public bool HasAutomaticActionsQueued() => HasAutomaticActionsQueuedCore();

    // Upstream (WrathCombo c06bf39277 "swap to vbm ipc's") deleted the TickService/_wndRotation
    // reflection walk in favour of BossMod's own vbm IPC (CallIpc above); the fork's reborn reads were
    // already on stock BMR IPC (ActivePresetVerdict below), so both the fork's vbm walkers (GetTickService,
    // GetRotationManager, GetModules, GetModuleTypes, GetPresets, IsAutoTargetModule, GetIndexedItems) and
    // upstream's reborn replacements (GetReborn*) are gone.
    // ------------------------------------------------------------------ BossMod Reborn: stock preset IPC

    private bool _presetCached;
    private string? _presetCachedName;
    private DateTime _presetCachedStamp;
    private DateTime _presetCachedAtUtc;
    private BossModPresetVerdict _presetVerdict;

    /// <summary>
    ///     Fork (bst1013): the last preset verdict read by <see cref="ActivePresetVerdict"/> (default before the
    ///     first read). The conflict warnings name the preset and the job-action module from it.
    /// </summary>
    internal BossModPresetVerdict LastPresetVerdict => _presetVerdict;

    /// <summary>
    ///     Fork (bst1013): what BossMod Reborn's active preset does, from stock IPC only:
    ///     <c>Presets.GetForceDisabled</c>, <c>Presets.GetActive</c>, then <c>Presets.Get(name)</c> (the preset as
    ///     JSON) when the name or <c>Configuration.LastModified</c> changed or the cached answer is a minute old.
    ///     Decision logic in <see cref="BossModRebornState"/> (harness-proven). Throws when an IPC call fails or
    ///     the reply cannot be read, so the calling probe reports it by name.
    /// </summary>
    internal BossModPresetVerdict ActivePresetVerdict()
    {
        var forceDisabled = IpcStallTrace.Time("Presets.GetForceDisabled", _presetsGetForceDisabled);
        var name = forceDisabled ? null : IpcStallTrace.Time("Presets.GetActive", _presetsGetActive);
        var stamp = LastModified();
        var now = DateTime.UtcNow;
        if (!BossModRebornState.PresetNeedsRead(_presetCached, _presetCachedName, _presetCachedStamp,
                _presetCachedAtUtc, name, stamp, now))
            return _presetVerdict;

        var json = string.IsNullOrEmpty(name)
            ? null
            : IpcStallTrace.Time("Presets.Get", () => _presetsGet(name));
        _presetVerdict = BossModRebornState.EvaluatePreset(name, forceDisabled, json);
        _presetCached = true;
        _presetCachedName = name;
        _presetCachedStamp = stamp;
        _presetCachedAtUtc = now;
        PluginLog.Verbose(
            $"[ConflictingPlugins] [{PluginName}] Active preset read: {_presetVerdict}");

        if (_presetVerdict.ParseError is { } error)
            throw new InvalidOperationException(
                $"`Presets.Get` reply for the active preset could not be read ({error})");
        return _presetVerdict;
    }

    public bool IsAutoTargetingEnabled(bool isReborn)
    {
        if (!isReborn)
            return CallIpc(_isAutoTargetActive, "Rotation.IsAutoTargetActive");

        if (!IsPluginLoaded())
            return false;

        if (IsIpcV2)
        {
            _presetVerdict = default;
            var aiEnabled = ReadV2AiEnabled();
            if (!aiEnabled)
                return false;
            return BossModRebornState.V2AutoTargetActive(
                aiEnabled,
                ReadV2Config("ai.AllowActions"),
                ReadV2Config("ai.AutoTarget"));
        }

        return ActivePresetVerdict().AutoTarget;
    }

    public bool IsUsingCustomQueuing() =>
        CallIpc(_isManualQueueEnabled, "Rotation.ActionTweaks.IsManualQueueEnabled");

    public bool IsUsingAutorotation(bool isReborn)
    {
        if (!isReborn)
            return CallIpc(_isAutorotationActive, "Rotation.IsAutorotationActive");

        if (!IsPluginLoaded())
            return false;

        if (IsIpcV2)
        {
            _presetVerdict = default;
            _v2PlanExecutedByBossMod ??= Svc.PluginInterface.GetIpcSubscriber<bool>("BossModReborn.Plan.IsExecutedByBossMod");
            _v2PlanIsSuspended ??= Svc.PluginInterface.GetIpcSubscriber<bool>("BossModReborn.Plan.IsSuspended");
            var executed = _v2PlanExecutedByBossMod.HasFunction &&
                           IpcStallTrace.Time("Plan.IsExecutedByBossMod", _v2PlanExecutedByBossMod.InvokeFunc);
            var suspended = _v2PlanIsSuspended.HasFunction &&
                            IpcStallTrace.Time("Plan.IsSuspended", _v2PlanIsSuspended.InvokeFunc);
            return BossModRebornState.V2PlanPressesActions(executed, suspended);
        }

        return ActivePresetVerdict().Autorotation;
    }

    public bool HasAutomaticActionsQueuedReborn() => HasAutomaticActionsQueuedCore();

    /// <summary>
    ///     Fork (bst1013): BossMod Reborn's "Use custom queueing for manually pressed actions", read through
    ///     BMR IPCV2 <c>BossModReborn.Config.Get("actions.tweaks.UseManualQueue2")</c> on 7.5.8.40+ or the
    ///     legacy <c>Configuration</c> console IPC (<c>["ActionTweaksConfig", "UseManualQueue"]</c>, never saved)
    ///     on &lt;= 7.5.8.39.
    /// </summary>
    public bool IsUsingCustomQueuingReborn()
    {
        if (!IsPluginLoaded())
            return false;

        bool customQueuingEnabled;
        if (IsIpcV2)
        {
            customQueuingEnabled = BossModRebornState.V2CustomQueuingEnabled(
                ReadV2Config("actions.tweaks.UseManualQueue2"),
                ReadV2Config("actions.tweaks.UseManualQueue"));
        }
        else
        {
            _v2Configuration ??= Svc.PluginInterface.GetIpcSubscriber<List<string>, bool, List<string>>("BossModReborn.Configuration");
            var reply = _v2Configuration.HasFunction
                ? IpcStallTrace.Time("Configuration", () => _v2Configuration.InvokeFunc(["ActionTweaksConfig", "UseManualQueue"], false))
                : IpcStallTrace.Time("Configuration", () => _configuration(["ActionTweaksConfig", "UseManualQueue"], false));
            customQueuingEnabled = BossModRebornState.ConsoleBool(reply) == true;
        }

        PluginLog.Verbose(
            $"[ConflictingPlugins] [{PluginName}] `ManualQueue.Enabled`: {customQueuingEnabled}");

        return customQueuingEnabled;
    }

    public bool IsAITargetingEnabled(bool isReborn)
    {
        if (!isReborn)
            return CallIpc(_isAiAutoTargetEnabled, "AI.IsAutoTargetEnabled");

        if (!IsPluginLoaded())
            return false;

        if (IsIpcV2)
        {
            var aiEnabled = ReadV2AiEnabled();
            if (!aiEnabled)
                return false;
            return BossModRebornState.V2AiTargetsOnItsOwn(
                aiEnabled,
                ReadV2Config("ai.AllowActions"),
                ReadV2Config("ai.PickTargets"),
                ReadV2Config("ai.ManualTarget2"));
        }

        // Fork (bst1013): BMR <= 7.5.8.39 AI picks targets only with the AI on, an AI preset chosen, ForbidActions
        // off and ManualTarget off (AI/AIBehaviour.cs). AI on/off is not published on <= 7.5.8.39, so that one bit
        // stays a reflection read of AIManager.Beh; the rest comes from stock IPC (AI.GetPreset, Configuration).
        var aiOn = Plugin.GetFoP("_ai")?.GetFoP("Beh") is not null;
        if (!aiOn)
            return false;

        return BossModRebornState.AiTargetsOnItsOwn(
            aiOn,
            IpcStallTrace.Time("AI.GetPreset", _aiGetPreset),
            IpcStallTrace.Time("Configuration", () => _configuration(["AIConfig", "ManualTarget"], false)),
            IpcStallTrace.Time("Configuration", () => _configuration(["AIConfig", "ForbidActions"], false)));
    }

    public DateTime LastModified()
    {
        if (!IsEnabled) return DateTime.MinValue;

        try
        {
            if (IsRebornInstance)
            {
                _v2LastModified ??= Svc.PluginInterface.GetIpcSubscriber<DateTime>("BossModReborn.Configuration.LastModified");
                if (_v2LastModified.HasFunction)
                    return IpcStallTrace.Time("Configuration.LastModified", _v2LastModified.InvokeFunc);
            }
            return IpcStallTrace.Time("Configuration.LastModified", _lastModified);
        }
        catch (Exception e)
        {
            PluginLog.Warning($"[ConflictingPlugins] [{PluginName}] " +
                              $"`Configuration.LastModified` failed: " +
                              e.ToStringFull());
            return DateTime.MinValue;
        }
    }

    public void SetMaxDistanceToTarget(float distance)
    {
        if (!PluginIsLoaded)
        {
            PluginLog.Debug($"[ConflictingPlugins] [{PluginName}] " +
                            $"Plugin is not loaded.");
            return;
        }

        try
        {
            var ai = Plugin.GetFoP("_ai");
            if (ai == null)
            {
                PluginLog.Debug(
                    $"[ConflictingPlugins] [{PluginName}] Could not access _ai field");
                return;
            }

            var aiConfig = ai.GetFoP("Config") ?? ai.GetFoP("_config");
            if (aiConfig == null)
            {
                PluginLog.Debug(
                    $"[ConflictingPlugins] [{PluginName}] Could not access AI.Config field");
                return;
            }

            aiConfig.SetFoP("MaxDistanceToTarget", distance);
            PluginLog.Debug($"[ConflictingPlugins] [{PluginName}] Set MaxDistanceToTarget to {distance}");
        }
        catch (Exception e)
        {
            PluginLog.Warning($"[ConflictingPlugins] [{PluginName}] " +
                              $"Failed to set MaxDistanceToTarget: " +
                              e.ToStringFull());
        }
    }

    private readonly IpcEndpointLatch _setTransientLatch = new();
    /// <summary>
    ///     Fork (bst1013): BossMod Reborn's AI distance for the current role, as a TRANSIENT override through
    ///     stock <c>Configuration.SetTransient(["AIConfig", "MaxDistanceToTarget", value])</c> (BMR
    ///     Config/ConfigRoot.cs SetTransient): the user's saved value stays in BMR's file and returns on restart,
    ///     and a value the user sets while it is overridden wins. The reflection write this replaces changed the
    ///     live node, which BMR then saved over the user's own value. <c>Configuration.ClearTransient</c> is never
    ///     called: it restores every plugin's overrides, not only ours. BMR builds before 7.5.6.34 do not register
    ///     SetTransient; then nothing is written and that is said once.
    /// </summary>
    public void SetMaxDistanceToTargetTransient(float distance)
    {
        if (!TryGetProviderGeneration(out var generation) || !_setTransientLatch.ShouldCall(generation))
            return;

        // BMR 7.5.8.39+ / IPCV2 replaced single AIConfig.MaxDistanceToTarget with native per-role
        // DistanceThresholds; latch once per provider generation when the legacy field is absent so
        // job switches stop calling SetTransient and emit no warnings.
        if (IsIpcV2 && ReadV2Config("ai.MaxDistanceToTarget") is null)
        {
            if (_setTransientLatch.RecordMissing(generation))
                PluginLog.Debug($"[ConflictingPlugins] [{PluginName}] BMR IPCV2 uses native per-role DistanceThresholds; skipping legacy MaxDistanceToTarget override.");
            return;
        }

        // BMR parses the value with float.Parse in the calling thread's culture; IPC runs on this thread.
        var args = BossModRebornState.MaxDistanceTransientArgs(distance, CultureInfo.CurrentCulture);
        try
        {
            _v2SetTransient ??= Svc.PluginInterface.GetIpcSubscriber<List<string>, List<string>>("BossModReborn.Configuration.SetTransient");
            var problems = _v2SetTransient.HasFunction
                ? IpcStallTrace.Time("Configuration.SetTransient", () => _v2SetTransient.InvokeFunc(args))
                : IpcStallTrace.Time("Configuration.SetTransient", () => _setTransient(args));
            if (BossModRebornState.IsMissingFieldRefusal(problems, "MaxDistanceToTarget"))
            {
                if (_setTransientLatch.RecordMissing(generation))
                    PluginLog.Information($"[ConflictingPlugins] [{PluginName}] BossMod Reborn ({generation.Split('#')[0]}) " +
                                          $"does not expose AIConfig.MaxDistanceToTarget (native per-role DistanceThresholds active); " +
                                          $"skipping legacy distance override.");
                return;
            }
            _setTransientLatch.RecordSuccess(generation);
            if (problems is { Count: > 0 })
                PluginLog.Warning($"[ConflictingPlugins] [{PluginName}] `Configuration.SetTransient` " +
                                  $"refused MaxDistanceToTarget={args[2]}: {string.Join(" | ", problems)}");
            else
                PluginLog.Debug($"[ConflictingPlugins] [{PluginName}] MaxDistanceToTarget={args[2]} (transient, not saved)");
        }
        catch (Exception e)
        {
            if (_setTransientLatch.RecordFailure(generation, e))
                PluginLog.Information($"[ConflictingPlugins] [{PluginName}] `Configuration.SetTransient` is not " +
                                      $"provided by this BossMod Reborn build ({generation.Split('#')[0]}); its AI " +
                                      $"distance to target is left at the user's own value.");
            else
                PluginLog.Warning($"[ConflictingPlugins] [{PluginName}] `Configuration.SetTransient` failed: " +
                                  $"{e.GetType().Name}: {e.Message}");
        }
    }

    internal bool IsSmartTargetEnabled(bool isReborn)
    {
        if (!isReborn)
            return CallIpc(_isSmartTargetingEnabled, "Rotation.ActionTweaks.IsSmartTargetingEnabled");

        if (!IsPluginLoaded())
            return false;

        if (IsIpcV2)
            return BossModRebornState.ConfigBool(ReadV2Config("actions.tweaks.SmartTargeting")) == true;

        return IsManualQueueSettingEnabled(
            Plugin.GetFoP("_amex"), "SmartTargeting", "SmartTarget.Enabled");
    }

    // Fork (Fight Brain 1a): the `Hints.PriorityTarget` reader and its endpoint-missing latch are
    // REMOVED with the dead fork-only "Use boss-mod targeting when active" path. Stock BossMod
    // Reborn registers no such endpoint, so the path could never act and only logged on every load.

    /// <summary>
    ///     Fork (bst1013): the loaded, version-valid provider plugin and its generation (version + instance), in
    ///     one plugin-list scan. A reload creates a new instance, so a latched endpoint is asked again.
    /// </summary>
    private bool TryGetProviderGeneration(out string generation)
    {
        generation = string.Empty;
        if (!DalamudReflector.TryGetDalamudPlugin(PluginName, out var plugin, ignoreCache: true))
            return false;

        var version = plugin.GetType().Assembly.GetName().Version ?? new Version(0, 0, 0, 1);
        if (version < ValidVersion && version != new Version(0, 0, 0, 0))
            return false;

        generation = $"{version}#{RuntimeHelpers.GetHashCode(plugin)}";
        return true;
    }

    /// <summary>
    ///     Fork (1.0.4.258): whether BossMod Reborn considers a dash from <paramref name="from"/> to
    ///     <paramref name="to"/> safe: inside the arena bounds, not inside a forbidden zone (puddles, telegraphs)
    ///     or temporary obstacle, and dashes not forbidden by the active module. Null when BMR is absent, older
    ///     than the endpoint, or the call fails: callers decide what an unanswered question means.
    /// </summary>
    public bool? IsDashSafe(Vector3 from, Vector3 to)
    {
        if (!IsEnabled || !PluginIsLoaded)
            return null;

        try
        {
            if (IsRebornInstance)
            {
                _v2IsDashSafe ??= Svc.PluginInterface.GetIpcSubscriber<Vector3, Vector3, bool>("BossModReborn.Hints.IsDashSafe");
                _legacyIsDashSafe ??= Svc.PluginInterface.GetIpcSubscriber<Vector3, Vector3, bool>("BossMod.Hints.IsDashSafe");
                var sub = BossModIpcPrefix.Pick(_v2IsDashSafe, _v2IsDashSafe.HasFunction, _legacyIsDashSafe, _legacyIsDashSafe.HasFunction);
                return sub is null ? null : IpcStallTrace.Time("Hints.IsDashSafe", () => sub.InvokeFunc(from, to));
            }
            return IpcStallTrace.Time("Hints.IsDashSafe", () => _isDashSafe(from, to));
        }
        catch (Exception e)
        {
            PluginLog.Verbose($"[DashSafety] [{PluginName}] " +
                              $"`Hints.IsDashSafe` unavailable: {e.Message}");
            return null;
        }
    }

#pragma warning disable CS0649, CS8618 // Complaints of the method
    [EzIPC("BossMod.Rotation.ActionQueue.HasEntries", false)]
    private readonly Func<bool> _hasEntries = null!;

    [EzIPC("BossMod.Configuration.LastModified", false)]
    private readonly Func<DateTime> _lastModified = null!;

    // Upstream (WrathCombo c06bf39277 "swap to vbm ipc's"): BossMod's own vbm IPC surface used by CallIpc.
    [EzIPC("BossMod.Rotation.IsAutoTargetActive", false)]
    private readonly Func<bool> _isAutoTargetActive = null!;

    [EzIPC("BossMod.Rotation.IsAutorotationActive", false)]
    private readonly Func<bool> _isAutorotationActive = null!;

    [EzIPC("BossMod.Rotation.ActionTweaks.IsManualQueueEnabled", false)]
    private readonly Func<bool> _isManualQueueEnabled = null!;

    [EzIPC("BossMod.Rotation.ActionTweaks.IsSmartTargetingEnabled", false)]
    private readonly Func<bool> _isSmartTargetingEnabled = null!;

    [EzIPC("BossMod.AI.IsAutoTargetEnabled", false)]
    private readonly Func<bool> _isAiAutoTargetEnabled = null!;

    [EzIPC("BossMod.Hints.IsDashSafe", false)]
    private readonly Func<Vector3, Vector3, bool> _isDashSafe = null!;

    // Fork (bst1013): stock BossMod Reborn endpoints for the conflict check and the AI distance
    // (BMR Framework/IPCProvider.cs at 7.5.6.35; SetTransient from 7.5.6.34).
    [EzIPC("BossMod.Presets.GetActive", false)]
    private readonly Func<string?> _presetsGetActive = null!;

    [EzIPC("BossMod.Presets.GetForceDisabled", false)]
    private readonly Func<bool> _presetsGetForceDisabled = null!;

    [EzIPC("BossMod.Presets.Get", false)]
    private readonly Func<string, string?> _presetsGet = null!;

    [EzIPC("BossMod.AI.GetPreset", false)]
    private readonly Func<string> _aiGetPreset = null!;

    [EzIPC("BossMod.Configuration", false)]
    private readonly Func<List<string>, bool, List<string>> _configuration = null!;

    [EzIPC("BossMod.Configuration.SetTransient", false)]
    private readonly Func<List<string>, List<string>> _setTransient = null!;
#pragma warning restore CS8618, CS0649
}