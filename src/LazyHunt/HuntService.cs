using System.Numerics;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Game.ClientState.Objects.Types;
using Dalamud.Plugin.Ipc;
using FFXIVClientStructs.FFXIV.Client.Game;
using LazyHunt.Core;
using LazyHunt.Game;
using LazyHunt.Ipc;
using MappingTheRealm.Ipc;

namespace LazyHunt;

/// <summary>
///     Runs the hunt each frame: reads Sonar, picks the next A rank, and drives Lifestream, Mapping The Realm
///     and Gluttony Combo one step at a time. Decisions live in Core (MarkPicker, TravelPlanner, HuntTimers);
///     this class only reads the game and calls the other plugins.
/// </summary>
internal sealed class HuntService : IDisposable
{
    private const long WorldChangeTimeoutMs = 180_000;
    private const long InstanceChangeTimeoutMs = 60_000;
    private const long NotFoundAfterArriveMs = 20_000;
    private const long SkipKilledMs = 30 * 60_000;
    private const long SkipFailedMs = 10 * 60_000;
    private const long DismountRetryMs = 1_500;
    private const long DismountFallbackMs = 8_000;
    private const long MtrStopGraceMs = 3_000;

    /// <summary>General action 23: Dismount.</summary>
    private const uint DismountAction = 23;

    private enum ActionKind
    {
        None,
        WorldChange,
        ZoneRoute,
        AetheryteRoute,
        InstanceChange,
        MarkRoute,
        Approach,
        LandRoute,
    }

    private readonly Plugin _p;
    private readonly SonarReader _sonar;
    private readonly GameData _data;
    private readonly LifestreamIpc _lifestream;
    private readonly GluttonyIpc _gluttony;
    private readonly MappingTheRealmIpc _mtr;
    private readonly ICallGateSubscriber<bool> _mtrIsReady;
    private readonly ICallGateSubscriber<Task> _mtrStopAsync;

    private readonly Dictionary<string, long> _skipUntil = new(StringComparer.Ordinal);
    private long _nextSlowRefresh;
    private string _requirements = "";
    private bool _gluttonyLoaded;

    private HuntMark? _current;
    private long _markStarted;
    private bool _engaged;
    private long _arrivedAt;
    private int _attempts;
    private bool _retryWithLanding;

    private ActionKind _action;
    private long _actionStarted;
    private Task? _route;
    private CancellationTokenSource? _cts;
    private Vector3 _routeTarget;
    private long _nextRouteAllowed;
    private long _cancelledAt = long.MinValue / 2;

    /// <summary>True while a Lifestream world visit or instance change started by LazyHunt may still be running.</summary>
    private bool _lifestreamOurs;

    private long _dismountSince;
    private long _nextDismount;

    /// <summary>Where the hunt started (or the last trip home ended); 0 until known.</summary>
    private uint _baseWorld, _baseTerritory;
    private bool _rebase;
    private bool _leftHome;
    private long _idleSince;
    private bool _homeTripRunning;
    private string? _homeStatus;

    public HuntService(Plugin p)
    {
        _p = p;
        _sonar = new SonarReader(Plugin.Pi, Plugin.Log);
        _data = new GameData(Plugin.Data);
        _lifestream = new LifestreamIpc(Plugin.Pi);
        _gluttony = new GluttonyIpc(Plugin.Pi, Plugin.Log);
        _mtr = new MappingTheRealmIpc(Plugin.Pi);
        _mtrIsReady = Plugin.Pi.GetIpcSubscriber<bool>("MappingTheRealm.IsReady");
        _mtrStopAsync = Plugin.Pi.GetIpcSubscriber<Task>("MappingTheRealm.StopAsync");
    }

    public bool Running { get; private set; }

    /// <summary>One plain line: what the hunt is doing or waiting on.</summary>
    public string Status { get; private set; } = "Off.";

    /// <summary>Why the hunt cannot run (a required plugin missing or unreadable), or null. Refreshed every second.</summary>
    public string? Blocker { get; private set; }

