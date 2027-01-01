using System;
using System.Collections.Generic;

namespace LazyFateAutomation.Helpers.IPC;

/// <summary>
/// Soft-dependency IPC wrapper for AutoRetainer (4.6.x PluginState + suppression endpoints).
/// Subscribes lazily through Dalamud's GetIpcSubscriber so load order never matters and
/// an absent AutoRetainer plugin is always a quiet no-op.
/// </summary>
[Ipc(Ipc.AutoRetainer)]
public sealed class AutoRetainerIPC : BaseIPC {
    public override string Name => "AutoRetainer";
    public override string Repo => Punish;

    private const string ChannelAreAnyReady = "AutoRetainer.PluginState.AreAnyRetainersAvailableForCurrentChara";
    private const string ChannelIsBusy = "AutoRetainer.PluginState.IsBusy";
    private const string ChannelFreeSlots = "AutoRetainer.PluginState.GetInventoryFreeSlotCount";
    private const string ChannelGetSuppressed = "AutoRetainer.GetSuppressed";

    private readonly HashSet<string> _warnedChannels = new(StringComparer.Ordinal);

    public bool AreAnyRetainersAvailableForCurrentChara() {
        if (!IsLoaded) return false;
        try {
            return Svc.PluginInterface.GetIpcSubscriber<bool>(ChannelAreAnyReady).InvokeFunc();
        }
        catch (Exception ex) {
            WarnOnce(ChannelAreAnyReady, ex);
            return false;
        }
    }

    public bool IsBusy() {
        if (!IsLoaded) return false;
        try {
            return Svc.PluginInterface.GetIpcSubscriber<bool>(ChannelIsBusy).InvokeFunc();
        }
        catch (Exception ex) {
            WarnOnce(ChannelIsBusy, ex);
            return false;
        }
    }

    public int GetInventoryFreeSlotCount() {
        if (!IsLoaded) return int.MaxValue;
        try {
            return Svc.PluginInterface.GetIpcSubscriber<int>(ChannelFreeSlots).InvokeFunc();
        }
        catch (Exception ex) {
            WarnOnce(ChannelFreeSlots, ex);
            return int.MaxValue;
        }
    }

    public bool IsSuppressed() {
        if (!IsLoaded) return false;
        try {
            return Svc.PluginInterface.GetIpcSubscriber<bool>(ChannelGetSuppressed).InvokeFunc();
        }
        catch (Exception ex) {
            WarnOnce(ChannelGetSuppressed, ex);
            return false;
        }
    }

    public void Enable() {
        if (!IsLoaded) return;
        try {
            if (!Svc.Commands.ProcessCommand("/autoretainer e"))
                Svc.Commands.ProcessCommand("/ays e");
        }
        catch (Exception ex) {
            WarnOnce("command.enable", ex);
        }
    }

    private void WarnOnce(string key, Exception ex) {
        if (_warnedChannels.Add(key))
            Svc.Log.PrintWarning($"AutoRetainer IPC '{key}' failed once: {ex.Message}");
    }
}
