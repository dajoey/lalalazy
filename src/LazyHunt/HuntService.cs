using System.Numerics;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Game.ClientState.Objects.Types;
using LazyHunt.Core;
using LazyHunt.Game;
using LazyHunt.Ipc;
using MappingTheRealm.Ipc;

namespace LazyHunt;

/// <summary>
///     Runs the hunt each frame: reads Sonar, picks the next A rank, and drives Lifestream, Mapping The Realm
///     and Gluttony Combo one step at a time. Decisions live in Core (MarkPicker, TravelPlanner); this class
///     only reads the game and calls the other plugins.
/// </summary>
internal sealed class HuntService : IDisposable
{
    /// <summary>A visible mark farther than this is still reached by the normal (mounted, flying) route.</summary>
    private const float FlyWithin = 30f;

    private const long WorldChangeTimeoutMs = 180_000;
    private const long InstanceChangeTimeoutMs = 60_000;
    private const long MarkTimeoutMs = 8 * 60_000;
    private const long NotFoundAfterArriveMs = 20_000;
    private const long SkipKilledMs = 30 * 60_000;
    private const long SkipFailedMs = 10 * 60_000;

    private enum ActionKind
    {
        None,
        WorldChange,
        ZoneRoute,
        AetheryteRoute,
        InstanceChange,
        MarkRoute,
        Approach,
    }

    private readonly Plugin _p;
    private readonly SonarReader _sonar;
    private readonly GameData _data;
    private readonly LifestreamIpc _lifestream;
    private readonly GluttonyIpc _gluttony;
    private readonly MappingTheRealmIpc _mtr;

    private readonly Dictionary<string, long> _skipUntil = new(StringComparer.Ordinal);
    private long _nextSonarRead;

    private HuntMark? _current;
    private long _markStarted;
    private bool _engaged;
    private long _arrivedAt;
    private int _attempts;

    private ActionKind _action;
    private long _actionStarted;
    private Task? _route;
    private CancellationTokenSource? _cts;
    private Vector3 _routeTarget;
    private long _nextRouteAllowed;

    public HuntService(Plugin p)
    {
        _p = p;
        _sonar = new SonarReader(Plugin.Pi, Plugin.Log);
        _data = new GameData(Plugin.Data);
        _lifestream = new LifestreamIpc(Plugin.Pi);
        _gluttony = new GluttonyIpc(Plugin.Pi, Plugin.Log);
        _mtr = new MappingTheRealmIpc(Plugin.Pi);
    }

    public bool Running { get; private set; }

    /// <summary>One plain line: what the hunt is doing or waiting on.</summary>
    public string Status { get; private set; } = "Off.";

    /// <summary>Why the hunt cannot run (a required plugin missing or unreadable), or null.</summary>
    public string? Blocker { get; private set; }

    public bool Paused { get; private set; }

    public HuntMark? Current => _current;

    public IReadOnlyList<MarkRow> Rows { get; private set; } = Array.Empty<MarkRow>();

    public GameData Data => _data;

    public SonarReader Sonar => _sonar;

    public void Start()
    {
        if (Running)
            return;
        Running = true;
        Paused = false;
        Status = "Looking for an A rank.";
        Log("Started.");
    }

    public void Stop(string reason = "Stopped.")
    {
        CancelRoute();
        if (_action is ActionKind.WorldChange or ActionKind.InstanceChange)
        {
            try
            {
                if (_lifestream.Available && _lifestream.IsBusy())
                    _lifestream.Abort();
            }
            catch
            {
                // Lifestream gone: nothing to abort.
            }
        }
        _action = ActionKind.None;
        _gluttony.Release();
        if (Running)
            Log($"Stopped: {reason}");
        Running = false;
        Paused = false;
        _current = null;
        Status = reason;
    }

    public void Dispose()
    {
        Stop("Unloaded.");
    }