    public bool Paused { get; private set; }

    public HuntMark? Current => _current;

    public IReadOnlyList<MarkRow> Rows { get; private set; } = Array.Empty<MarkRow>();

    public GameData Data => _data;

    public SonarReader Sonar => _sonar;

    /// <summary>"Sonar ready · Mapping The Realm ready · ..." Refreshed every second.</summary>
    public string RequirementsLine() => _requirements;

    /// <summary>Starts the hunt. Returns null when started, or the reason it cannot start.</summary>
    public string? Start()
    {
        if (Running)
            return null;
        RefreshRequirements();
        if (Blocker != null)
        {
            Status = $"Not started: {Blocker}";
            return Blocker;
        }
        Running = true;
        Paused = false;
        _leftHome = false;
        _rebase = true;
        _idleSince = 0;
        _homeTripRunning = false;
        _homeStatus = null;
        Status = "Looking for an A rank.";
        Log("Started.");
        return null;
    }

    public void Stop(string reason = "Stopped.")
    {
        CancelRoute();
        AbortOurLifestream();
        _action = ActionKind.None;
        _gluttony.Release();
        if (Running)
            Log($"Stopped: {reason}");
        Running = false;
        Paused = false;
        _current = null;
        _engaged = false;
        _retryWithLanding = false;
        Status = reason;
    }

    public void Dispose()
    {
        Stop("Unloaded.");
    }

