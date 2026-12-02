using ECommons.GameHelpers;
using ECommons.Logging;
using FFXIVClientStructs.FFXIV.Client.Game;
using RotationSolver.Decisions;

namespace RotationSolver.Basic.Helpers;

/// <summary>
/// "Fire my Limit Break automatically" (<c>AutoLimitBreak</c>): in a PvP fight, when the game says the player's
/// PvP Limit Break can be used, <see cref="LimitBreakRule"/> decides from what is in view whether to fire it now and
/// at whom. A "fire" opens a <see cref="LimitBreakTiming.WindowSeconds"/> window in which the Limit Break is offered
/// on every frame it stays usable, and PvP Solver's own timing picks the frame it goes off. Nothing here moves the
/// character. Game-thread only: the rotation calls it.
/// </summary>
public static class AutoLimitBreakCaller
{
    private const ulong NoTarget = 0xE0000000;

    private static double _fireUntil;
    private static ulong? _fireTarget;
    private static double _lastWindowEnd = double.MinValue / 2;
    private static double _lastDecided = double.MinValue / 2;

    /// <summary>Monotonic seconds.</summary>
    public static double Now => Environment.TickCount64 / 1000.0;

    /// <summary>The enemy a live fire window is aimed at (null when none, or the Limit Break has no enemy target).</summary>
    public static ulong? PendingTarget => Now < _fireUntil ? _fireTarget : null;

    /// <summary>
    /// The job's PvP Limit Break is usable as itself (not turned into its follow-up action) on this target, by the game's
    /// own check. Casting and the GCD do not count against it: PvP Solver's action timing handles those. A placed
    /// (ground) Limit Break is checked with no target, as the game does for placed actions.
    /// </summary>
    public static unsafe bool Usable(IBaseAction? limitBreak, ulong targetId)
    {
        ActionManager* manager = ActionManager.Instance();
        if (limitBreak == null || manager == null || limitBreak.Info.AdjustedID != limitBreak.ID)
        {
            return false;
        }

        ulong onWhom = limitBreak.Info.TargetAreaAction ? NoTarget : targetId;
        return manager->GetActionStatus(ActionType.Action, limitBreak.ID, onWhom, checkRecastActive: false, checkCastingActive: false) == 0;
    }

    /// <summary>
    /// Called by the rotation before it picks its next action. Returns the Limit Break as the next action while a fire
    /// window is open and the game says it is usable on the window's target. The window closes as soon as the Limit
    /// Break is used or unusable; the rule is asked again no sooner than <see cref="LimitBreakTiming.RetrySeconds"/>
    /// after the window's end. One log line per window.
    /// </summary>
    public static bool TryFire(IBaseAction? limitBreak, out IAction? act)
    {
        act = null;
        IBattleChara? me = Player.Object;
        if (limitBreak == null || me == null)
        {
            return false;
        }

        double now = Now;
        if (now >= _fireUntil)
        {
            if (!LimitBreakTiming.MayDecide(now, _fireUntil, _lastWindowEnd, _lastDecided))
            {
                return false;
            }

            _lastDecided = now;
            LimitBreakCall call;
            try
            {
                call = Decide(limitBreak, me);
            }
            catch (Exception ex)
            {
                // Never let a fact read take the rotation's frame: no Limit Break this time, the rotation goes on.
                PluginLog.Debug($"[AutoLimitBreak] decision failed: {ex.Message}");
                return false;
            }

            if (call.Verdict != LimitBreakVerdict.Fire)
            {
                return false;
            }

            _fireUntil = now + LimitBreakTiming.WindowSeconds;
            _fireTarget = call.Target;
            _lastWindowEnd = _fireUntil; // the retry gap counts from the end of this window
            PluginLog.Information($"[AutoLimitBreak] LB|fire-window action={limitBreak.ID} target={(call.Target == null ? "none" : "enemy")} why={call.Why}");
        }

        ulong? aim = _fireTarget;
        if (!Usable(limitBreak, aim ?? me.GameObjectId))
        {
            // Used (it turned into its follow-up, or the gauge emptied) or not usable any more: close the window.
            _fireUntil = now;
            return false;
        }

        // FindHostileRaw puts a pending Limit Break target first, so the action's own target pick lands on it.
        if (!limitBreak.CanUse(out act, skipStatusProvideCheck: true, skipTargetStatusNeedCheck: true, usedUp: true,
                skipAoeCheck: true, skipTTKCheck: true))
        {
            act = null; // PvP Solver's own timing: a later frame of the window may still fire
            return false;
        }

        // Line, cone and splash Limit Breaks pick their own "most enemies" target; the rule chose one, and the game has
        // just confirmed the Limit Break is usable on it, so aim there (Use() fires at Target as set here).
        if (aim != null && !limitBreak.Info.TargetAreaAction && limitBreak.Target.Target?.GameObjectId != aim)
        {
            IBattleChara? chosen = null;
            foreach (IBattleChara b in DataCenter.AllHostileTargets)
            {
                if (b != null && b.GameObjectId == aim && !b.IsDead)
                {
                    chosen = b;
                    break;
                }
            }

            // The game's usable check ignores range; the enemy may have moved since the rule read it.
            if (chosen == null || !InRangeAndSight(limitBreak.AdjustedID, chosen))
            {
                act = null;
                return false;
            }

            limitBreak.Target = new TargetResult(chosen, [chosen], chosen.Position);
        }

        return true;
    }

