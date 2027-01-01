using Dalamud.Plugin.Ipc.Exceptions;

namespace LazyFateAutomation;

/// <summary>
///     Live half of FateBossModPreset / FateBossModRelease: every BossMod preset call the FATE grind makes, through
///     stock BossMod Reborn IPC only (Presets.GetActive / SetActive / ClearActive and the transient-strategy calls,
///     BMR Framework/IPCProvider.cs). BMR has no Presets.Activate / Deactivate: SetActive is what turns the preset on.
///
///     - Release() clears the active preset only when it is still the plugin's own, so a preset AutoDuty or the
///       player set is never dropped.
///     - A failed call is logged once per endpoint per run (BossModEndpointLatch); an endpoint BMR does not
///       register is skipped for the rest of the run instead of throwing on every loop iteration.
///     - Calls are skipped while BossMod is not loaded, so a late-loading BossMod is not mistaken for a missing endpoint.
/// </summary>
internal static class FateBossModControl {
    private static readonly BossModEndpointLatch _latch = new();
    private static readonly Dictionary<string, string> _v2LastValues = new(StringComparer.Ordinal);
    private static bool _ownV2Active;
    private static bool _enabledAiV2;

    /// <summary>Start of a grind run: endpoints that failed last run are tried again.</summary>
    internal static void ResetForRun() {
        _latch.Reset();
        _v2LastValues.Clear();
    }

    internal static string? ActivePreset() =>
        Service.BossMod.Mode == BossModControlMode.LegacyPresets
            ? Call("Presets.GetActive", () => Service.BossMod.GetActive(), null)
            : null;

    internal static bool IsOwnActive() => Service.BossMod.Mode switch {
        BossModControlMode.RebornV2 => _ownV2Active && Call("AI.IsEnabled", () => Service.BossMod.AiIsEnabled(), false),
        BossModControlMode.LegacyPresets => ActivePreset() == FateBossModPreset.Name,
        _ => false,
    };

    /// <summary>Activates the plugin's BossMod control (BMR IPCV2 temporary AI settings or legacy preset).</summary>
    internal static void Activate() {
        if (!Service.BossMod.IsLoaded)
            return;

        var mode = Service.BossMod.Mode;
        if (mode == BossModControlMode.RebornV2) {
            if (!_ownV2Active) {
                foreach (var (path, value) in FateBossModV2.BaseSettings)
                    ApplyV2Setting(path, value);
                _ownV2Active = true;
            }
            if (!Call("AI.IsEnabled", () => Service.BossMod.AiIsEnabled(), false)) {
                if (Call("AI.SetEnabled", () => Service.BossMod.AiSetEnabled(true), false))
                    _enabledAiV2 = true;
            }
            return;
        }

        if (mode != BossModControlMode.LegacyPresets || IsOwnActive())
            return;
        Call("Presets.SetActive", () => Service.BossMod.SetActive(FateBossModPreset.Name), false);
    }

    /// <summary>Releases BossMod control, but only when this plugin owns it (FateBossModRelease / FateBossModV2).</summary>
    internal static void Release() {
        if (!Service.BossMod.IsLoaded)
            return;

        if (FateBossModV2.ShouldReleaseV2(_ownV2Active)) {
            if (_enabledAiV2) {
                _enabledAiV2 = false;
                Call("AI.SetEnabled", () => Service.BossMod.AiSetEnabled(false), false);
            }
            Call("Config.ClearTemporary", () => Service.BossMod.ClearTemporaryConfig(FateBossModV2.Owner), 0);
            _ownV2Active = false;
            _v2LastValues.Clear();
            return;
        }

        if (Service.BossMod.Mode != BossModControlMode.LegacyPresets || !FateBossModRelease.ShouldClearActive(ActivePreset()))
            return;
        Call("Presets.ClearActive", () => Service.BossMod.ClearActive(), false);
    }

    internal static bool SetTransient(string module, string track, string value) {
        var mode = Service.BossMod.Mode;
        if (mode == BossModControlMode.RebornV2) {
            if (FateBossModV2.MapTransient(module, track, value) is not var (path, mapped))
                return false;
            return ApplyV2Setting(path, mapped);
        }
        if (mode != BossModControlMode.LegacyPresets)
            return false;
        return Call("Presets.AddTransientStrategy", () => Service.BossMod.AddTransientStrategy(FateBossModPreset.Name, module, track, value), false);
    }

    internal static bool ClearTransient(string module, string track) {
        var mode = Service.BossMod.Mode;
        if (mode == BossModControlMode.RebornV2) {
            if (FateBossModV2.MapClearTransient(module, track) is not var (path, mapped))
                return false;
            return ApplyV2Setting(path, mapped);
        }
        if (mode != BossModControlMode.LegacyPresets)
            return false;
        return Call("Presets.ClearTransientStrategy", () => Service.BossMod.ClearTransientStrategy(FateBossModPreset.Name, module, track), false);
    }

    internal static bool ClearAllTransient() {
        var mode = Service.BossMod.Mode;
        if (mode == BossModControlMode.RebornV2) {
            _v2LastValues.Clear();
            if (_ownV2Active)
                ApplyV2Setting("ai.ForbidMovement", "false");
            return true;
        }
        if (mode != BossModControlMode.LegacyPresets)
            return false;
        return Call("Presets.ClearTransientPresetStrategies", () => Service.BossMod.ClearTransientPresetStrategies(FateBossModPreset.Name), false);
    }

    private static bool ApplyV2Setting(string path, string value) {
        if (_v2LastValues.TryGetValue(path, out var previous) && string.Equals(previous, value, StringComparison.Ordinal))
            return true;
        var ok = Call("Config.SetTemporary", () => Service.BossMod.SetTemporaryConfig(FateBossModV2.Owner, path, value), false);
        if (ok)
            _v2LastValues[path] = value;
        return ok;
    }

    private static T Call<T>(string endpoint, Func<T> call, T fallback) {
        if (!Service.BossMod.IsLoaded || !_latch.ShouldCall(endpoint))
            return fallback;
        try {
            return call();
        } catch (Exception ex) {
            var missing = ex is IpcNotReadyError;
            if (_latch.ReportFailure(endpoint, missing))
                Svc.Log.PrintWarning(missing
                    ? $"[FateBossMod] BossMod IPC {endpoint} is not registered; skipping it until the next run."
                    : $"[FateBossMod] BossMod IPC {endpoint} failed: {ex.Message} (further failures this run are not logged).");
            return fallback;
        }
    }
}