    public void Tick()
    {
        var now = Environment.TickCount64;
        if (now >= _nextSlowRefresh)
        {
            _nextSlowRefresh = now + 1000;
            _sonar.Refresh();
            RefreshRequirements();
        }

        var local = Plugin.Objects.LocalPlayer;
        if (local == null || !Plugin.PlayerState.IsLoaded)
        {
            Rows = Array.Empty<MarkRow>();
            return;
        }

        var place = new PlayerPlace(Plugin.PlayerState.CurrentWorld.RowId, Plugin.ClientState.TerritoryType, Plugin.ClientState.Instance, local.Position);
        var settings = _p.Config.ToPicker();
        var currentDc = _data.DataCenterOf(place.WorldId);
        Func<uint, bool> sameDc = w => w != 0 && _data.DataCenterOf(w) == currentDc;
        var marks = _sonar.Marks.Select(m => m with { Name = _data.MobName(m.NameId) }).ToList();
        Rows = MarkPicker.Rank(marks, place, settings, sameDc, Skips(now));

        if (!Running)
            return;

        if (Blocker != null)
        {
            Stop(Blocker);
            return;
        }
        if (local.IsDead)
        {
            Stop("Stopped: the character died.");
            return;
        }

        if (_lifestreamOurs && !LifestreamBusy())
            _lifestreamOurs = false;
        if (_homeTripRunning && !_lifestreamOurs)
            _homeTripRunning = false;

        // Remember where the hunt starts (and where a trip home ends); count the character away once it is elsewhere.
        if (_rebase && !_lifestreamOurs && PlayerReady())
        {
            _baseWorld = place.WorldId;
            _baseTerritory = place.TerritoryId;
            _rebase = false;
        }
        if (!_rebase && HomeTrip.LeftHome(_baseWorld, _baseTerritory, place.WorldId, place.TerritoryId))
            _leftHome = true;

        if (InDutyOrCutscene())
        {
            if (!Paused)
            {
                Paused = true;
                CancelRoute();
                AbortOurLifestream();
                _action = ActionKind.None;
                _gluttony.Release();
                Log("Paused: duty or cutscene.");
            }
            Status = "Paused: in a duty or cutscene.";
            _idleSince = 0;
            return;
        }
        Paused = false;

        var inCombat = Plugin.Condition[ConditionFlag.InCombat];

        // Refresh the chosen mark from Sonar, or finish it. A finished mark ends this tick, so the next pick
        // sees the skip it just got.
        if (_current != null)
        {
            var fresh = marks.FirstOrDefault(m => m.Key == _current.Key);
            if (fresh == null || !fresh.Alive)
            {
                FinishMark(_engaged ? $"{_current.Name} is down." : $"{_current.Name} died before arrival.", SkipKilledMs);
                return;
            }
            _current = fresh;
            if (HuntTimers.ShouldGiveUp(now - _markStarted, _engaged, inCombat))
            {
                FinishMark($"Gave up on {_current.Name}: not reached in {HuntTimers.MarkTimeoutMs / 60_000} minutes.", SkipFailedMs);
                return;
            }
        }

        if (_current == null)
        {
            var next = MarkPicker.PickNext(marks, place, settings, sameDc, Skips(now));
            if (next == null)
            {
                if (!inCombat)
                    _gluttony.Pause();
                Status = _sonar.Problem ?? (_homeTripRunning && _homeStatus != null ? _homeStatus : WhyNothing(Rows));
                if (_idleSince == 0)
                    _idleSince = now;
                GoHomeIfIdle(now, inCombat);
                return;
            }
            _idleSince = 0;
            BeginMark(next, now);
        }

        var mark = _current!;
        var npc = FindMark(mark, place);
        var visible = npc != null;
        var gap = visible ? TravelPlanner.Horizontal(local.Position, npc!.Position) - npc.HitboxRadius - local.HitboxRadius : float.MaxValue;
        var role = _data.RoleOf(Plugin.PlayerState.ClassJob.RowId);
        var reach = TravelPlanner.EngageRangeForRole(role);
        var range = reach + (_engaged ? TravelPlanner.RangeSlack : 0f);
        var needInstance = place.WorldId == mark.WorldId && place.TerritoryId == mark.TerritoryId
                           && mark.Instance != 0 && place.Instance != mark.Instance;

        bool lifestreamBusy;
        int instanceCount = 0;
        bool canChangeInstance = false;
        try
        {
            lifestreamBusy = _lifestream.IsBusy();
            if (needInstance && !lifestreamBusy)
            {
                instanceCount = _lifestream.InstanceCount();
                canChangeInstance = _lifestream.CanChangeInstance();
            }
        }
        catch (Exception ex)
        {
            Status = $"Lifestream did not answer: {ex.Message}";
            return;
        }

        var inFlight = InFlight();
        var mounted = Mounted();
        var markRouteActive = _action == ActionKind.MarkRoute && _route is { IsCompleted: false };
        var markRouteFinished = _action == ActionKind.MarkRoute && _route is { IsCompletedSuccessfully: true };
        var inputs = new TravelInputs
        {
            Player = place,
            Mark = mark,
            PlayerReady = PlayerReady(),
            LifestreamBusy = lifestreamBusy,
            InstanceCount = instanceCount,
            CanChangeInstance = canChangeInstance,
            MarkVisible = visible,
            Gap = gap,
            EngageRange = range,
            Mounted = mounted,
            InFlight = inFlight,
            MarkRouteActive = markRouteActive,
            MarkRouteFinished = markRouteFinished,
        };
        var step = TravelPlanner.Next(inputs);

        var where = $"{mark.Name} ({_data.WorldName(mark.WorldId)}, {_data.ZoneName(mark.TerritoryId)}{(mark.Instance != 0 ? $" {mark.Instance}" : "")}, {mark.HpPercent:0}%)";
        if (step != HuntStep.Fight)
            _dismountSince = 0;

        switch (step)
        {
            case HuntStep.Wait:
                Status = lifestreamBusy ? $"Lifestream is travelling. Target: {where}." : $"Waiting to act. Target: {where}.";
                if (_action == ActionKind.WorldChange && now - _actionStarted > WorldChangeTimeoutMs)
                    FinishMark($"Gave up on {mark.Name}: the world change did not finish.", SkipFailedMs);
                break;

            case HuntStep.GiveUp:
                FinishMark($"Skipped {mark.Name}: instance {mark.Instance} no longer exists.", SkipFailedMs);
                break;

            case HuntStep.ChangeWorld:
                if (inCombat)
                {
                    Status = $"Waiting for combat to end before changing world. Target: {where}.";
                    break;
                }
                if (_action == ActionKind.WorldChange && now - _actionStarted < WorldChangeTimeoutMs)
                {
                    Status = $"Changing world to {_data.WorldName(mark.WorldId)}. Target: {where}.";
                    break;
                }
                if (_action == ActionKind.WorldChange)
                {
                    FinishMark($"Gave up on {mark.Name}: the world change to {_data.WorldName(mark.WorldId)} did not finish.", SkipFailedMs);
                    break;
                }
                CancelRoute();
                _gluttony.Pause();
                bool accepted;
                try { accepted = _lifestream.ChangeWorld(mark.WorldId); }
                catch (Exception ex) { accepted = false; Log($"Lifestream world change threw: {ex.Message}"); }
                if (!accepted)
                {
                    FinishMark($"Skipped {mark.Name}: Lifestream refused the visit to {_data.WorldName(mark.WorldId)}.", SkipFailedMs);
                    break;
                }
                _lifestreamOurs = true;
                SetAction(ActionKind.WorldChange, now);
                Status = $"Changing world to {_data.WorldName(mark.WorldId)}. Target: {where}.";
                Log($"World visit to {_data.WorldName(mark.WorldId)} for {where}.");
                break;

            case HuntStep.RouteToZone:
                if (inCombat && _action != ActionKind.ZoneRoute)
                {
                    Status = $"Waiting for combat to end before travelling. Target: {where}.";
                    break;
                }
                Route(ActionKind.ZoneRoute, mark, Vector3.Zero, now, $"Travelling to {_data.ZoneName(mark.TerritoryId)}. Target: {where}.",
                    token => _mtr.PathToTerritoryAsync(mark.TerritoryId, token),
                    landStart: token => _mtr.PathToAreaAsync(place.TerritoryId, local.Position, 10f, false, token,
                        new MovementOptions { LandAndDismount = true }));
                break;

            case HuntStep.GoToAetheryte:
            {
                var aetheryte = _data.AetheryteNear(mark.TerritoryId, local.Position);
                if (aetheryte == 0)
                {
                    FinishMark($"Skipped {mark.Name}: {_data.ZoneName(mark.TerritoryId)} has no aetheryte to change instance at.", SkipFailedMs);
                    break;
                }
                Route(ActionKind.AetheryteRoute, mark, Vector3.Zero, now, $"Going to the aetheryte to change instance. Target: {where}.",
                    token => _mtr.PathToInteractableAsync(mark.TerritoryId, aetheryte, token),
                    landStart: token => _mtr.PathToAreaAsync(place.TerritoryId, local.Position, 10f, false, token,
                        new MovementOptions { LandAndDismount = true }));
                break;
            }

            case HuntStep.ChangeInstance:
                if (inCombat)
                {
                    Status = $"Waiting for combat to end before changing instance. Target: {where}.";
                    break;
                }
                if (_action == ActionKind.InstanceChange && now - _actionStarted < InstanceChangeTimeoutMs)
                {
                    Status = $"Changing to instance {mark.Instance}. Target: {where}.";
                    break;
                }
                if (_action == ActionKind.InstanceChange && ++_attempts >= 3)
                {
                    FinishMark($"Gave up on {mark.Name}: could not change to instance {mark.Instance}.", SkipFailedMs);
                    break;
                }
                CancelRoute();
                try { _lifestream.ChangeInstance((int)mark.Instance); }
                catch (Exception ex) { Log($"Lifestream instance change threw: {ex.Message}"); }
                _lifestreamOurs = true;
                var attempts = _attempts;
                SetAction(ActionKind.InstanceChange, now);
                _attempts = attempts;
                Status = $"Changing to instance {mark.Instance}. Target: {where}.";
                Log($"Instance change to {mark.Instance} for {where}.");
                break;

            case HuntStep.RouteToMark:
            {
                var target = visible ? npc!.Position : mark.Position;
                var moved = Vector3.Distance(target, _routeTarget) > 15f;
                if (!visible && !moved && _action == ActionKind.MarkRoute && _route is { IsCompletedSuccessfully: true })
                {
                    if (_arrivedAt == 0)
                        _arrivedAt = now;
                    if (now - _arrivedAt > NotFoundAfterArriveMs)
                    {
                        FinishMark($"Skipped {mark.Name}: not found where Sonar last saw it.", SkipFailedMs);
                        break;
                    }
                    Status = $"Looking for {mark.Name} around the reported spot.";
                    break;
                }
                Task StartMarkRoute(CancellationToken token) => _mtr.PathToAreaAsync(mark.TerritoryId, target, 10f, false, token,
                    new MovementOptions { LandAndDismount = true });
                Route(ActionKind.MarkRoute, mark, target, now, $"Heading to {where}.",
                    StartMarkRoute, restartIfMoved: moved,
                    keepFighting: inCombat && _engaged, landStart: StartMarkRoute);
                break;
            }

            case HuntStep.Approach:
            {
                var target = npc!.Position;
                if (inCombat)
                    KeepFighting(npc);
                var moved = Vector3.Distance(target, _routeTarget) > 3f;
                // MTR measures the radius from the mark's centre; reach is edge to edge.
                var radius = reach + npc.HitboxRadius + local.HitboxRadius - 0.5f;
                Route(ActionKind.Approach, mark, target, now, $"Closing in on {where}.",
                    token => _mtr.PathToAreaAsync(mark.TerritoryId, target, radius, false, token,
                        new MovementOptions { UseMount = false, UseFlight = false, LandAndDismount = true }),
                    restartIfMoved: moved, keepFighting: inCombat || _engaged,
                    landStart: token => _mtr.PathToAreaAsync(mark.TerritoryId, target, radius, false, token,
                        new MovementOptions { LandAndDismount = true }));
                break;
            }

            case HuntStep.Fight:
                if (TravelPlanner.FightMount(mounted, inFlight, _dismountSince == 0 ? 0 : now - _dismountSince, DismountFallbackMs) != FightMountAction.Engage)
                {
                    LandAndDismount(mark, npc!, local, reach, now, where, inFlight);
                    break;
                }
                _dismountSince = 0;
                if (_action is ActionKind.Approach or ActionKind.MarkRoute or ActionKind.LandRoute)
                {
                    CancelRoute();
                    _action = ActionKind.None;
                }
                if (!_engaged)
                    Log($"Engaging {where}.");
                KeepFighting(npc!);
                Status = $"Fighting {where}.";
                break;
        }
    }

