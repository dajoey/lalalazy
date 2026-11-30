using Dalamud.Plugin;
using Dalamud.Plugin.Ipc;
using Dalamud.Plugin.Services;

namespace LazyHunt.Ipc;

/// <summary>
///     Gluttony Combo lease IPC: turns its Auto-Rotation on with DPS targeting set to Manual, so it fights
///     whatever the game's current target is (the mark LazyHunt targets).
///     Same lease rules as LazyFateAutomation's client: register EXACTLY ONCE and never churn. Gluttony
///     creates a new registration on every RegisterForLease call, and two registrations with the same
///     display name make it throw every frame. So: register only while holding no lease, at most once
///     every 10 s, and drop the handle only when Gluttony itself reports the lease invalid.
/// </summary>
internal sealed class GluttonyIpc
{
    private const string Internal = "LazyHunt";
    private const string Display = "LazyHunt";

    // SetResult.InvalidLease (GluttonyCombo.Services.IPC.Enums.SetResult)
    private const int SetResultInvalidLease = 11;

    // AutoRotationConfigOption codes (GluttonyCombo.API.Enum.AutoRotationConfigOption)
    private const int CfgInCombatOnly = 0;
    private const int CfgDPSRotationMode = 1;
    private const int CfgOnlyAttackInCombat = 13;
    private const int CfgDPSAlwaysHardTarget = 19;

    // DPSRotationMode.Manual: the rotation hits SimpleTarget.HardTarget (the game target) and never re-picks.
    private const int DpsManual = 0;

    private readonly IDalamudPluginInterface _pi;
    private readonly IPluginLog _log;
    private readonly ICallGateSubscriber<string, string, Guid?> _register;
    private readonly ICallGateSubscriber<Guid, bool, object> _setState;
    private readonly ICallGateSubscriber<Guid, object> _jobReady;
    private readonly ICallGateSubscriber<Guid, object, object, object> _setConfig;
    private readonly ICallGateSubscriber<Guid, object> _release;

    private Guid? _lease;
    private bool _configured;
    private bool _autoOn;
    private uint _readyJob;
    private long _nextRegisterMs;
    private long _nextWarnMs;

    public GluttonyIpc(IDalamudPluginInterface pi, IPluginLog log)
    {
        _pi = pi;
        _log = log;
        _register = pi.GetIpcSubscriber<string, string, Guid?>("GluttonyCombo.RegisterForLease");
        _setState = pi.GetIpcSubscriber<Guid, bool, object>("GluttonyCombo.SetAutoRotationState");
        _jobReady = pi.GetIpcSubscriber<Guid, object>("GluttonyCombo.SetCurrentJobAutoRotationReady");
        _setConfig = pi.GetIpcSubscriber<Guid, object, object, object>("GluttonyCombo.SetAutoRotationConfigState");
        _release = pi.GetIpcSubscriber<Guid, object>("GluttonyCombo.ReleaseControl");
    }

    public bool IsLoaded => _pi.InstalledPlugins.Any(p => p.InternalName == "GluttonyCombo" && p.IsLoaded);

    public bool HasLease => _lease is not null;

    private void Warn(string message)
    {
        if (Environment.TickCount64 < _nextWarnMs)
            return;
        _nextWarnMs = Environment.TickCount64 + 10_000;
        _log.Warning($"[LazyHunt] Gluttony Combo: {message}");
    }

    private static int ToInt(object? o) => o is null ? 0 : Convert.ToInt32(o);

    private bool LeaseInvalid(object? result)
    {
        if (ToInt(result) != SetResultInvalidLease)
            return false;
        _lease = null;
        _configured = false;
        _autoOn = false;
        _readyJob = 0;
        return true;
    }

    private bool EnsureLease()
    {
        if (!IsLoaded)
            return false;
        if (_lease is not null)
            return true;
        if (Environment.TickCount64 < _nextRegisterMs)
            return false;
        _nextRegisterMs = Environment.TickCount64 + 10_000;
        try
        {
            _lease = _register.InvokeFunc(Internal, Display);
        }
        catch (Exception ex)
        {
            Warn($"RegisterForLease failed: {ex.Message}");
            _lease = null;
            return false;
        }
        if (_lease is null)
        {
            Warn("RegisterForLease returned nothing (lease busy, revoked, or IPC disabled).");
            return false;
        }
        _configured = false;
        _autoOn = false;
        _readyJob = 0;
        return true;
    }

    /// <summary>Auto-Rotation on, Manual targeting, allowed to open the fight. Safe to call every frame.</summary>
    public void Fight(uint currentJob)
    {
        if (!EnsureLease())
            return;
        var lease = _lease!.Value;
        try
        {
            // Auto-Rotation on BEFORE any config registration (older Gluttony builds indexed an empty list otherwise).
            if (!_autoOn)
            {
                if (LeaseInvalid(_setState.InvokeFunc(lease, true)))
                    return;
                _autoOn = true;
            }
            if (!_configured)
            {
                (int option, object value)[] overlay =
                [
                    (CfgDPSRotationMode, DpsManual),
                    (CfgDPSAlwaysHardTarget, true),
                    (CfgInCombatOnly, false),
                    (CfgOnlyAttackInCombat, false),
                ];
                foreach (var (option, value) in overlay)
                {
                    if (LeaseInvalid(_setConfig.InvokeFunc(lease, option, value)))
                        return;
                }
                _configured = true;
            }
            if (currentJob != 0 && currentJob != _readyJob)
            {
                if (LeaseInvalid(_jobReady.InvokeFunc(lease)))
                    return;
                _readyJob = currentJob;
            }
        }
        catch (Exception ex)
        {
            // Transient IPC hiccup: KEEP the lease. Re-registering here is what corrupts Gluttony.
            Warn($"Fight setup failed: {ex.Message}");
        }
    }

    /// <summary>Auto-Rotation off between marks. Keeps the lease.</summary>
    public void Pause()
    {
        if (!_autoOn)
            return;
        _autoOn = false;
        if (!IsLoaded || _lease is not { } lease)
            return;
        try { LeaseInvalid(_setState.InvokeFunc(lease, false)); }
        catch (Exception ex) { Warn($"Pause failed: {ex.Message}"); }
    }

    /// <summary>Hands Gluttony back to the player's own settings (Stop, duty, unload).</summary>
    public void Release()
    {
        if (_lease is { } lease)
        {
            try
            {
                if (IsLoaded)
                    _release.InvokeAction(lease);
            }
            catch
            {
                // Gluttony unloading: nothing to hand back.
            }
        }
        _lease = null;
        _configured = false;
        _autoOn = false;
        _readyJob = 0;
        _nextRegisterMs = 0;
    }
}