    public void Tick()
    {
        var now = Environment.TickCount64;
        if (now >= _nextSonarRead)
        {
            _nextSonarRead = now + 1000;
            _sonar.Refresh();
        }

        Blocker = FindBlocker();
        var local = Plugin.Objects.LocalPlayer;
        if (local == null || !Plugin.PlayerState.IsLoaded)
        {
            Rows = Array.Empty<MarkRow>();
            return;
        }

        var place = new PlayerPlace(Plugin.PlayerState.CurrentWorld.RowId, Plugin.ClientState.TerritoryType, CurrentInstance(), local.Position);
        var settings = _p.Config.ToPicker();
        var currentDc = _data.DataCenterOf(place.WorldId);
        Func<uint, bool> sameDc = w => w != 0 && _data.DataCenterOf(w) == currentDc;
        foreach (var k in _skipUntil.Where(kv => kv.Value <= now).Select(kv => kv.Key).ToList())
            _skipUntil.Remove(k);
        var skipped = new HashSet<string>(_skipUntil.Keys, StringComparer.Ordinal);
        var marks = _sonar.Marks.Select(m => m with { Name = _data.MobName(m.NameId) }).ToList();
        Rows = MarkPicker.Rank(marks, place, settings, sameDc, skipped);

        if (!Running)
            return;

        if (Blocker != null)
        {
            Stop(Blocker);
            return;
        }

        if (InDutyOrCutscene())
        {
            if (!Paused)
            {
                Paused = true;
                CancelRoute();
                _action = ActionKind.None;
                _gluttony.Release();
                Log("Paused: duty or cutscene.");
            }
            Status = "Paused: in a duty or cutscene.";
            return;
        }
        Paused = false;

        // Refresh the chosen mark from Sonar, or finish it.
        if (_current != null)
        {
            var fresh = marks.FirstOrDefault(m => m.Key == _current.Key);
            if (fresh == null || !fresh.Alive)
            {
                FinishMark(_engaged ? $"{_current.Name} is down." : $"{_current.Name} died before arrival.", SkipKilledMs);
            }
            else
            {
                _current = fresh;
                if (now - _markStarted > MarkTimeoutMs)
                    FinishMark($"Gave up on {_current.Name}: not reached in 8 minutes.", SkipFailedMs);
            }
        }

        if (_current == null)
        {
            var next = Rows.FirstOrDefault(r => r.Verdict == MarkVerdict.Next)?.Mark;
            if (next == null)
            {
                if (!Plugin.Condition[ConditionFlag.InCombat])
                    _gluttony.Pause();
                Status = _sonar.Problem ?? "Waiting for Sonar to report an A rank that passes the filter.";
                return;
            }
            BeginMark(next, now);
        }

        var mark = _current!;
        var npc = FindMark(mark, place);
        var visible = npc != null;
        var gap = visible ? TravelPlanner.Horizontal(local.Position, npc!.Position) - npc.HitboxRadius - local.HitboxRadius : float.MaxValue;
        var role = _data.RoleOf(Plugin.PlayerState.ClassJob.RowId);
        var range = TravelPlanner.EngageRangeForRole(role) + (_engaged ? TravelPlanner.RangeSlack : 0f);
        var sameZone = place.WorldId == mark.WorldId && place.TerritoryId == mark.TerritoryId;

        bool lifestreamBusy;
        int instanceCount = 0;
        bool canChangeInstance = false;
        try
        {
            lifestreamBusy = _lifestream.IsBusy();
            if (sameZone && mark.Instance != 0)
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

        var inputs = new TravelInputs
        {
            Player = place,
            Mark = mark,
            PlayerReady = PlayerReady(local),
            LifestreamBusy = lifestreamBusy,
            InstanceCount = instanceCount,
            CanChangeInstance = canChangeInstance,
            MarkVisible = visible,
            Gap = gap,
            EngageRange = range,
        };
        var step = TravelPlanner.Next(inputs);
        if (step == HuntStep.Approach && gap > FlyWithin)
            step = HuntStep.RouteToMark;

        var inCombat = Plugin.Condition[ConditionFlag.InCombat];
        var where = $"{mark.Name} ({_data.WorldName(mark.WorldId)}, {_data.ZoneName(mark.TerritoryId)}{(mark.Instance != 0 ? $" {mark.Instance}" : "")}, {mark.HpPercent:0}%)";

        switch (step)
        {
            case HuntStep.Wait:
                Status = lifestreamBusy ? $"Lifestream is travelling. Target: {where}." : $"Waiting to act. Target: {where}.";
                if (_action == ActionKind.WorldChange && now - _actionStarted > WorldChangeTimeoutMs)
                    FinishMark($"Gave up on {mark.Name}: the world change did not finish.", SkipFailedMs);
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
                    token => _mtr.PathToTerritoryAsync(mark.TerritoryId, token));
                break;

            case HuntStep.GoToAetheryte:
            {
                var aetheryte = _data.AetheryteOf(mark.TerritoryId);
                if (aetheryte == 0)
                {
                    FinishMark($"Skipped {mark.Name}: {_data.ZoneName(mark.TerritoryId)} has no aetheryte to change instance at.", SkipFailedMs);
                    break;
                }
                Route(ActionKind.AetheryteRoute, mark, Vector3.Zero, now, $"Going to the aetheryte to change instance. Target: {where}.",
                    token => _mtr.PathToInteractableAsync(mark.TerritoryId, aetheryte, token));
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
                SetAction(ActionKind.InstanceChange, now);
                Status = $"Changing to instance {mark.Instance}. Target: {where}.";
                Log($"Instance change to {mark.Instance} for {where}.");
                break;

            case HuntStep.RouteToMark:
            {
                var target = visible ? npc!.Position : mark.Position;
                if (!visible && _action == ActionKind.MarkRoute && _route is { IsCompletedSuccessfully: true })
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
                var moved = Vector3.Distance(target, _routeTarget) > 15f;
                Route(ActionKind.MarkRoute, mark, target, now, $"Heading to {where}.",
                    token => _mtr.PathToAreaAsync(mark.TerritoryId, target, 10f, false, token), restartIfMoved: moved);
                break;
            }

            case HuntStep.Approach:
            {
                var target = npc!.Position;
                if (inCombat)
                    KeepFighting(npc);
                var moved = Vector3.Distance(target, _routeTarget) > 3f;
                var reach = TravelPlanner.EngageRangeForRole(role);
                Route(ActionKind.Approach, mark, target, now, $"Closing in on {where}.",
                    token => _mtr.PathToAreaAsync(mark.TerritoryId, target, reach, false, token,
                        new MovementOptions { UseMount = false, UseFlight = false }),
                    restartIfMoved: moved);
                break;
            }

            case HuntStep.Fight:
                if (_action is ActionKind.Approach or ActionKind.MarkRoute)
                {
                    CancelRoute();
                    _action = ActionKind.None;
                }
                if (!_engaged)
                    Log($"Engaging {where}.");
                _engaged = true;
                KeepFighting(npc!);
                Status = $"Fighting {where}.";
                break;
        }
    }

    private void KeepFighting(IBattleChara npc)
    {
        _engaged = true;
        if (Plugin.Targets.Target?.GameObjectId != npc.GameObjectId)
            Plugin.Targets.Target = npc;
        _gluttony.Fight(Plugin.PlayerState.ClassJob.RowId);
    }

    private void Route(ActionKind kind, HuntMark mark, Vector3 target, long now, string status, Func<CancellationToken, Task> start, bool restartIfMoved = false)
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
                if (++_attempts >= 3)
                {
                    FinishMark($"Skipped {mark.Name}: Mapping The Realm could not route ({why}).", SkipFailedMs);
                    return;
                }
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
            // the 8-minute mark timeout bounds it.
        }