    /// <summary>Reads what is in view into the rule's facts and asks <see cref="LimitBreakRule.Decide"/>.</summary>
    private static LimitBreakCall Decide(IBaseAction limitBreak, IBattleChara me)
    {
        string job = me.ClassJob.Value.Abbreviation.ToString();
        if (!LimitBreakRule.Specs.ContainsKey(job) || limitBreak.Info.AdjustedID != limitBreak.ID)
        {
            return LimitBreakCall.NotAsked;
        }

        bool selfOk = Usable(limitBreak, me.GameObjectId);
        bool areaLb = limitBreak.Info.TargetAreaAction;
        float lbRange = limitBreak.TargetInfo.Range;
        bool sam = job == "SAM";

        var enemies = new List<LimitBreakEnemy>();
        foreach (IBattleChara b in DataCenter.AllHostileTargets)
        {
            if (b == null || b.IsDead || b.MaxHp == 0)
            {
                continue;
            }

            float dist = b.DistanceToPlayer();
            enemies.Add(new LimitBreakEnemy(
                b.GameObjectId,
                RealHp.HpRatio(b.CurrentHp, b.MaxHp),
                b.CurrentHp,
                dist,
                b.Position.X - me.Position.X,
                b.Position.Z - me.Position.Z,
                b.HasStatus(false, StatusID.Guard),
                HasInvincibleStatus(b),
                b.TargetObjectId == me.GameObjectId,
                sam && b.HasStatus(true, StatusID.Kuzushi),
                // A placed (ground) Limit Break goes where PvP Solver aims it; the game answers for the player. An aimed
                // one counts an enemy only when the game would also let it reach that enemy now: its usable check
                // ignores range, and an enemy the rule picks but the window cannot reach would hold the Limit Break
                // back on every try while it stays at the edge of range.
                areaLb ? selfOk && dist <= lbRange : Usable(limitBreak, b.GameObjectId) && InRangeAndSight(limitBreak.AdjustedID, b)));
        }

        if (enemies.Count == 0)
        {
            return LimitBreakCall.NotAsked;
        }

        // Nearest first, as the rule's original input was: equal picks break toward the nearer enemy.
        enemies.Sort((x, y) => MathF.Max(0f, x.Dist).CompareTo(MathF.Max(0f, y.Dist)));

        var party = new List<LimitBreakAlly>();
        foreach (IBattleChara a in DataCenter.PartyMembers)
        {
            if (a != null && a.GameObjectId != me.GameObjectId && !a.IsDead && a.MaxHp != 0)
            {
                party.Add(new LimitBreakAlly(RealHp.HpRatio(a.CurrentHp, a.MaxHp), a.DistanceToPlayer()));
            }
        }

        bool ready = selfOk || enemies.Any(e => e.LimitBreakOk);
        return LimitBreakRule.Decide(job, ready, selfOk, RealHp.HpRatio(me.CurrentHp, me.MaxHp), me.Rotation, enemies, party);
    }

    /// <summary>Range and line of sight from the player to the target, as TargetHelper checks it (565: facing only).</summary>
    private static unsafe bool InRangeAndSight(uint actionId, IBattleChara target)
    {
        IBattleChara? me = Player.Object;
        if (me == null || target.Address == IntPtr.Zero)
        {
            return false;
        }

        uint err = ActionManager.GetActionInRangeOrLoS(actionId,
            (FFXIVClientStructs.FFXIV.Client.Game.Object.GameObject*)me.Address,
            (FFXIVClientStructs.FFXIV.Client.Game.Object.GameObject*)target.Address);
        return err == 0 || err == 565;
    }

    private static bool HasInvincibleStatus(IBattleChara b)
    {
        if (b.StatusList == null)
        {
            return false;
        }

        foreach (var status in b.StatusList)
        {
            if (status != null && status.IsInvincible())
            {
                return true;
            }
        }

        return false;
    }
}