    /// <summary>
    ///     Nothing to hunt for a minute after leaving: Lifestream's house teleport, which goes back to the home world
    ///     itself when needed. Once per hunting spell.
    /// </summary>
    private void GoHomeIfIdle(long now, bool inCombat)
    {
        if (!HomeTrip.ShouldGoHome(_p.Config.GoHomeWhenIdle, _leftHome, now - _idleSince, PlayerReady(), inCombat, LifestreamBusy()))
            return;
        _leftHome = false;
        _rebase = true;
        CancelRoute();
        _action = ActionKind.None;
        bool ok;
        try { ok = _lifestream.TeleportToHome(); }
        catch (Exception ex) { ok = false; Log($"Lifestream house teleport threw: {ex.Message}"); }
        _lifestreamOurs = ok;
        _homeTripRunning = ok;
        _homeStatus = ok ? "Nothing left to hunt: Lifestream is taking the character home to the house." : null;
        Status = _homeStatus ?? "Nothing left to hunt; Lifestream could not start the trip to the house.";
        Log(Status);
    }

    /// <summary>
    ///     In reach but still mounted (Gluttony does not fight from a mount): while flying, ask Mapping The Realm
    ///     to land and dismount immediately (Dismount does nothing in flight). When grounded-but-mounted, press
    ///     Dismount first and fall back to Mapping The Realm if it has not dismounted after a few seconds.
    /// </summary>
    private void LandAndDismount(HuntMark mark, IBattleChara npc, IGameObject local, float reach, long now, string where, bool inFlight)
    {
        Status = $"Landing to fight {where}.";
        var target = npc.Position;
        var radius = reach + npc.HitboxRadius + local.HitboxRadius - 0.5f;
        Task StartLanding(CancellationToken token) => _mtr.PathToAreaAsync(mark.TerritoryId, target, radius, false, token,
            new MovementOptions { LandAndDismount = true });

        if (inFlight)
        {
            _dismountSince = 0;
            Route(ActionKind.LandRoute, mark, target, now, $"Landing to fight {where}.", StartLanding, landStart: StartLanding);
            return;
        }

        // Grounded-but-mounted: let an in-progress landing route finish its own dismount.
        if (_action == ActionKind.LandRoute && _route is { IsCompleted: false })
            return;

        if (_dismountSince == 0)
        {
            _dismountSince = now;
            if (_action is ActionKind.MarkRoute or ActionKind.Approach)
            {
                CancelRoute();
                _action = ActionKind.None;
            }
        }
        if (TravelPlanner.FightMount(mounted: true, inFlight: false, now - _dismountSince, DismountFallbackMs) == FightMountAction.PressDismount)
        {
            if (now >= _nextDismount)
            {
                _nextDismount = now + DismountRetryMs;
                UseDismount();
            }
            return;
        }
        Route(ActionKind.LandRoute, mark, target, now, $"Landing to fight {where}.", StartLanding, landStart: StartLanding);
    }