        if (now < _nextRouteAllowed)
            return;

        CancelRoute();
        _nextRouteAllowed = now + 1500;
        _gluttony.Pause();
        _cts = new CancellationTokenSource();
        try
        {
            _route = start(_cts.Token);
        }
        catch (Exception ex)
        {
            _route = Task.FromException(ex);
        }
        _routeTarget = target;
        _arrivedAt = 0;
        SetAction(kind, now);
    }

    private void SetAction(ActionKind kind, long now)
    {
        if (_action != kind)
            _attempts = 0;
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
        }
        if (_route is { IsCompleted: true })
            _ = _route.Exception; // observe
        _route = null;
    }

    private void BeginMark(HuntMark mark, long now)
    {
        _current = mark;
        _markStarted = now;
        _engaged = false;
        _arrivedAt = 0;
        _attempts = 0;
        _action = ActionKind.None;
        Log($"Going after {mark.Name}: {_data.WorldName(mark.WorldId)}, {_data.ZoneName(mark.TerritoryId)}{(mark.Instance != 0 ? $" instance {mark.Instance}" : "")}, {mark.HpPercent:0}% HP.");
    }

    private void FinishMark(string message, long skipMs)
    {
        if (_current != null)
            _skipUntil[_current.Key] = Environment.TickCount64 + skipMs;
        CancelRoute();
        _action = ActionKind.None;
        _gluttony.Pause();
        _current = null;
        _engaged = false;
        Status = message;
        Log(message);
    }

    private static IBattleChara? FindMark(HuntMark mark, PlayerPlace place)
    {
        if (place.WorldId != mark.WorldId || place.TerritoryId != mark.TerritoryId)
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

    private uint CurrentInstance()
    {
        try
        {
            return _lifestream.Available ? (uint)Math.Max(0, _lifestream.CurrentInstance()) : 0;
        }
        catch
        {
            return 0;
        }
    }

    private static bool PlayerReady(IGameObject local) =>
        !local.IsDead
        && !Plugin.Condition[ConditionFlag.BetweenAreas]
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

    /// <summary>The first missing requirement in plain words, or null when everything answers.</summary>
    private string? FindBlocker()
    {
        if (_sonar.Problem != null && !_sonar.Problem.StartsWith("Sonar has not been read", StringComparison.Ordinal))
            return _sonar.Problem;
        try
        {
            if (!_mtr.IsAvailable)
                return "Mapping The Realm is not installed or not loaded.";
            if (_mtr.ApiVersion < 6)
                return "Mapping The Realm is too old (needs IPC version 6 or later).";
        }
        catch (Exception ex)
        {
            return $"Mapping The Realm did not answer ({ex.Message}).";
        }
        if (!_lifestream.Available)
            return "Lifestream is not installed or not loaded.";
        if (!_gluttony.IsLoaded)
            return "Gluttony Combo is not installed or not loaded.";
        return null;
    }

    public string RequirementsLine()
    {
        string Mark(bool ok) => ok ? "ready" : "missing";
        bool mtr;
        try { mtr = _mtr.IsAvailable && _mtr.ApiVersion >= 6; }
        catch { mtr = false; }
        return $"Sonar {Mark(_sonar.Problem == null)} · Mapping The Realm {Mark(mtr)} · Lifestream {Mark(_lifestream.Available)} · Gluttony {Mark(_gluttony.IsLoaded)}";
    }

    private static void Log(string message) => Plugin.Log.Information($"[LazyHunt] {message}");
}
