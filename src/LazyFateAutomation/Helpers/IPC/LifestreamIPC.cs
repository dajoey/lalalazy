using System;
using System.Collections.Generic;

namespace LazyFateAutomation.Helpers.IPC;

/// <summary>
/// Soft-dependency IPC wrapper for Lifestream (ExecuteCommand, IsBusy, Abort).
/// Used to route to a summoning bell (/li auto, /li home, /li inn, /li apt, /li fc) when
/// AutoRetainer reports ready retainers.
/// </summary>
[Ipc(Ipc.Lifestream)]
public sealed class LifestreamIPC : BaseIPC {
    public override string Name => "Lifestream";
    public override string Repo => Nightmare;

    private const string ChannelIsBusy = "Lifestream.IsBusy";
    private const string ChannelExecuteCommand = "Lifestream.ExecuteCommand";
    private const string ChannelAbort = "Lifestream.Abort";

    private readonly HashSet<string> _warnedChannels = new(StringComparer.Ordinal);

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

    public bool ExecuteCommand(string arguments) {
        if (!IsLoaded) return false;
        try {
            Svc.PluginInterface.GetIpcSubscriber<string, object>(ChannelExecuteCommand).InvokeAction(arguments);
            return true;
        }
        catch (Exception ex) {
            WarnOnce(ChannelExecuteCommand, ex);
            return false;
        }
    }

    public void Abort() {
        if (!IsLoaded) return;
        try {
            Svc.PluginInterface.GetIpcSubscriber<object>(ChannelAbort).InvokeAction();
        }
        catch (Exception ex) {
            WarnOnce(ChannelAbort, ex);
        }
    }

    private void WarnOnce(string key, Exception ex) {
        if (_warnedChannels.Add(key))
            Svc.Log.PrintWarning($"Lifestream IPC '{key}' failed once: {ex.Message}");
    }
}