    private static unsafe void UseDismount()
    {
        try
        {
            var am = ActionManager.Instance();
            if (am != null)
                am->UseAction(ActionType.GeneralAction, DismountAction);
        }
        catch (Exception ex)
        {
            Plugin.Log.Warning($"[LazyHunt] Dismount failed: {ex.Message}");
        }
    }

    private static bool InFlight() => Plugin.Condition[ConditionFlag.InFlight];

    private static bool Mounted() =>
        Plugin.Condition[ConditionFlag.Mounted] || InFlight();

    private void KeepFighting(IBattleChara npc)
    {
        _engaged = true;
        if (Plugin.Targets.Target?.GameObjectId != npc.GameObjectId)
            Plugin.Targets.Target = npc;
        _gluttony.Fight(Plugin.PlayerState.ClassJob.RowId);
    }

    private void Route(ActionKind kind, HuntMark mark, Vector3 target, long now, string status, Func<CancellationToken, Task> start,
        bool restartIfMoved = false, bool keepFighting = false, Func<CancellationToken, Task>? landStart = null)
    {
        Status = status;
        if (_action == kind && _route != null)
        {
            if (!_route.IsCompleted)
            {
                // Still travelling. Re-plan only when the mark has moved, and not faster than MTR can plan.
                if (!restartIfMoved || now - _actionStarted < 1500)
                    return;
            }
            else if (_route.IsFaulted || _route.IsCanceled)
            {
                var why = _route.Exception?.GetBaseException().Message ?? "cancelled";
                _route = null;
                var retry = TravelPlanner.OnRouteFault(++_attempts, Mounted(), InFlight());
                if (retry == RouteRetryAction.Skip)
                {
                    FinishMark($"Skipped {mark.Name}: Mapping The Realm could not route ({why}).", SkipFailedMs);
                    return;
                }
                _retryWithLanding = retry == RouteRetryAction.LandingRoute;
                Log($"Route failed ({why}); retrying.");
                _nextRouteAllowed = now + 2000;
            }
            else if (kind is ActionKind.ZoneRoute or ActionKind.AetheryteRoute)
            {
                // Finished but the planner still wants this step (landed outside the zone, still too far from
                // the aetheryte): try again a bounded number of times.
                if (++_attempts >= 3)
                {
                    FinishMark($"Skipped {mark.Name}: the route finished without reaching it.", SkipFailedMs);
                    return;
                }
            }
            // A finished mark route or approach is simply re-planned toward the mark's latest position;
            // the mark timeout bounds it.
        }

        if (now < _nextRouteAllowed)
            return;

        CancelRoute();
        // Only one MTR route runs at a time: let a route LazyHunt just cancelled wind down before the next.
        if (now - _cancelledAt < MtrStopGraceMs && MtrPathing())
            return;

        _nextRouteAllowed = now + 1500;
        if (!keepFighting)
            _gluttony.Pause();
        _cts = new CancellationTokenSource();
        var useLanding = _retryWithLanding && landStart != null && Mounted();
        _retryWithLanding = false;
        try
        {
            _route = (useLanding ? landStart! : start)(_cts.Token);
        }
        catch (Exception ex)
        {
            _route = Task.FromException(ex);
        }
        _routeTarget = target;
        _arrivedAt = 0;
        SetAction(kind, now);
    }

