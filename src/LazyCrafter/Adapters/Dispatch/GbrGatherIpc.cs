using Dalamud.Plugin;
using Dalamud.Plugin.Ipc;
using Dalamud.Plugin.Services;
using LazyCrafter.Core;

namespace LazyCrafter.Adapters.Dispatch;

/// <summary>
/// The calls into GatherBuddyReborn's automation IPC (checked on 7.5.8.38 and 7.5.8.39): start a gather run on a temporary list,
/// follow it, stop it. GBR deletes the list and switches the player's own lists back on when the run ends. The JSON is
/// read by <see cref="GbrGatherRun"/>; choosing between this and the reflection hand-off is <see cref="GbrDispatch"/>'s job.
/// Nothing here throws.
/// </summary>
public sealed class GbrGatherIpc
{
    /// <summary>One IPC channel, so <c>tests/LazyCrafter.GuardProbe</c> can check names and signatures against the installed GBR.</summary>
    internal sealed record Gate(string Name, Type? Argument, Type Result);

    internal static readonly Gate ApiVersion = new("Automation.ApiVersion", null, typeof(int));
    internal static readonly Gate StartList = new("AutoGather.StartList", typeof(string), typeof(string));
    internal static readonly Gate GetRunStatus = new("AutoGather.GetRunStatus", null, typeof(string));
    internal static readonly Gate GetResult = new("AutoGather.GetResult", typeof(string), typeof(string));
    internal static readonly Gate StopRun = new("AutoGather.Stop", null, typeof(bool));
    internal static readonly Gate[] Gates = [ApiVersion, StartList, GetRunStatus, GetResult, StopRun];

    private readonly IPluginLog _log;
    private readonly ICallGateSubscriber<int> _apiVersion;
    private readonly ICallGateSubscriber<string, string> _startList;
    private readonly ICallGateSubscriber<string> _runStatus;
    private readonly ICallGateSubscriber<string, string> _result;
    private readonly ICallGateSubscriber<bool> _stop;

    public GbrGatherIpc(IDalamudPluginInterface pi, IPluginLog log)
    {
        _log = log;
        _apiVersion = pi.GetIpcSubscriber<int>(Channel(ApiVersion));
        _startList = pi.GetIpcSubscriber<string, string>(Channel(StartList));
        _runStatus = pi.GetIpcSubscriber<string>(Channel(GetRunStatus));
        _result = pi.GetIpcSubscriber<string, string>(Channel(GetResult));
        _stop = pi.GetIpcSubscriber<bool>(Channel(StopRun));
    }

    private static string Channel(Gate gate) => $"{GbrDispatch.InternalName}.{gate.Name}";

    /// <summary>GBR offers the run calls in the one version LazyCrafter knows. <c>false</c> for an older GBR, or none.</summary>
    public bool Supported()
    {
        try
        {
            var version = _apiVersion.InvokeFunc();
            if (version == GbrGatherRun.SupportedApiVersion) return true;
            _log.Warning("GBR automation IPC is version {Version}, LazyCrafter knows {Known}; using the reflection hand-off", version, GbrGatherRun.SupportedApiVersion);
            return false;
        }
        catch (Exception ex) { _log.Debug("GBR automation IPC unavailable: {Msg}", ex.Message); return false; }
    }

    public GbrGatherRun.Start Start(IReadOnlyDictionary<uint, int> targets)
    {
        try
        {
            var reply = _startList.InvokeFunc(GbrGatherRun.Request(targets));
            _log.Information("GBR {Gate}: {Reply}", StartList.Name, reply);
            return GbrGatherRun.ParseStart(reply);
        }
        catch (Exception ex)
        {
            _log.Error(ex, "GBR {Gate} failed", StartList.Name);
            return new GbrGatherRun.Start(null, $"{ex.GetType().Name}: {ex.Message}", []);
        }
    }

    /// <summary>The live status, or <c>null</c> when GBR did not answer.</summary>
    public GbrGatherRun.Status? Status()
    {
        try { return GbrGatherRun.ParseStatus(_runStatus.InvokeFunc()); }
        catch (Exception ex) { _log.Debug("GBR {Gate} failed: {Msg}", GetRunStatus.Name, ex.Message); return null; }
    }

    /// <summary>How a finished run ended, or <c>null</c> when GBR no longer knows (it was reloaded).</summary>
    public GbrGatherRun.Result? Result(string runId)
    {
        try
        {
            var reply = _result.InvokeFunc(runId);
            _log.Information("GBR {Gate}: {Reply}", GetResult.Name, reply);
            return GbrGatherRun.ParseResult(reply);
        }
        catch (Exception ex) { _log.Warning("GBR {Gate} failed: {Msg}", GetResult.Name, ex.Message); return null; }
    }

    /// <summary>Stop the run if it is still this one; a run another plugin started is left alone.</summary>
    public void Stop(string runId)
    {
        if (Status() is not { Active: true } status || status.RunId != runId) return;
        try { _stop.InvokeFunc(); }
        catch (Exception ex) { _log.Warning("GBR {Gate} failed: {Msg}", StopRun.Name, ex.Message); }
    }
}