    private bool MtrPathing()
    {
        try { return _mtr.IsPathing; }
        catch { return false; }
    }

    private void SetAction(ActionKind kind, long now)
    {
        if (_action != kind)
        {
            _attempts = 0;
            _retryWithLanding = false;
        }
        _action = kind;
        _actionStarted = now;
    }

    private void CancelRoute()
    {
        if (_cts != null)
        {
            try { _cts.Cancel(); }
            catch
            {
                // Mapping The Realm gone: nothing to stop.
            }
            _cts.Dispose();
            _cts = null;
            _cancelledAt = Environment.TickCount64;
        }
        if (_route is { IsCompleted: true })
            _ = _route.Exception; // observe
        _route = null;
    }

    private bool LifestreamBusy()
    {
        try { return _lifestream.Available && _lifestream.IsBusy(); }
        catch { return false; }
    }

    /// <summary>Aborts a Lifestream world visit or instance change only when LazyHunt started it.</summary>
    private void AbortOurLifestream()
    {
        if (!_lifestreamOurs)
            return;
        _lifestreamOurs = false;
        try
        {
            if (_lifestream.Available && _lifestream.IsBusy())
            {
                _lifestream.Abort();
                Log("Aborted the Lifestream travel LazyHunt started.");
            }
        }
        catch
        {
            // Lifestream gone: nothing to abort.
        }
    }

    private HashSet<string> Skips(long now)
    {
        foreach (var k in _skipUntil.Where(kv => kv.Value <= now).Select(kv => kv.Key).ToList())
            _skipUntil.Remove(k);
        return new HashSet<string>(_skipUntil.Keys, StringComparer.Ordinal);
    }

    private void BeginMark(HuntMark mark, long now)
    {
        if (_homeTripRunning)
        {
            // A new mark beats the trip home.
            AbortOurLifestream();
            _homeTripRunning = false;
            _homeStatus = null;
            _rebase = false;
        }
        _current = mark;
        _markStarted = now;
        _engaged = false;
        _arrivedAt = 0;
        _attempts = 0;
        _retryWithLanding = false;
        _dismountSince = 0;
        _action = ActionKind.None;
        Log($"Going after {mark.Name}: {_data.WorldName(mark.WorldId)}, {_data.ZoneName(mark.TerritoryId)}{(mark.Instance != 0 ? $" instance {mark.Instance}" : "")}, {mark.HpPercent:0}% HP.");
    }

    private void FinishMark(string message, long skipMs)
    {
        if (_current != null)
            _skipUntil[_current.Key] = Environment.TickCount64 + skipMs;
        CancelRoute();
        _action = ActionKind.None;
        if (!Plugin.Condition[ConditionFlag.InCombat])
            _gluttony.Pause();
        _current = null;
        _engaged = false;
        _retryWithLanding = false;
        _dismountSince = 0;
        Status = message;
        Log(message);
    }

    private static IBattleChara? FindMark(HuntMark mark, PlayerPlace place)
    {
        if (place.WorldId != mark.WorldId || place.TerritoryId != mark.TerritoryId)
            return null;
        if (mark.Instance != 0 && place.Instance != 0 && mark.Instance != place.Instance)
            return null;
        IBattleChara? best = null;
        var bestD = float.MaxValue;
        foreach (var o in Plugin.Objects)
        {
            if (o is not IBattleNpc npc || npc.NameId != mark.NameId || npc.IsDead || !npc.IsTargetable || npc.CurrentHp == 0)
                continue;
            var d = Vector3.Distance(npc.Position, mark.Position);
            if (d < bestD)
            {
                best = npc;
                bestD = d;
            }
        }
        return best;
    }

    private static bool PlayerReady() =>
        !Plugin.Condition[ConditionFlag.BetweenAreas]
        && !Plugin.Condition[ConditionFlag.BetweenAreas51]
        && !Plugin.Condition[ConditionFlag.OccupiedInCutSceneEvent]
        && !Plugin.Condition[ConditionFlag.OccupiedInEvent]
        && !Plugin.Condition[ConditionFlag.OccupiedInQuestEvent];

    private static bool InDutyOrCutscene() =>
        Plugin.Condition[ConditionFlag.BoundByDuty]
        || Plugin.Condition[ConditionFlag.BoundByDuty56]
        || Plugin.Condition[ConditionFlag.BoundByDuty95]
        || Plugin.Condition[ConditionFlag.WatchingCutscene]
        || Plugin.Condition[ConditionFlag.WatchingCutscene78]
        || Plugin.Condition[ConditionFlag.OccupiedInCutSceneEvent];

    /// <summary>Checks the four plugins once a second (not every frame): sets <see cref="Blocker" /> and the requirements line.</summary>
    private void RefreshRequirements()
    {
        bool mtr;
        string? mtrProblem = null;
        try
        {
            var available = _mtr.IsAvailable;
            var apiVersion = available ? _mtr.ApiVersion : 0;
            var hasV2 = available && (_mtrIsReady.HasFunction || _mtrStopAsync.HasFunction);
            mtrProblem = MtrCompatibility.Problem(available, apiVersion, hasV2);
        }
        catch (Exception ex)
        {
            mtrProblem = $"Mapping The Realm did not answer ({ex.Message}).";
        }
        mtr = mtrProblem == null;
        var lifestream = _lifestream.Available;
        _gluttonyLoaded = _gluttony.IsLoaded;
        var sonarOk = _sonar.Problem == null;
        var sonarNotYetRead = _sonar.Problem != null && _sonar.Problem.StartsWith("Sonar has not been read", StringComparison.Ordinal);

        Blocker = !sonarOk && !sonarNotYetRead ? _sonar.Problem
            : mtrProblem
              ?? (!lifestream ? "Lifestream is not installed or not loaded."
                  : !_gluttonyLoaded ? "Gluttony Combo is not installed or not loaded."
                  : null);

        string Mark(bool ok) => ok ? "ready" : "missing";
        _requirements = $"Sonar {Mark(sonarOk)} · Mapping The Realm {Mark(mtr)} · Lifestream {Mark(lifestream)} · Gluttony {Mark(_gluttonyLoaded)}";
    }

    /// <summary>"No A rank to hunt: Sonar lists 12 (8 filtered out, 3 too low to reach, 1 dead)."</summary>
    private static string WhyNothing(IReadOnlyList<MarkRow> rows)
    {
        if (rows.Count == 0)
            return "Waiting for Sonar to report an A rank.";
        var parts = rows.GroupBy(r => r.Verdict)
            .OrderByDescending(g => g.Count())
            .Select(g => $"{g.Count()} {MarkPicker.Describe(g.Key).ToLowerInvariant()}");
        return $"No A rank to hunt right now: Sonar lists {rows.Count} ({string.Join(", ", parts)}).";
    }

    private static void Log(string message) => Plugin.Log.Information($"[LazyHunt] {message}");
}
