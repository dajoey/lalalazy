#region

using Dalamud.Game.ClientState.JobGauge.Types;
using Dalamud.Game.ClientState.Objects.Types;
using Dalamud.Game.ClientState.Statuses;
using ECommons;
using ECommons.DalamudServices;
using ECommons.ExcelServices;
using ECommons.GameFunctions;
using ECommons.GameHelpers;
using ECommons.Logging;
using ECommons.Throttlers;
using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.Game.UI;
using Lumina.Excel.Sheets;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using GluttonyCombo.Data;
using System.Runtime.CompilerServices;
using GluttonyCombo.API.Enum;
using GluttonyCombo.Combos.PvE;
using GluttonyCombo.Combos.PvE.Enums;
using GluttonyCombo.Core;
using GluttonyCombo.CustomComboNS;
using GluttonyCombo.CustomComboNS.Functions;
using GluttonyCombo.Extensions;
using GluttonyCombo.Native;
using GluttonyCombo.Services;
using GluttonyCombo.Services.IPC_Subscriber;
using GluttonyCombo.Window.Functions;
using static GluttonyCombo.CustomComboNS.Functions.CustomComboFunctions;
using static GluttonyCombo.CustomComboNS.Functions.Jobs;
using static GluttonyCombo.Data.ActionWatching;
using ActionType = FFXIVClientStructs.FFXIV.Client.Game.ActionType;
using Content = ECommons.GameHelpers.Content;

#endregion

namespace GluttonyCombo.AutoRotation;

internal unsafe class AutoRotationController
{
    public static AutoRotationConfigIPCWrapper? cfg;

    public static long HealThrottle = 0;
    private static DateTime _friendlyDiagLast = DateTime.MinValue;

    static bool _lockedST = false;
    static bool _lockedAoE = false;

    static DateTime? TimeToHeal;

    const float QueryRange = 30f;

    public static bool WouldLikeToGroundTarget;
    public static bool Paused;
    public static int UnpauseSeconds;

    public static IGameObject? AutorotHealTarget;
    public static bool AutorotRaidwiding;
    public static int AutorotRaidwides = 0;
    internal static DateTime LastRaidwideMitTime = DateTime.MinValue;
    internal const double RaidwideMitCooldownSeconds = 15.0;

    /// <summary>True while we are within the minimum gap from the last
    /// raidwide mitigation cast. Use this to gate both the autorot path
    /// and the combo-replacement path (WHM/AST/etc. RaidwideX helpers).</summary>
    internal static bool RaidwideMitOnCooldown =>
        (DateTime.UtcNow - LastRaidwideMitTime).TotalSeconds < RaidwideMitCooldownSeconds;

    /// <summary>Record a raidwide-mit cast at "now".</summary>
    internal static void MarkRaidwideMitUsed() => LastRaidwideMitTime = DateTime.UtcNow;

    // --- Raidwide AoE SHIELD gate (SGE Eukrasian Prognosis / SCH Succor) ---
    // Tracked separately from the mit gate so a healer fires ONE shield and then
    // immediately follows it with ONE mitigation on the same raidwide. (testing 2026-06-27)
    internal static DateTime LastRaidwideShieldTime = DateTime.MinValue;
    internal const double RaidwideShieldCooldownSeconds = 10.0;
    internal static bool RaidwideShieldOnCooldown =>
        (DateTime.UtcNow - LastRaidwideShieldTime).TotalSeconds < RaidwideShieldCooldownSeconds;
    internal static void MarkRaidwideShieldUsed() => LastRaidwideShieldTime = DateTime.UtcNow;

    // SGE raidwide shield intention-lock: once we cast Eukrasia FOR the shield, NOTHING else
    // casts until Eukrasian Prognosis is out. (testing 2026-06-27)
    private static bool _shieldEukrasiaPending;
    private static DateTime _shieldLockExpiry = DateTime.MinValue;
    // SCH raidwide shield is a HARD cast (testing 2026-06-27): hold the lock through the whole cast
    // and mark the shield done only when the cast COMPLETES (the action registering as used).
    // Commit latch (mirrors SGE's _shieldEukrasiaPending): once we start the Succor cast, keep the
    // lock engaged until it completes even after GroupDamageIncoming() flips false. (testing 2026-06-27)
    private static bool _schShieldPending;
    private static DateTime _schShieldExpiry = DateTime.MinValue;

    // --- WHM/AST timed AoE regen commit-latches (testing 2026-07-01) ---
    // Medica II/III and Aspected Helios / Helios Conjunction are HARD casts. Same pattern as the
    // SCH shield: once the cast is issued, hold the lock through the WHOLE cast and mark the gate
    // only on COMPLETION (the action registering as used), so the rotation can never cancel a
    // half-started cast.
    private static bool _whmRegenPending;
    private static DateTime _whmRegenExpiry = DateTime.MinValue;
    private static bool _astRegenPending;
    private static DateTime _astRegenExpiry = DateTime.MinValue;
    // How long AFTER the boss cast bar resolves the timed regen should FINISH casting. Raidwide
    // damage never applies at the bar - the effect packet lands ~0.6-1.5s later, and that delay is
    // per-spell and NOT available in the game sheets, so it has to be a tuned constant. 1.2s aims
    // the heal at/just after the typical application. (testing 2026-07-01: 0.5s landed pre-hit.)
    private const float RegenLandDelaySeconds = 1.2f;
    // Arm-at-detect state: the fire time is scheduled the moment the raidwide bar is first seen,
    // so the gates get the whole bar of leeway instead of a fraction-of-a-second sample window.
    private static bool _whmRegenArmed;
    private static DateTime _whmRegenFireAt = DateTime.MinValue;
    private static bool _astRegenArmed;
    private static DateTime _astRegenFireAt = DateTime.MinValue;
    // True only during the raidwide regen lock's own UseAction(regen) call, so the combo replacement hook lets that press through.
    internal static bool RegenLockPressing;
    public static bool TankbusterHandled = false;

    private static Dictionary<Preset, bool> _autoActions => Presets.GetJobAutorots;

    public AutoRotationController()
    {
        OnPartyCombatChanged += ResetError;
        Svc.Chat.ChatMessage += ScanForWarnings;
        OnStatusChanged += StatusChanged;
    }

    private void StatusChanged(uint statusId, bool onPlayer)
    {
        Svc.Log.Verbose($"[AutoRotStatusCheck] {((ushort)statusId).StatusName()} {(onPlayer ? "Gained" : "Lost")}");
    }

    private void ScanForWarnings(Dalamud.Game.Chat.IHandleableChatMessage message)
    {
        if (message.LogKind != Dalamud.Game.Text.XivChatType.SystemMessage)
            return;

        bool pauseWarningFound = false;
        bool raidwideWarningFound = false;
        var logMessages = Svc.Data.Excel.GetSheet<LogMessage>();
        switch (Content.TerritoryID)
        {
            default:
                break;
        }

        if (pauseWarningFound)
        {
            Paused = true;
            Svc.Framework.RunOnTick(() => Paused = false, TimeSpan.FromSeconds(UnpauseSeconds));
        }
    }

    /// <summary>
    ///     The freeze state already reported, per reason, so FZ| lines emit on change
    ///     only. Two flags, not one shared tuple (FZ-2, 2026-10-11): ShouldSkipAutorotation
    ///     reports Penalty and Reflect on the same tick, so a single (why, frozen) tuple
    ///     mismatched for one of them every tick and emitted frozen=0 for both at tick
    ///     rate until dalamud.log hit its size cap.
    /// </summary>
    private static bool _penaltyFreezeReported;
    private static bool _reflectFreezeReported;

    /// <summary>
    ///     Emits FZ| freeze telemetry when one of the two silent autorotation freezes
    ///     engages or releases: Penalty = the own-status Pyretic/Acceleration-Bomb
    ///     scanner; Reflect = the enemy reflect/counter-stance scanner behind
    ///     "Un-target and stop actions for Pyretics". Until 1.0.4.297 both suppressed
    ///     the rotation with nothing in the log - a run could end with zero presses
    ///     and no line naming the cause (2026-10-10 Eureka Orthos report). Mirrors the
    ///     CT| tap: gated behind the same "Combo Decision Telemetry" switch, plugin
    ///     log + ring, and never allowed to break the rotation.
    /// </summary>
    private static void ReportFreeze(string why, bool frozen)
    {
        var edge = why == "Penalty"
            ? ComboTelemetryFormat.ShouldEmitFreeze(ref _penaltyFreezeReported, frozen)
            : ComboTelemetryFormat.ShouldEmitFreeze(ref _reflectFreezeReported, frozen);
        if (!edge)
            return;
        if (!Service.Configuration.ComboTelemetry)
            return;

        try
        {
            var line = ComboTelemetryFormat.BuildFreezeLine(
                DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
                Player.Job.ToString(), why, frozen);
            Svc.Log.Information(line);
            Lalalazy.Telemetry.LalaTelemetry.Record(line);
        }
        catch (Exception ex)
        {
            // A telemetry tap must never be able to break the rotation it reports on.
            Svc.Log.Debug($"FZ telemetry failed: {ex.Message}");
        }
    }

    /// <summary>
    ///     Toggles the auto-rotation setting.
    /// </summary>
    /// <param name="value">
    ///     Whether to enable or disable auto-rotation.
    /// </param>
    public static void ToggleAutoRotation(bool value)
    {
        Service.Configuration.RotationConfig.Enabled = value;
        Service.Configuration.Save();

        // Fork (1.0.4.297): the toggle used to leave the auto-preset caches alone, so
        // it could not recover a stale list. 2026-10-10: a job change made inside a PvP
        // map had filtered every PvE preset out of GetJobAutorots and toggling was the
        // user's recovery attempt - re-arm so a toggle always refreshes the state it
        // claims to change.
        P.IPCSearch.UpdateActiveJobPresets();

        var stateControlled =
            P.UIHelper.AutoRotationStateControlled() is not null;

        Paused = false;

        if (!Service.Configuration.SuppressAutorotCommand)
            DuoLog.Information(
                "Auto-Rotation set to "
                + (Service.Configuration.RotationConfig.Enabled ? "ON" : "OFF")
                + (stateControlled ? " " + OptionControlledByIPC : "")
            );
    }

    public void Dispose()
    {
        OnPartyCombatChanged -= ResetError;
        Svc.Chat.ChatMessage -= ScanForWarnings;
    }

    private void ResetError(bool state)
    {
        if (!state)
            Paused = false;
    }

    static bool CheckRezTarget(WrathPartyMember x) =>
        x.BattleChara is not null &&
        x.BattleChara.IsDead &&
        x.BattleChara.IsTargetable &&
        (cfg.HealerSettings.AutoRezOutOfParty || GetPartyMembers().Any(y => y.GameObjectId == x.BattleChara.GameObjectId)) &&
        GetTargetDistance(x.BattleChara) <= QueryRange &&
        !x.BattleChara.HasRaiseStatus &&
        !x.BattleChara.HasRaiseInvincibility &&
        TimeSpentDead(x.BattleChara.GameObjectId).TotalSeconds > 2;

    public static bool LockedST
    {
        get => _lockedST;
        set
        {
            //if (_lockedST != value)
            //    Svc.Log.Debug($"Locked ST updated to {value}");

            _lockedST = value;
        }
    }
    public static bool LockedAoE
    {
        get => _lockedAoE;
        set
        {
            //if (_lockedAoE != value)
            //    Svc.Log.Debug($"Locked AoE updated to {value}");

            _lockedAoE = value;
        }
    }

    static bool CombatBypass => DPSTargeting.BaseSelection.Any(x => (cfg.BypassQuest && IsQuestMob(x)) || (cfg.BypassFATE && x.Struct()->FateId != 0 && InFATE()));
    static bool NotInCombat => !GetPartyMembers().Any(x => x.BattleChara is not null && x.BattleChara.Struct()->InCombat && !x.IsOutOfPartyNPC) || PartyEngageDuration().TotalSeconds < cfg.CombatDelay;

    // Fork (1.0.4.281): the user's own out-of-combat attack settings ("Prioritise Targets Not in Combat" on,
    // "Restrict to Combat Only" off) open the OutOfCombatGate for hostile-only attacks and the DPS hard-target
    // write. Fork (1.0.4.291): while another plugin holds a fresh lease on the rotation and the user's
    // "Attack out of combat while another plugin controls Gluttony" setting is on, the same doors open for
    // as long as the control lasts - the saved options are read, never written. Decision core and harness:
    // OutOfCombatGate.OutOfCombatAttacksAllowed / ExternalControl*.
    static bool UserAllowsOutOfCombatAttacks =>
        OutOfCombatGate.OutOfCombatAttacksAllowed(cfg.InCombatOnly, cfg.DPSSettings.PreferNonCombat, ExternalControlActive);

    /// <summary>
    ///     Fork (1.0.4.291): the live external-control snapshot - how many leases
    ///     are registered, the newest control call among them (a re-assert of a
    ///     held state counts: Leasing refreshes LastUpdated on the Duplicate path),
    ///     and the display name of that newest lease for the status line and log.
    /// </summary>
    internal static (int leases, DateTime newestRefresh, string? newestName) ExternalLeaseSnapshot()
    {
        var registrations = P?.IPC?.Leasing?.Registrations;
        if (registrations is null || registrations.Count == 0)
            return (0, DateTime.MinValue, null);

        var newest = DateTime.MinValue;
        string? newestName = null;
        foreach (var lease in registrations.Values)
        {
            if (lease.LastUpdated <= newest)
                continue;
            newest = lease.LastUpdated;
            newestName = lease.PluginName;
        }

        return (registrations.Count, newest, newestName);
    }

    /// <summary>
    ///     Fork (1.0.4.291): whether another plugin is actively controlling the
    ///     rotation and the user allows the out-of-combat override while it does.
    ///     The moment the lease ends (explicit release, user revoke, IPC suspend,
    ///     the plugin-unload watchdog) or goes stale past
    ///     OutOfCombatGate.ExternalControlStalenessWindow, this is false and the
    ///     saved restriction rules again.
    /// </summary>
    static bool ExternalControlActive => ExternalControlDecision.Active;

    /// <summary>
    ///     Fork (1.0.4.304): the per-tick external-control answer, computed straight
    ///     over the lease table's values - no per-call list. (The property is read
    ///     several times per tick and built a List on every read before this; the
    ///     1.0.4.302 path allocated nothing and that stays true.) The identical
    ///     semantics live in <see cref="OutOfCombatGate.ExternalControlDecisionFor{TKey, TLease}" />
    ///     and are executed by the offline harness with fake lease values.
    /// </summary>
    static OutOfCombatGate.ExternalControlDecision ExternalControlDecision
    {
        get
        {
            var registrations = P?.IPC?.Leasing?.Registrations;
            if (registrations is null || registrations.Count == 0)
                return default;

            return OutOfCombatGate.ExternalControlDecisionFor(
                cfg is not null && cfg.AttackOutOfCombatWhileControlled,
                CurrentTerritoryIntendedUse,
                registrations.Values,
                static lease => (lease.PluginName, lease.LastUpdated));
        }
    }

    /// <summary>
    ///     Fork (1.0.4.304): the Manual and Tank_Target modes and the manual AoE branch
    ///     resolve the target straight off the player's hard target, outside the enemy
    ///     query's filter. While a controller is present a training dummy is not attacked
    ///     from there either - the 1.0.4.303 dummy guarantee covers the hard-target arms.
    ///     Without a registered controller the player's own choice stands.
    /// </summary>
    internal static IBattleChara? ExternalControlHardTargetFilter(IBattleChara? target)
        => target is not { } t || !OutOfCombatGate.IsTrainingDummy(t.NameId)
            || ExternalControlDecision.MayAttackCurrentTarget(t.NameId) ? target : null;

    // Fork (1.0.4.303): TerritoryIntendedUse of the current territory (0 city, 2 inn, 13 housing district,
    // 14 housing interior...), cached per territory id so the per-tick control check stays a field read.
    static uint _intendedUseTerritory = uint.MaxValue;
    static uint _intendedUse = uint.MaxValue;

    static uint CurrentTerritoryIntendedUse
    {
        get
        {
            var territory = Svc.ClientState.TerritoryType;
            if (territory != _intendedUseTerritory)
            {
                _intendedUse = (uint)ExcelTerritoryHelper.GetTerritoryIntendedUse(territory);
                _intendedUseTerritory = territory;
                CleanseFrameGuard.NoteTerritoryChanged(territory, DateTime.UtcNow);
            }

            return _intendedUse;
        }
    }

    /// <summary>
    ///     Fork (1.0.4.291): status-line text for the settings window while another
    ///     plugin controls the rotation; null when none does.
    /// </summary>
    internal static string? ExternalControlStatusText
    {
        get
        {
            if (cfg is null || !cfg.AttackOutOfCombatWhileControlled)
                return null;

            if (!ExternalControlActive)
                return null;

            var (_, _, newestName) = ExternalLeaseSnapshot();
            return $"External control active: {newestName ?? "another plugin"} - attacking out of combat";
        }
    }

    // Fork (1.0.4.291): one INFO line per external-control engagement/disengagement.
    // Henchman re-leases every few seconds while it drives an engagement; without the
    // 60 s dampener the log would fill with engage/release pairs. A state flip inside
    // the dampened minute stays silent and the next change past the window reports the
    // then-current state.
    static bool _externalControlLogged;
    static DateTime _externalControlLogAt = DateTime.MinValue;
    static string? _externalControlLogName;

    static void LogExternalControlState()
    {
        var active = ExternalControlActive;
        if (active == _externalControlLogged || (DateTime.Now - _externalControlLogAt).TotalSeconds < 60)
            return;

        var (_, _, newestName) = ExternalLeaseSnapshot();
        _externalControlLogged = active;
        _externalControlLogAt = DateTime.Now;
        if (active)
        {
            _externalControlLogName = newestName;
            Svc.Log.Information(
                $"External control ({newestName ?? "another plugin"}): attacking targets out of combat while it drives the rotation");
        }
        else
        {
            Svc.Log.Information(
                $"External control ended ({_externalControlLogName ?? "lease"} released, went quiet, or the territory does not take it): saved out-of-combat restriction restored");
        }
    }

    private static DateTime? _phantomHealHoldSince;
    private static DateTime _phantomHealHoldBlockedUntil = DateTime.MinValue;
    private static DateTime _phantomHealLastFired = DateTime.MinValue;

    /// <summary>Safety release for the phantom-heal hold, in seconds.</summary>
    private const double PhantomHealHoldSeconds = 4.0;

    /// <summary>
    ///     After the hold self-releases, how long before it may be taken again. Without this the
    ///     release is meaningless - the hold is simply re-taken on the next tick and the rotation
    ///     stutters instead of recovering.
    /// </summary>
    private const double PhantomHealHoldCooldownSeconds = 3.0;

    /// <summary>
    ///     Quiet period after a cure is issued. HP does not update until the cast lands, so
    ///     without this the next tick still sees the same low HP and fires another cure - the
    ///     oGCD self-heals are only gated by animation lock, so several can burn inside a couple
    ///     of seconds for a single dip, Elixir included.
    /// </summary>
    private const double PhantomHealRecastGuardSeconds = 1.5;

    /// <summary>Party members counted as hurt before an AoE cure is preferred to a single target.</summary>
    private const int PhantomHealAoECount = 2;

    /// <summary>
    ///     Animation-lock allowance for instant cures. The queue window (0.3s) is not a weave
    ///     window; a 0.38s lock was observed refusing an otherwise valid instant self-heal.
    /// </summary>
    private const double PhantomHealWeaveWindow = 0.6;


    /// <summary>
    ///     True when the action being cast is one the rotation itself would have fired - i.e.
    ///     something aimed at an enemy. Anything else is a Teleport, a Return, a raise, a Limit
    ///     Break or a deliberate manual cast, and clipping it to top up HP is never a good trade.
    ///     Unknown ids are treated as protected.
    /// </summary>
    private static bool IsOwnDamageCast(uint castActionId) =>
        castActionId != 0 &&
        ActionSheet.TryGetValue(castActionId, out var sheet) &&
        sheet.CanTargetHostile;

    /// <summary>Whether the caster may usefully be healed at all.</summary>
    private static bool SelfHealable() =>
        Player.Available && Player.Object is IBattleChara me &&
        !me.StatusList.Any(st => StatusCache.DoNotHealStatuses.Contains(st.StatusId));

    /// <summary>
    ///     Emergency phantom healing, scheduled ahead of the damage rotation.
    ///     <para/>
    ///     It considers EVERY usable cure against EVERY eligible target rather than the first
    ///     match, and it HOLDS the GCD when a cure is warranted but blocked purely on recast, so
    ///     the damage rotation cannot queue over the window the cure needs. Without the hold the
    ///     heal wins that race only by luck.
    ///     <para/>
    ///     Guards, each for a failure that actually occurred or was found by audit: the hold is
    ///     never taken for a cast-time cure while moving, self-releases after
    ///     <see cref="PhantomHealHoldSeconds"/> and then cannot be re-taken for
    ///     <see cref="PhantomHealHoldCooldownSeconds"/> (otherwise the release is a no-op and the
    ///     rotation just stutters); a cure is not issued within
    ///     <see cref="PhantomHealRecastGuardSeconds"/> of the last one, because HP has not
    ///     updated yet and a second and third cure would burn for the same dip; and a cast in
    ///     progress is only ever clipped when it is our own damage.
    /// </summary>
    private static unsafe bool TryEmergencyPhantomHeal()
    {
        if (!cfg.Enabled) return BailPhantomHeal("autorotation disabled");
        if (!Player.Available) return BailPhantomHeal("player unavailable");
        if (Player.Object.IsDead) return BailPhantomHeal("player dead");
        if (Player.Mounted) return BailPhantomHeal("mounted");
        if (Paused) return BailPhantomHeal("paused");

        if (IsOccupied())
            return BailPhantomHeal("IsOccupied");

        if (PlayerHasActionPenalty(true))
            return BailPhantomHeal("action penalty (Pyretic etc)");

        // Only ever clip our own damage. Teleport and Return are 5s casts, a raise is worth more
        // than a top-up, and a manual cast is the player's decision.
        if (Player.Object is IBattleChara { IsCasting: true } casting &&
            !IsOwnDamageCast(casting.CastActionId))
            return BailPhantomHeal($"casting a non-damage action ({casting.CastActionId.ActionName()})");

        // Let the previous cure land before considering another.
        if ((DateTime.Now - _phantomHealLastFired).TotalSeconds < PhantomHealRecastGuardSeconds)
            return BailPhantomHeal("recast guard - a cure went out less than " +
                                   $"{PhantomHealRecastGuardSeconds}s ago");

        // Keep holding between throttle ticks, or the rotation slips through the gap.
        if (!EzThrottler.Throttle("AutorotPhantomHeal", cfg.Throttler))
            return _phantomHealHoldSince is not null;

        var options = OccultCrescent.EnumerateHealOptions().ToList();
        if (options.Count == 0)
            return BailPhantomHeal("no cure is enabled, slotted AND off cooldown right now", dumpGates: true);

        var self = Player.Object;
        double selfHp = PlayerHealthPercentageHp();
        bool selfOk = SelfHealable();

        bool warranted = false;

        // 1. Free oGCD self-heals first - a weave slot, not a GCD.
        if (selfOk)
        {
            foreach (var o in options)
            {
                if (!o.IsWeave || o.Scope != OccultCrescent.PhantomHealScope.SelfOnly) continue;
                if (selfHp > o.Threshold) continue;
                if (TryFirePhantomHeal(o.Action, self, ref warranted)) return ReleaseHold();
            }
        }

        // 2. Party-wide AoE once enough people are hurt AND actually inside its radius. Counting
        //    bodies rather than reading the party AVERAGE is the point - three hurt out of eight
        //    barely moves an average - but counting people across the zone would waste the
        //    cooldown just as surely.
        foreach (var o in options)
        {
            if (o.Scope != OccultCrescent.PhantomHealScope.PartyWide) continue;
            if (CountHurtInRange(o.Action, o.Threshold, selfOk && selfHp <= o.Threshold) < PhantomHealAoECount) continue;
            if (TryFirePhantomHeal(o.Action, self, ref warranted)) return ReleaseHold();
        }

        // 3. Targeted cures on whoever is worst off, caster included.
        foreach (var o in options)
        {
            if (o.Scope != OccultCrescent.PhantomHealScope.AnyAlly) continue;
            var worst = WorstHurtBelow(o.Action, o.Threshold, selfHp, selfOk);
            if (worst is null) continue;
            if (TryFirePhantomHeal(o.Action, worst, ref warranted)) return ReleaseHold();
        }

        // 4. Remaining self-only cures on the GCD.
        if (selfOk)
        {
            foreach (var o in options)
            {
                if (o.IsWeave || o.Scope != OccultCrescent.PhantomHealScope.SelfOnly) continue;
                if (selfHp > o.Threshold) continue;
                if (TryFirePhantomHeal(o.Action, self, ref warranted)) return ReleaseHold();
            }
        }

        LogAllyHealDiag(options, selfHp, warranted);

        if (!warranted || NotInCombat || DateTime.Now < _phantomHealHoldBlockedUntil)
        {
            _phantomHealHoldSince = null;
            return false;
        }

        // Warranted but blocked purely on engine timing: hold the slot.
        _phantomHealHoldSince ??= DateTime.Now;
        if ((DateTime.Now - _phantomHealHoldSince.Value).TotalSeconds > PhantomHealHoldSeconds)
        {
            _phantomHealHoldSince = null;
            _phantomHealHoldBlockedUntil = DateTime.Now.AddSeconds(PhantomHealHoldCooldownSeconds);
            return false;
        }

        var holdAm = ActionManager.Instance();
        if (holdAm->QueuedActionId != 0)
        {
            holdAm->QueuedActionId = 0;
            holdAm->QueuedTargetId = 0;
        }

        return true;
    }

    private static DateTime _allyDiagLast = DateTime.MinValue;
    private static DateTime _bailDiagLast = DateTime.MinValue;

    /// <summary>
    ///     Clears the hold and returns false, reporting WHY when there is a hurt party member who
    ///     went unhealed. The ally diagnostic sits after the four selection passes, so every
    ///     early return above it was previously invisible - which is exactly where the misses
    ///     turned out to be hiding.
    /// </summary>
    private static bool BailPhantomHeal(string reason, bool dumpGates = false)
    {
        _phantomHealHoldSince = null;

        // Report whenever ANYONE needs healing - the caster included. The previous version only
        // considered other party members, which is exactly backwards when the person going
        // unhealed is the player.
        if ((DateTime.Now - _bailDiagLast).TotalSeconds >= 5 && SomeoneNeedsHealing())
        {
            _bailDiagLast = DateTime.Now;
            Svc.Log.Debug($"[AllyHealDiag] BAILED before selection: {reason} | selfHp={PlayerHealthPercentageHp():F0}%");

            if (dumpGates)
                foreach (var row in OccultCrescent.DescribeHealGates())
                    Svc.Log.Debug($"[AllyHealDiag] {row}");
        }

        return false;
    }

    /// <summary>Whether the caster or any party member is meaningfully hurt.</summary>
    private static bool SomeoneNeedsHealing() =>
        (Player.Available &&
         (PlayerHealthPercentageHp() <= 85 || NeedsDoomTopUp(Player.Object)))
        || AnyHurtPartyMember();

    /// <summary>Whether any party member other than the caster is meaningfully hurt.</summary>
    private static bool AnyHurtPartyMember()
    {
        foreach (var m in GetPartyMembers())
        {
            var c = m.BattleChara;
            if (c is null || c.IsDead) continue;
            if (Player.Available && c.GameObjectId == Player.Object.GameObjectId) continue;
            if (GetTargetHPPercent(c) <= 85 || NeedsDoomTopUp(c)) return true;
        }

        return false;
    }


    /// <summary>
    ///     Explains, once every few seconds, why a hurt party member was not healed. Only speaks
    ///     when there is actually somebody to heal and nothing fired, and it names the specific
    ///     filter that rejected each candidate rather than leaving it to be guessed.
    /// </summary>
    private static unsafe void LogAllyHealDiag(List<OccultCrescent.PhantomHealOption> options, double selfHp, bool warranted)
    {
        if ((DateTime.Now - _allyDiagLast).TotalSeconds < 5) return;

        var allyOpts = options.Where(o => o.Scope == OccultCrescent.PhantomHealScope.AnyAlly).ToList();
        double maxThreshold = allyOpts.Count > 0 ? allyOpts.Max(o => o.Threshold) : 0;

        var hurt = new List<IBattleChara>();
        foreach (var m in GetPartyMembers())
        {
            var c = m.BattleChara;
            if (c is null || c.IsDead) continue;
            if (Player.Available && c.GameObjectId == Player.Object.GameObjectId) continue;
            if (GetTargetHPPercent(c) <= 85) hurt.Add(c);
        }

        if (hurt.Count == 0) return;

        _allyDiagLast = DateTime.Now;

        string cures = allyOpts.Count == 0
            ? "NONE (no ally-castable cure slotted/ready)"
            : string.Join(", ", allyOpts.Select(o => $"{o.Action.ActionName()}<={o.Threshold}"));

        Svc.Log.Debug($"[AllyHealDiag] allyCures={cures} | totalOptions={options.Count} | selfHp={selfHp:F0} " +
            $"| warranted={warranted} | holdActive={_phantomHealHoldSince is not null} " +
            $"| holdBlocked={DateTime.Now < _phantomHealHoldBlockedUntil} " +
            $"| remainingGCD={RemainingGCD:F2} animLock={AnimationLock:F2} timeMoving={TimeMoving.TotalMilliseconds:F0}ms " +
            $"| sinceLastCure={(_phantomHealLastFired == DateTime.MinValue ? "never" : $"{(DateTime.Now - _phantomHealLastFired).TotalSeconds:F1}s")}");

        uint probe = allyOpts.Count > 0 ? allyOpts[0].Action : 0;

        foreach (var c in hurt)
        {
            string verdict;
            double hp = GetTargetHPPercent(c);

            if (probe == 0)
                verdict = "no ally cure available";
            else if (!c.IsTargetable)
                verdict = "not targetable";
            else if (c.StatusList.Any(st => StatusCache.DoNotHealStatuses.Contains(st.StatusId)))
                verdict = "carries a do-not-heal status";
            else if (hp > maxThreshold)
                verdict = $"above threshold ({maxThreshold})";
            else if (!ActionManager.CanUseActionOnTarget(probe, c.GameObject()))
                verdict = "CanUseActionOnTarget = false";
            else
            {
                uint code = ActionManager.GetActionInRangeOrLoS(probe, Player.GameObject, c.GameObject());
                verdict = code is 0 or 565
                    ? "ELIGIBLE - rejected downstream, see timing on the line above"
                    : $"out of range / no line of sight (code {code})";
            }

            Svc.Log.Debug($"[AllyHealDiag]   {c.Name} hp={hp:F0}% dist={GetTargetDistance(c):F1}y -> {verdict}");
        }
    }

    private static bool ReleaseHold()
    {
        _phantomHealHoldSince = null;
        _phantomHealLastFired = DateTime.Now;
        return true;
    }

    /// <summary>
    ///     Units at or below <paramref name="threshold"/> that an AoE cure centred on the caster
    ///     would actually reach. Range is checked against the action itself, so a party scattered
    ///     across the zone cannot trigger it.
    /// </summary>
    private static unsafe int CountHurtInRange(uint action, double threshold, bool selfCounts)
    {
        // Party-wide cures are AoEs centred on the caster, so the radius that matters is the
        // action's EFFECT range, not its targeting range - the latter is 0 for a self-centred
        // AoE and would exclude the entire party. A zero radius is treated as unknown and left
        // unfiltered rather than silently excluding everyone.
        float radius = GetActionEffectRange(action);

        int n = selfCounts ? 1 : 0;

        foreach (var member in GetPartyMembers())
        {
            var chara = member.BattleChara;
            if (chara is null || chara.IsDead || !chara.IsTargetable) continue;
            if (Player.Available && chara.GameObjectId == Player.Object.GameObjectId) continue;
            if (chara.StatusList.Any(st => StatusCache.DoNotHealStatuses.Contains(st.StatusId))) continue;

            double hp = GetTargetHPPercent(chara);
            if (hp > threshold) continue;
            if (radius > 0 && GetTargetDistance(chara) > radius) continue;
            if (!IsInLineOfSight(chara)) continue;

            n++;
        }

        return n;
    }

    /// <summary>
    ///     Lowest-HP unit at or below <paramref name="threshold"/> that <paramref name="action"/>
    ///     can be cast on right now - caster included. Excludes the dead, the untargetable,
    ///     anyone carrying a do-not-heal status, and anyone out of range or line of sight.
    /// </summary>
    private static unsafe IGameObject? WorstHurtBelow(uint action, double threshold, double selfHp, bool selfOk)
    {
        IGameObject? best = null;
        double bestHp = double.MaxValue;

        if (selfOk && selfHp <= threshold)
        {
            best = Player.Object;
            bestHp = selfHp;
        }

        foreach (var member in GetPartyMembers())
        {
            var chara = member.BattleChara;
            if (chara is null || chara.IsDead || !chara.IsTargetable) continue;
            if (Player.Available && chara.GameObjectId == Player.Object.GameObjectId) continue;
            if (chara.StatusList.Any(st => StatusCache.DoNotHealStatuses.Contains(st.StatusId))) continue;

            double hp = GetTargetHPPercent(chara);
            if (hp > threshold || hp >= bestHp) continue;
            if (!ActionManager.CanUseActionOnTarget(action, chara.GameObject())) continue;
            if (ActionManager.GetActionInRangeOrLoS(action, Player.GameObject, chara.GameObject()) is not (0 or 565)) continue;

            best = chara;
            bestHp = hp;
        }

        return best;
    }

    /// <summary>
    ///     Attempts one cure on one target. Returns true only when the cast was actually issued.
    ///     <paramref name="warranted"/> is set when the cure is usable in principle and the only
    ///     obstacle is engine timing - the signal to hold the GCD rather than hand it back.
    /// </summary>
    private static unsafe bool TryFirePhantomHeal(uint act, IGameObject target, ref bool warranted)
    {
        var attackType = act.ActionAttackType();

        if (attackType is ActionAttackType.Spell && HasStatusEffect(All.Debuffs.Silence))
            return false;
        if (attackType is ActionAttackType.Ability && HasAmnesia)
            return false;

        if (!ActionManager.CanUseActionOnTarget(act, target.Struct()))
            return false;

        var castTime = ActionManager.GetAdjustedCastTime(ActionType.Action, act);
        bool blockedByMovement = castTime > 0 && TimeMoving.TotalMilliseconds > 0;

        // The cure is usable on this target; only engine timing stands in the way. Movement
        // counts as timing, deliberately. Previously movement suppressed `warranted`, so no hold
        // was taken - and the instant the player stood still the damage rotation claimed the GCD
        // before the cure could. Observed 2026-08-02: an eligible party member 14y away, GCD
        // fully up, refused solely because the player had been moving for 214ms. Holding through
        // movement costs the damage instants that would otherwise fire while kiting, which is
        // the right trade for a heal, and the hold is still capped and rate-limited.
        warranted = true;

        // Cooldown is a timing block like any other, and for a GCD cure it is THE timing block:
        // the global cooldown leaves it unready for most of every GCD. Checking it before
        // registering intent is what stopped the hold from ever engaging.
        if (!ActionReady(act))
            return false;

        if (attackType is ActionAttackType.Ability)
        {
            // A weave window is roughly 0.6s, not the queue window. At QueueWindow (0.3) an
            // animation lock of 0.38 was enough to refuse an instant self-heal outright.
            if (AnimationLock > PhantomHealWeaveWindow) return false;
        }
        else if (RemainingGCD > cfg.QueueWindow)
        {
            return false;
        }

        // A cast cannot begin while moving - attempting it would only fail - but we have already
        // registered the intent above, so the hold keeps the slot until the player stops.
        if (blockedByMovement)
            return false;

        var am = ActionManager.Instance();

        // Displace a queued damage action, otherwise the queue consumes this window. In combat
        // only: out of combat whatever is queued is the player's own doing.
        if (!NotInCombat && am->QueuedActionId != 0 && am->QueuedActionId != act)
        {
            am->QueuedActionId = 0;
            am->QueuedTargetId = 0;
        }

        return am->UseAction(ActionType.Action, act, target.GameObjectId);
    }

    private static bool ShouldSkipAutorotation()
    {
        // Gate autorotation while the player has Pyretic / Acceleration Bomb / similar.
        // PlayerHasActionPenalty (Status.cs) is Wrath dynamic detection: icon-based
        // Pyretic scan + Acceleration Bomb expiry timing + encounter-specific IDs.
        // Fork (1.0.4.297): both freezes here used to suppress the rotation silently;
        // they now name themselves in the log (FZ| lines) so a dead run is diagnosable.
        if (PlayerHasActionPenalty(true))
        {
            ReportFreeze("Penalty", true);
            return true;
        }
        ReportFreeze("Penalty", false);

        // Enemy damage-reflect / spikes (e.g. Eureka Gelid Charge -> Ice Spikes,
        // Static Charge -> Shock Spikes, and the elemental Counter stances). Scans
        // nearby hostiles and stops + targets self until it clears on every mob.
        // Gated behind the same "Un-target and stop actions for Pyretics" toggle.
        if (cfg.DPSSettings.UnTargetAndDisableForPenalty && EnemyHasReflectPenalty())
        {
            ReportFreeze("Reflect", true);
            return true;
        }
        ReportFreeze("Reflect", false);

        return !cfg.Enabled
               || !Player.Available
               || Player.Object.IsDead
               || IsOccupied()
               || Player.Mounted
               || !EzThrottler.Throttle("Autorot", cfg.Throttler)
               || (ActionManager.Instance()->QueuedActionId > 0)
               || Player.Object.HasRaiseInvincibility
               || Paused;
    }

    /// <summary>
    ///     Scans nearby hostile enemies (the same selection the rotation targets) for a
    ///     damage-reflect / counter / "spikes" status that punishes attackers - often a
    ///     one-shot in Eureka (Gelid Charge -> Ice Spikes, Static Charge -> Shock Spikes).
    ///     While any such mob is present, targets self and cancels casts; autorotation
    ///     resumes once no mob has the status. See StatusCache.PausingStatuses.EnemyReflects.
    /// </summary>
    private static bool EnemyHasReflectPenalty()
    {
        // Fork (1.0.4.282): the Crucible's own counter-stance spikes that the dispel lane removes in
        // one cast (Blaze Spikes 5465, Ice Spikes 2528 - both dispel rows) are not stops while Crucible
        // targeting is active: the by-name reflect set catches them, and the stop then froze the whole
        // rotation (target the player, skip every press) for each stance's full 12 s - so the dispel that
        // removes the stance could never fire, and neither could anything else (six dark windows with
        // zero presses, 2026-10-04 20:17-20:22, where the unstopped evenings removed the same stance in
        // under a second). The stance hold already keeps the attacks off the carrier.
        var crucible = Combos.PvE.BST.CrucibleTargetingActive;

        List<IBattleChara>? reflectCarriers = null;
        var candidateCount = 0;
        // Fork (1.0.4.315): the detector counts the RAW priority pack (BaseSelectionUnfiltered).
        // Counting the picker's filtered view instead - the 1.0.4.314 defect the risk review
        // returned - let this tick's armed skip remove the carriers from the detector's own
        // next-tick input: tick N armed, tick N+1 counted 0 and disarmed, and the same tick's
        // picker saw the spiked carrier again (press/stop oscillation). Harness Group 7 pins this.
        foreach (var x in DPSTargeting.BaseSelectionUnfiltered)
        {
            candidateCount++;
            if (EnemyReflectStop.StopsRotation(
                    x.SafeStatusList?.Select(s => s.StatusId),
                    StatusCache.PausingStatuses.EnemyReflects,
                    Combos.PvE.BST.CrucibleDispellableStances,
                    crucible))
                (reflectCarriers ??= []).Add(x);
        }

        // Fork (1.0.4.314): the FATE-grind reflect skip. While an external controller (Lazy Fate
        // Automation) drives the rotation with FATE priority inside an overworld FATE, spikes on
        // PART of the pack must not freeze the whole rotation: the 2026-10-20 grind stall was seven
        // 20-26 s frozen=1 windows back to back (~85% of 163 s, zero presses) because one spiked
        // trash mob kept the stop armed while attackable non-carriers stood in the same pack. When
        // the decision core says skip, the carriers go to ReflectSkip for the rest of the tick,
        // BaseSelection hands the picker the rest of the pack, and no self-target/cancel fires.
        // The full stop keeps everything it ever covered: manual play, foray territories (the
        // Eureka spikes kill), and a pack that reflects as a whole.
        var skipContext = new EnemyReflectStop.FateGrindSkipContext(
            cfg.ExternalRotationDriver is not null,
            cfg.DPSSettings.FATEPriority,
            InFATE(),
            IsForayTerritory(CurrentTerritoryIntendedUse));
        if (EnemyReflectStop.FateGrindSkipsCarriers(reflectCarriers?.Count ?? 0, candidateCount, skipContext))
        {
            ReflectSkipArm(reflectCarriers!);
            return false;
        }
        ReflectSkipDisarm();

        if (reflectCarriers is null)
            return false;

        // Stop and target self, mirroring the Pyretic handling but for enemy reflects.
        // Fork (1.0.4.277): the side effects are combat-only now. This scan runs from
        // ShouldSkipAutorotation() on every tick, including out of combat, where the
        // self-select was the "I keep getting selected as the target for no reason"
        // symptom (2026-10-04) and CancelCast would kill an out-of-combat
        // Teleport/Return cast. The penalty verdict is unchanged; out of combat the
        // hostile-only presses a reflect punishes are already gated (OutOfCombatGate).
        if (Player.Available && OutOfCombatGate.MayWriteTarget(!NotInCombat))
            Svc.Targets.Target = Player.Object;
        OverrideTarget = null;
        if (OutOfCombatGate.MayWriteTarget(!NotInCombat))
            UIState.Instance()->Hotbar.CancelCast();
        return true;
    }

    // Fork (1.0.4.314): the FATE-grind reflect skip's per-tick verdict, decided once in
    // EnemyHasReflectPenalty() (which runs at the top of every auto-rotation tick, before any
    // targeting) and consumed by DPSTargeting.BaseSelection for the rest of the tick. Not a
    // stored target list: the ids are matched against live game objects on every consume.
    private static bool _reflectSkipActive;
    private static readonly HashSet<ulong> ReflectSkipIds = [];

    /// <summary>Whether this tick's FATE-grind reflect skip is armed (see EnemyHasReflectPenalty).</summary>
    private static bool ReflectSkipActive => _reflectSkipActive;

    private static void ReflectSkipArm(List<IBattleChara> carriers)
    {
        ReflectSkipIds.Clear();
        foreach (var carrier in carriers)
            ReflectSkipIds.Add(carrier.GameObjectId);
        _reflectSkipActive = true;
    }

    private static void ReflectSkipDisarm()
    {
        if (!_reflectSkipActive)
            return;
        _reflectSkipActive = false;
        ReflectSkipIds.Clear();
    }

    /// <summary>Whether <paramref name="gameObjectId"/> is a reflect carrier this tick's skip set holds.</summary>
    internal static bool ReflectSkipContains(ulong gameObjectId) =>
        _reflectSkipActive && ReflectSkipIds.Contains(gameObjectId);

    /// <summary>
    ///     Fork (1.0.4.314): foray TerritoryIntendedUse values - Eureka 41, Diadem 47, Bozja 48,
    ///     Cosmic Exploration 60, Occult Crescent 61 (LazyFateAutomation FateZoneLogic, the sheet-
    ///     derived classification). The spikes there can be lethal (Eureka's Gelid/Static Charge),
    ///     so the full enemy-reflect stop always applies in a foray; only overworld FATE zones
    ///     take the skip.
    /// </summary>
    private static bool IsForayTerritory(uint intendedUse) =>
        intendedUse is 41 or 47 or 48 or 60 or 61;

    internal static void Run()
    {
        cfg ??= new AutoRotationConfigIPCWrapper(Service.Configuration.RotationConfig);

        // Fork (1.0.4.291): one INFO line per external-control engage/disengage.
        LogExternalControlState();

        if (!cfg.Enabled)
            OverrideTarget = null;

        // Emergency phantom healing is scheduled BEFORE the damage rotation, and before
        // ShouldSkipAutorotation(), because that method aborts the whole tick whenever an
        // action is queued. See TryEmergencyPhantomHeal().
        if (TryEmergencyPhantomHeal())
            return;

        // Early exit for all conditions that should prevent autorotation
        if (ShouldSkipAutorotation())
            return;

        uint _ = 0;

        // Pre-emptive HoT/Shield for healers
        if (cfg.HealerSettings.PreEmptiveHoT && Player.Job is Job.CNJ or Job.WHM or Job.AST)
            PreEmptiveHot();

        if (cfg.HealerSettings.PreEmptiveHoT && Player.Job is Job.SGE or Job.SCH)
            PreEmptiveShield();

        // Bypass buffs logic
        if (cfg.BypassBuffs && NotInCombat)
        {
            if (ProcessAutoActions(ref _, false, true))
                return;
        }

        // Only run in combat if required. Fork (1.0.4.291): not while another plugin
        // actively controls the rotation and the user allows the override - that is
        // the whole point of the setting.
        if (cfg.InCombatOnly && NotInCombat && !CombatBypass && !ExternalControlActive)
            return;

        // Check for Pyretic / Reasons to stop
        if (cfg.DPSSettings.UnTargetAndDisableForPenalty && PlayerHasActionPenalty(true))
            return;

        // Healer logic
        bool isHealer = Player.Object?.Role is CombatRole.Healer ||
                        (Player.Job is Job.BLU && BLU.HasHealerMimicry);

        // SGE raidwide AoE shield - HARD intention-lock (testing 2026-06-27): once we cast Eukrasia
        // for the shield, do ONLY Eukrasian Prognosis (nothing else casts) until it is out.
        if (isHealer && HealerRaidwideShieldLock())
            return;

        if (cfg.HealerSettings.HandleRaidwides)
        {
            if (isHealer && GroupDamageIncoming(out var multi))
            {
                AutorotRaidwiding = true;
                HandleRaidwide(multi);
            }
            else
            {
                if (AutorotRaidwides > 0)
                {
                    Svc.Log.Debug($"Used {AutorotRaidwides} raidwides {string.Join(", ", BlacklistedRaidwides.Select(x => x.ActionName()))}");
                    BlacklistedRaidwides.Clear();
                }
                AutorotRaidwides = 0;
                AutorotRaidwiding = false;
                // The 15s mit gate is intentionally NOT reset here ÃƒÆ’Ã†â€™Ãƒâ€ Ã¢â‚¬â„¢ÃƒÆ’Ã¢â‚¬Å¡Ãƒâ€šÃ‚Â¢ÃƒÆ’Ã†â€™Ãƒâ€šÃ‚Â¢ÃƒÆ’Ã‚Â¢ÃƒÂ¢Ã¢â‚¬Å¡Ã‚Â¬Ãƒâ€¦Ã‚Â¡ÃƒÆ’Ã¢â‚¬Å¡Ãƒâ€šÃ‚Â¬ÃƒÆ’Ã†â€™Ãƒâ€šÃ‚Â¢ÃƒÆ’Ã‚Â¢ÃƒÂ¢Ã¢â€šÂ¬Ã…Â¡Ãƒâ€šÃ‚Â¬ÃƒÆ’Ã¢â‚¬Å¡Ãƒâ€šÃ‚Â it should carry
                // across the gap between raidwides within the same pull. It is reset
                // out-of-combat by the parent gate (cfg.InCombatOnly) and harmlessly
                // self-resolves after 15s of no raidwides.
            }
        }

        if (cfg.HealerSettings.HandleTankbusters)
        {
            if (isHealer && TryGetTankBusterTarget(out var tbtarget, cfg.HealerSettings.TankbustersBeyondParty))
            {
                HandleTankbuster(tbtarget.SafeGameObjectId);
            }
            else
                TankbusterHandled = false;
        }

        var healTarget = isHealer ? AutoRotationHelper.GetSingleTarget(cfg.HealerRotationMode) : null;

        bool aoeheal = isHealer
                       && HealerTargeting.CanAoEHeal()
                       && _autoActions.Any(x => x.Key.Attributes().AutoAction?.IsHeal == true && x.Key.Attributes().AutoAction?.IsAoE == true);

        bool needsHeal = ((healTarget != null
                           && _autoActions.Any(x => x.Key.Attributes().AutoAction?.IsHeal == true && x.Key.Attributes().AutoAction?.IsAoE != true))
                          || aoeheal)
                         && isHealer;

        if (needsHeal && TimeToHeal is null)
            TimeToHeal = DateTime.Now;
        else if (!needsHeal)
            TimeToHeal = null;

        // Check if any healing action is ready
        bool actCheck = _autoActions.Any(x =>
        {
            var attr = x.Key.Attributes();
            return attr.AutoAction?.IsHeal == true && ActionReady(AutoRotationHelper.InvokeCombo(x.Key, attr, ref _));
        });

        bool canHeal = TimeToHeal is not null
                       && (DateTime.Now - TimeToHeal.Value).TotalSeconds >= cfg.HealerSettings.HealDelay
                       && actCheck;

        // Healer cleanse/rez logic
        if (isHealer ||
            (Player.Job is Job.SMN or Job.RDM && cfg.HealerSettings.AutoRezDPSJobs) ||
            OccultCrescent.CanPhantomRaise() ||
            Variant.CanRaise())
        {
            if (ActionManager.Instance()->QueuedActionId == RoleActions.Healer.Esuna ||
                ActionManager.Instance()->QueuedActionId == BLU.Exuviation)
                ActionManager.Instance()->QueuedActionId = 0;

            if ((!needsHeal || GetPartyMembers().Any(x => x.BattleChara.HasCleansableDoom)) && WrathOpener.CurrentOpener?.CurrentState is not
                OpenerState.InOpener)
            {
                if (cfg.HealerSettings.AutoCleanse && isHealer)
                    CleanseParty();

                // RezParty() reports whether it actually fired something this tick. When it
                // did, end the tick - otherwise Run() falls straight through to
                // ProcessAutoActions below and the damage rotation spends the Swiftcast we
                // just used for the raise on an instant Glare. Swiftcast never queues, so the
                // QueuedActionId guard in ShouldSkipAutorotation() cannot catch it.
                //
                // It returns true ONLY on the line after a real UseAction - never for a state
                // like "mid-cast" or "the buff is up". v1.0.4.126 did the latter and stalled
                // the whole rotation; see CHANGELOG. (testing 2026-08-03)
                if (cfg.HealerSettings.AutoRez && RezParty())
                    return;
            }
        }

        // SGE Kardia logic
        if (Player.Job is Job.SGE && cfg.HealerSettings.ManageKardia)
            UpdateKardiaTarget();

        // SGE tank-shield upkeep: keep Eukrasian Diagnosis on a heavily-targeted tank and
        // spend capped Addersting via Toxikon so the upkeep doesn't waste the gauge.
        if (Player.Job is Job.SGE)
            UpdateSgeTankShield();

        // WHM Divine Caress logic
        if (Player.Job is Job.WHM && HasStatusEffect(WHM.Buffs.DivineGrace) && AbleToCast(WHM.DivineCaress) && !(Player.Object?.IsCasting() is true))
        {
            WouldLikeToGroundTarget = ActionSheet[WHM.DivineCaress].TargetArea;
            ActionManager.Instance()->UseAction(ActionType.Action, WHM.DivineCaress);
            WouldLikeToGroundTarget = false;
        }

        // Reset locks if no action for 3 seconds
        if (TimeSinceLastAction.TotalSeconds >= 3)
        {
            LockedAoE = false;
            LockedST = false;
        }

        ProcessAutoActions(ref _, canHeal, false);
    }

    public static IEnumerable<uint> TankbusterActions =
    [
        WHM.Aquaveil,
        WHM.DivineBenison,
        SCH.Protraction,
        SCH.Adloquium,
        SCH.Manifestation,
        AST.Spire,
        AST.Bole,
        AST.CelestialIntersection,
        AST.Exaltation,
        SGE.Taurochole,
        SGE.Eukrasia,
        SGE.EukrasianDiagnosis,
    ];

    private static void HandleTankbuster(ulong? safeGameObjectId)
    {
        if (safeGameObjectId == null)
            return;

        foreach (var spell in TankbusterActions)
        {
            if (TankbusterHandled)
                return;

            if (AbleToCast(spell, safeGameObjectId))
            {
                var act = spell;
                if (act == AST.Bole) act = AST.Play2;
                if (act == AST.Spire) act = AST.Play3;
                WouldLikeToGroundTarget = ActionSheet.TryGetValue(act, out var s) && s.TargetArea;
                ActionManager.Instance()->UseAction(ActionType.Action, act is SGE.Eukrasia ? act.Retarget(SimpleTarget.Self) : act.Retarget(safeGameObjectId.GetObject()), safeGameObjectId!.Value);
                WouldLikeToGroundTarget = false;
                if (act != SGE.Eukrasia)
                    TankbusterHandled = true;
                return;
            }
        }
    }

    private static bool AbleToCast(uint spell, ulong? safeGameObjectId = null)
    {
        return ActionReady(spell) && (safeGameObjectId != null ? !JustUsedOn(spell, safeGameObjectId.GetObject(), 5) : !JustUsed(spell, 10)) && LocalPlayer.CastActionId != spell && (!IsMoving(true) || ActionManager.GetAdjustedCastTime(ActionType.Action, spell) == 0);
    }

    // Built on first use, not at type initialisation: the Retarget calls need the
    // plugin's ActionRetargeting registry, which does not exist yet while the
    // plugin constructor is still running. When an in-place update loaded the
    // plugin with a character logged in, the static initialiser ran too early,
    // threw, and the cached TypeInitializationException killed every
    // AutoRotationController.Run() until the game was restarted.
    private static IEnumerable<(uint Action, bool MultiHitOnly)>? _raidwideActions;
    public static IEnumerable<(uint Action, bool MultiHitOnly)> RaidwideActions => _raidwideActions ??=
    [
        (WHM.LiturgyOfTheBell.Retarget(SimpleTarget.Self), true),
        (WHM.PlenaryIndulgence, false),
        (WHM.Temperance, false),
        (WHM.DivineCaress, false),
        (WHM.Asylum.Retarget(SimpleTarget.Self), false),
        (WHM.Medica2, false),
        (WHM.Medica3, false),
        (SCH.Expedient, false),
        (SCH.Seraphism, false),
        (SCH.Succor, false),
        (SCH.Accession, false),
        (SCH.Concitation, false),
        (AST.CollectiveUnconscious, false),
        (AST.SunSign, false),
        (AST.CelestialOpposition, false),
        (AST.AspectedHelios, false),
        (AST.HeliosConjuction, false),
        (SGE.Panhaima, true),
        (SGE.Kerachole, false),
        (SGE.Physis, false),
        (SGE.Physis2, false),
        (SGE.Holos, false),
        (SGE.Eukrasia, false),
        (SGE.EukrasianPrognosis, false),
        (SGE.EukrasianPrognosis2, false),
    ];

    public static List<uint> BlacklistedRaidwides = [];

    /// <summary>SGE/SCH still owe the party their AoE shield this raidwide: preset on,
    /// shield not on its short cooldown, and the party is not already shielded. While this
    /// is true we hold mitigation back so the shield always lands FIRST.</summary>
    /// <summary>SGE/SCH still owe the party an AoE shield this raidwide (not on its short
    /// cooldown, party not already shielded). Auto-rotation owns the shield directly here -
    /// preset-INDEPENDENT, exactly like the mit list - so it fires as reliably as the
    /// mitigations instead of depending on the per-job combo path. (testing 2026-06-27)</summary>
    private static bool RaidwideShieldPending()
    {
        if (RaidwideShieldOnCooldown)
            return false;
        return Player.Job switch
        {
            Job.SGE => IsEnabled(Preset.SGE_Raidwide_EPrognosis) && ActionLearned(SGE.Eukrasia) &&
                       GetPartyBuffPercent(SGE.Buffs.EukrasianPrognosis) <= 50,
            Job.SCH => IsEnabled(Preset.SCH_Raidwide_Succor) && ActionLearned(SCH.Succor) &&
                       GetPartyBuffPercent(SCH.Buffs.Galvanize) <= 50,
            _ => false
        };
    }

    /// <summary>Healer raidwide AoE shield HARD intention-lock. Returns true when Run() must
    /// lock to the shield this tick (and casts the right step). SGE: once Eukrasia is pressed for
    /// the shield, nothing else fires until Eukrasian Prognosis is out. SCH: claim the next GCD for
    /// Succor/Concitation and lock until the shield lands. WHM/AST: timed AoE regen hard casts
    /// on the same commit-latch, started so the HoT lands right as/after the raidwide hits.
    /// (testing 2026-06-27 / 2026-07-01)</summary>
    private static bool HealerRaidwideShieldLock()
    {
        if (!cfg.HealerSettings.HandleRaidwides || Player.Job is not (Job.SGE or Job.SCH or Job.WHM or Job.AST))
        {
            _shieldEukrasiaPending = false;
            return false;
        }

        return Player.Job switch
        {
            Job.SCH => SchRaidwideShieldLock(),
            Job.SGE => SgeRaidwideShieldLock(),
            Job.WHM => WhmRaidwideRegenLock(),
            _ => AstRaidwideRegenLock(),
        };
    }

    /// <summary>SCH shield lock: Succor/Concitation is a single hard cast (no 2-step), so just
    /// claim the next GCD for it and lock until the Galvanize shield is up. (testing 2026-06-27)</summary>
    private static bool SchRaidwideShieldLock()
    {
        // No Galvanize gate (testing 2026-06-27): a Galvanize already on the party - e.g. a lingering
        // Adloquium shield on the tank - must NOT stop the raidwide Succor from going out.
        // Commit-latch safety: never lock forever if the cast somehow never lands.
        if (_schShieldPending && DateTime.UtcNow > _schShieldExpiry)
        {
            _schShieldPending = false;
        }

        bool wanted = _schShieldPending ||
                      (GroupDamageIncoming() &&
                       IsEnabled(Preset.SCH_Raidwide_Succor) &&
                       ActionLearned(SCH.Succor) &&
                       !RaidwideShieldOnCooldown);
        if (!wanted)
        {
            return false;
        }

        uint shield = OriginalHook(SCH.Succor);   // Succor -> Concitation (96+) / Accession (Seraphism)
        bool castingShield = Player.Object?.IsCasting() is true &&
                             (LocalPlayer.CastActionId == SCH.Succor ||
                              LocalPlayer.CastActionId == SCH.Concitation ||
                              LocalPlayer.CastActionId == SCH.Accession);

        // Succor/Concitation is a ~2s HARD CAST (no instant version - Recitation only removes the
        // cost + crits, it does NOT make it instant). So we mark the shield gate only when the cast
        // COMPLETES - never when it merely starts - then release so a mitigation weaves in.
        // Completion is ONLY the spell registering as just-used: a watched cast that then stopped
        // may have been CANCELLED, and the interrupt cancels the used-action timestamp, so JustUsed
        // stays false and the lock re-claims the GCD to re-cast (2026-10-31: cancelled casts were
        // marked complete and the shield never re-cast).
        if (!castingShield &&
            (JustUsed(SCH.Succor, 1.5f) || JustUsed(SCH.Concitation, 1.5f) || JustUsed(SCH.Accession, 1.5f)))
        {
            _schShieldPending = false;
            MarkRaidwideShieldUsed();
            return false;
        }

        // Currently hard-casting the shield -> HOLD the lock through the WHOLE cast so the rotation
        // never resumes mid-cast and nothing perturbs it. (v1.0.4.66 released the instant it started.)
        if (castingShield)
        {
            _schShieldPending = true;
            return true;
        }

        // Not casting the shield yet -> claim the next GCD for it (queues if a GCD is mid-cast,
        // fires the instant the GCD frees).
        bool cast = ActionManager.Instance()->UseAction(ActionType.Action, shield, Player.Object.GameObjectId);
        if (!_schShieldPending)
        {
            _schShieldPending = true;
            _schShieldExpiry = DateTime.UtcNow.AddSeconds(4);
        }
        return true; // LOCK
    }

    /// <summary>SGE raidwide AoE shield HARD intention-lock (2-step Eukrasia -> Eukrasian
    /// Prognosis). Only reached for SGE via HealerRaidwideShieldLock. (testing 2026-06-27)</summary>
    private static bool SgeRaidwideShieldLock()
    {
        // Safety: never lock forever if the 2-step somehow stalls.
        if (_shieldEukrasiaPending && DateTime.UtcNow > _shieldLockExpiry)
            _shieldEukrasiaPending = false;

        bool wanted = _shieldEukrasiaPending ||
                      (GroupDamageIncoming() &&
                       IsEnabled(Preset.SGE_Raidwide_EPrognosis) &&
                       ActionLearned(SGE.Eukrasia) &&
                       !RaidwideShieldOnCooldown &&
                       GetPartyBuffPercent(SGE.Buffs.EukrasianPrognosis) <= 50);
        if (!wanted)
            return false;

        if (HasStatusEffect(SGE.Buffs.Eukrasia))
        {
            // Eukrasia up -> cast Eukrasian Prognosis (base Prognosis + self target; the game
            // transforms it). Succeeds the moment the GCD is free.
            bool cast = ActionManager.Instance()->UseAction(ActionType.Action, OriginalHook(SGE.Prognosis), Player.Object.GameObjectId);
            if (cast)
            {
                MarkRaidwideShieldUsed();
                _shieldEukrasiaPending = false;
            }
        }
        else if (!_shieldEukrasiaPending)
        {
            // Begin the 2-step: cast Eukrasia, then lock until Prognosis is out.
            if (ActionReady(SGE.Eukrasia) &&
                ActionManager.Instance()->UseAction(ActionType.Action, SGE.Eukrasia))
            {
                _shieldEukrasiaPending = true;
                _shieldLockExpiry = DateTime.UtcNow.AddSeconds(4);
            }
        }
        // else: pending but Eukrasia not applied yet -> hold (lock).

        return true; // LOCK: caller returns; nothing else this tick.
    }

    /// <summary>WHM timed AoE regen lock. Medica II / Medica III is a ~2s HARD cast, aimed to
    /// COMPLETE ~RegenLandDelaySeconds after the raidwide cast bar resolves (damage applies
    /// ~0.6-1.5s after the bar, never at it). ARM-at-detect: the fire time is scheduled as soon
    /// as the bar appears - gates are evaluated with the whole bar of leeway. (v71 sampled the
    /// gates only inside the final castS-minus-delay sliver of the bar, which for short casts
    /// like AST's 1.5s Helios was ~0.3s wide and missed almost every time.) Same commit-latch as
    /// the SCH shield: hold through the whole cast, mark the gate only on COMPLETION.
    /// (testing 2026-07-01)</summary>
    private static bool WhmRaidwideRegenLock()
    {
        // Commit-latch safety: never lock forever if the cast somehow never lands.
        bool whmLatchExpiredThisTick = _whmRegenPending && DateTime.UtcNow > _whmRegenExpiry;
        if (whmLatchExpiredThisTick)
        {
            _whmRegenPending = false;
        }

        uint regen = OriginalHook(WHM.Medica2);   // Medica II -> Medica III (85+)
        ushort hot = ActionLearned(WHM.Medica3) ? WHM.Buffs.Medica3 : WHM.Buffs.Medica2;
        float castS = ActionManager.GetAdjustedCastTime(ActionType.Action, regen) / 1000f;
        float? rem = RaidwideTimeRemaining();
        bool gates = IsEnabled(Preset.WHM_Raidwide_Medica) &&
                     ActionLearned(WHM.Medica2) &&
                     !RaidwideShieldOnCooldown &&
                     !TimedRegenGate.LiveFromCast &&
                     GetPartyBuffPercent(hot) <= 50;

        // ARM: raidwide bar is up and the gates pass -> schedule the fire time
        // (bar end + land delay - our own cast time), then fire by the clock below.
        if (!_whmRegenPending && !_whmRegenArmed && gates && rem is { } armRem)
        {
            float fireIn = Math.Max(0f, armRem + RegenLandDelaySeconds - castS);
            _whmRegenArmed = true;
            _whmRegenFireAt = DateTime.UtcNow.AddSeconds(fireIn);
            // This lock owns the raidwide's scheduling: the combo's early RaidwideMedica feature
            // and the generic AoE-heal priority list stand down while we hold the bar (2026-10-19
            // report: the same AoE HoT heal went out twice for one raidwide).
            TimedRegenGate.Arm(TimeSpan.FromSeconds(15));
        }

        // Disarm if the bar vanished before the fire time (interrupted / resolved early) or the
        // party picked up the HoT some other way while we waited.
        if (_whmRegenArmed && !_whmRegenPending &&
            ((rem is null && DateTime.UtcNow < _whmRegenFireAt) || GetPartyBuffPercent(hot) > 50))
        {
            _whmRegenArmed = false;
            TimedRegenGate.Disarm();
            return false;
        }

        bool fireNow = _whmRegenArmed && DateTime.UtcNow >= _whmRegenFireAt;
        // VFX/stack-marker detections carry no cast bar to time against - fire immediately.
        bool vfxFire = rem is null && gates && GroupDamageIncoming();
        bool wanted = _whmRegenPending || fireNow || vfxFire;
        if (!wanted)
        {
            return false;
        }

        bool castingRegen = Player.Object?.IsCasting() is true &&
                            (LocalPlayer.CastActionId == WHM.Medica2 ||
                             LocalPlayer.CastActionId == WHM.Medica3);

        // Cast COMPLETE -> mark the gate + release (a mitigation can follow immediately).
        // Completion is ONLY the action registering as just-used: a watched cast that then stopped
        // may have been CANCELLED (2026-10-31: four cancelled Medica II casts were each marked
        // complete, so the raidwide was owned and quiescent for 15 s and none was re-cast).
        if (!castingRegen &&
            (JustUsed(WHM.Medica2, 1.5f) || JustUsed(WHM.Medica3, 1.5f)))
        {
            LogRegenLine("WHM", "complete", regen, _whmRegenPending, _whmRegenArmed,
                whmLatchExpiredThisTick, MsSinceLastUse(WHM.Medica2, WHM.Medica3),
                FireInMs(_whmRegenFireAt), vfxFire, fireNow, TimedRegenGate.LiveFromCast,
                IsMoving(), ref _whmRlLastCompleteLogTick);
            _whmRegenPending = false;
            _whmRegenArmed = false;
            TimedRegenGate.Disarm();
            // The cast went out: its own HoT now owns this raidwide until it would have ended
            // (~15s regen, cast already completed by this point).
            TimedRegenGate.MarkCast(TimeSpan.FromSeconds(15));
            MarkRaidwideShieldUsed();
            return false;
        }

        // Currently hard-casting the regen -> HOLD the lock through the WHOLE cast.
        if (castingRegen)
        {
            _whmRegenPending = true;
            return true;
        }

        // Movement kills a hard cast, committed or not -> stand down this tick but STAY ARMED;
        // it fires the moment movement stops (slightly late beats never). The gate ignores the
        // pending latch on purpose: the old `!_whmRegenPending && IsMoving()` guard was skipped
        // once latched, so a moving player re-queued Medica III every tick until the 4 s expiry
        // (2026-12-01 Mistwake: 10 Medica III starts in ~6 s, 8 cancelled, party at 100%).
        if (!RaidwideRegenPressGate.MayPress(IsMoving(), cfg.OrbwalkerIntegration && OrbwalkerIPC.CanOrbwalk, _whmRegenPending))
            return false;

        // Claim the next GCD for the regen (queues if a GCD is mid-cast).
        LogRegenLine("WHM", "press", regen, _whmRegenPending, _whmRegenArmed,
            whmLatchExpiredThisTick, MsSinceLastUse(WHM.Medica2, WHM.Medica3),
            FireInMs(_whmRegenFireAt), vfxFire, fireNow, TimedRegenGate.LiveFromCast,
            IsMoving(), ref _whmRlLastPressLogTick);
        try
        {
            RegenLockPressing = true;
            ActionManager.Instance()->UseAction(ActionType.Action, regen, Player.Object.GameObjectId);
        }
        finally { RegenLockPressing = false; }
        if (!_whmRegenPending)
        {
            _whmRegenPending = true;
            _whmRegenExpiry = DateTime.UtcNow.AddSeconds(4);
        }
        return true; // LOCK
    }

    /// <summary>AST timed AoE regen lock. Aspected Helios / Helios Conjunction is a ~1.5s HARD
    /// cast; same arm-at-detect + fire-by-clock + commit-latch as WHM. Fires with or without
    /// Neutral Sect (under Neutral Sect it also grants the party shield). (testing 2026-07-01)</summary>
    private static bool AstRaidwideRegenLock()
    {
        // Commit-latch safety: never lock forever if the cast somehow never lands.
        bool astLatchExpiredThisTick = _astRegenPending && DateTime.UtcNow > _astRegenExpiry;
        if (astLatchExpiredThisTick)
        {
            _astRegenPending = false;
        }

        uint regen = OriginalHook(AST.AspectedHelios);   // Aspected Helios -> Helios Conjunction (96+)
        float castS = ActionManager.GetAdjustedCastTime(ActionType.Action, regen) / 1000f;
        float? rem = RaidwideTimeRemaining();
        // Under Neutral Sect fire for the enhanced shield+regen when the party lacks it; otherwise
        // fire as the recovery regen when the party is not already under the HoT.
        bool partyNeedsIt = HasStatusEffect(AST.Buffs.NeutralSect)
            ? !HasStatusEffect(AST.Buffs.NeutralSectShield)
            : GetPartyBuffPercent(AST.Buffs.AspectedHelios) <= 50 &&
              GetPartyBuffPercent(AST.Buffs.HeliosConjunction) <= 50;
        bool gates = IsEnabled(Preset.AST_Raidwide_AspectedHelios) &&
                     ActionLearned(AST.AspectedHelios) &&
                     !RaidwideShieldOnCooldown &&
                     !TimedRegenGate.LiveFromCast &&
                     partyNeedsIt;

        // ARM: raidwide bar is up and the gates pass -> schedule the fire time.
        if (!_astRegenPending && !_astRegenArmed && gates && rem is { } armRem)
        {
            float fireIn = Math.Max(0f, armRem + RegenLandDelaySeconds - castS);
            _astRegenArmed = true;
            _astRegenFireAt = DateTime.UtcNow.AddSeconds(fireIn);
            // This lock owns the raidwide's scheduling: the combo's early RaidwideAspectedHelios
            // feature and the generic AoE-heal priority list stand down while we hold the bar
            // (2026-10-19 report: the same AoE HoT heal went out twice for one raidwide).
            TimedRegenGate.Arm(TimeSpan.FromSeconds(15));
        }

        // Disarm if the bar vanished early or the party got covered while we waited.
        if (_astRegenArmed && !_astRegenPending &&
            ((rem is null && DateTime.UtcNow < _astRegenFireAt) || !partyNeedsIt))
        {
            _astRegenArmed = false;
            TimedRegenGate.Disarm();
            return false;
        }

        bool fireNow = _astRegenArmed && DateTime.UtcNow >= _astRegenFireAt;
        // VFX/stack-marker detections carry no cast bar to time against - fire immediately.
        bool vfxFire = rem is null && gates && GroupDamageIncoming();
        bool wanted = _astRegenPending || fireNow || vfxFire;
        if (!wanted)
        {
            return false;
        }

        bool castingRegen = Player.Object?.IsCasting() is true &&
                            (LocalPlayer.CastActionId == AST.AspectedHelios ||
                             LocalPlayer.CastActionId == AST.HeliosConjuction);

        // Cast COMPLETE -> mark the gate + release.
        // Completion is ONLY the action registering as just-used: a watched cast that then stopped
        // may have been CANCELLED (same defect class as the WHM lock, 2026-10-31).
        if (!castingRegen &&
            (JustUsed(AST.AspectedHelios, 1.5f) || JustUsed(AST.HeliosConjuction, 1.5f)))
        {
            LogRegenLine("AST", "complete", regen, _astRegenPending, _astRegenArmed,
                astLatchExpiredThisTick, MsSinceLastUse(AST.AspectedHelios, AST.HeliosConjuction),
                FireInMs(_astRegenFireAt), vfxFire, fireNow, TimedRegenGate.LiveFromCast,
                IsMoving(), ref _astRlLastCompleteLogTick);
            _astRegenPending = false;
            _astRegenArmed = false;
            TimedRegenGate.Disarm();
            // The cast went out: its own HoT now owns this raidwide until it would have ended.
            // Neutral Sect's Conjunction regen runs ~3s longer than the base Aspected HoT.
            TimedRegenGate.MarkCast(TimeSpan.FromSeconds(HasStatusEffect(AST.Buffs.NeutralSect) ? 18.0 : 15.0));
            MarkRaidwideShieldUsed();
            return false;
        }

        // Currently hard-casting the regen -> HOLD the lock through the WHOLE cast.
        if (castingRegen)
        {
            _astRegenPending = true;
            return true;
        }

        // Movement kills a hard cast, committed or not -> stand down this tick but STAY ARMED
        // (same gate as the WHM lock; the old `!_astRegenPending && IsMoving()` guard was
        // skipped once latched and re-queued the cast on every moving tick).
        if (!RaidwideRegenPressGate.MayPress(IsMoving(), cfg.OrbwalkerIntegration && OrbwalkerIPC.CanOrbwalk, _astRegenPending))
            return false;

        // Claim the next GCD for the regen (queues if a GCD is mid-cast).
        LogRegenLine("AST", "press", regen, _astRegenPending, _astRegenArmed,
            astLatchExpiredThisTick, MsSinceLastUse(AST.AspectedHelios, AST.HeliosConjuction),
            FireInMs(_astRegenFireAt), vfxFire, fireNow, TimedRegenGate.LiveFromCast,
            IsMoving(), ref _astRlLastPressLogTick);
        try
        {
            RegenLockPressing = true;
            ActionManager.Instance()->UseAction(ActionType.Action, regen, Player.Object.GameObjectId);
        }
        finally { RegenLockPressing = false; }
        if (!_astRegenPending)
        {
            _astRegenPending = true;
            _astRegenExpiry = DateTime.UtcNow.AddSeconds(4);
        }
        return true; // LOCK
    }

    // Raidwide regen press diagnostics (2026-12-01, Defect B): one INFO line per UseAction the
    // locks make and one per completion-branch run, each family rate-limited to one line per
    // 250 ms, so a re-press after a landed cast can be attributed to its state from play data
    // (rides the ffxivdb plugin_log_lines harvest, context GluttonyCombo).
    private static long _whmRlLastPressLogTick;
    private static long _whmRlLastCompleteLogTick;
    private static long _astRlLastPressLogTick;
    private static long _astRlLastCompleteLogTick;

    private static void LogRegenLine(string job, string ev, uint act, bool pending, bool armed,
        bool latchExpiredThisTick, long sinceLastRegenMs, long fireInMs, bool vfx, bool fireNow,
        bool ownedByCast, bool moving, ref long lastLogTick)
    {
        long now = Environment.TickCount64;
        if (now - lastLogTick < 250)
            return;
        lastLogTick = now;
        Svc.Log.Information(
            $"RL|{DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()}|job={job}|ev={ev}|act={act}|" +
            $"pending={(pending ? 1 : 0)}|armed={(armed ? 1 : 0)}|latchExpiredThisTick={(latchExpiredThisTick ? 1 : 0)}|" +
            $"sinceLastRegenMs={sinceLastRegenMs}|fireInMs={fireInMs}|vfx={(vfx ? 1 : 0)}|fireNow={(fireNow ? 1 : 0)}|" +
            $"ownedByCast={(ownedByCast ? 1 : 0)}|moving={(moving ? 1 : 0)}");
    }

    /// <summary>Ms since the most recent of the two regen actions registered as used
    /// (ActionWatching timestamps are Environment.TickCount64-based), -1 if neither is present.</summary>
    private static long MsSinceLastUse(uint a, uint b)
    {
        long latest = long.MinValue;
        if (ActionWatching.ActionTimestamps.TryGetValue(a, out long ta) && ta > latest) latest = ta;
        if (ActionWatching.ActionTimestamps.TryGetValue(b, out long tb) && tb > latest) latest = tb;
        return latest == long.MinValue ? -1 : Environment.TickCount64 - latest;
    }

    private static long FireInMs(DateTime fireAt) => (long)(fireAt - DateTime.UtcNow).TotalMilliseconds;

    private static void HandleRaidwide(bool multihit)
    {
        // Shield-first: hold mitigation while SGE/SCH still owe the AoE shield. The shield itself
        // is cast by the per-job combo (RaidwideEprognosis / RaidwideSuccor) through the heal-cast
        // path, which prioritises the shield over Eukrasian Dosis so the Eukrasia is not stolen.
        if (RaidwideShieldPending())
            return;

        // Hard minimum gap between any two raidwide mitigations from autorot.
        if (RaidwideMitOnCooldown)
            return;

        foreach (var (spell, multihitter) in RaidwideActions)
        {
            int numberOfCasts = GetPartyAvgHPPercent() switch
            {
                <= 30 => 3,
                <= 60 => 2,
                _ => 1
            };

            if (AutorotRaidwides >= numberOfCasts)
                return;

            if (!multihit && multihitter)
                continue;

            if (BlacklistedRaidwides.Contains(spell))
                continue;

            // The timed-regen presets OWN these casts - don't burn them early as generic mits at
            // detect time (that would apply the HoT too soon and make the timed cast skip itself
            // on the party-already-has-the-HoT check).
            if (IsEnabled(Preset.WHM_Raidwide_Medica) && (spell == WHM.Medica2 || spell == WHM.Medica3))
                continue;
            if (IsEnabled(Preset.AST_Raidwide_AspectedHelios) && (spell == AST.AspectedHelios || spell == AST.HeliosConjuction))
                continue;

            if (AbleToCast(spell))
            {
                WouldLikeToGroundTarget = ActionSheet.TryGetValue(spell, out var s) && s.TargetArea;
                ActionManager.Instance()->UseAction(ActionType.Action, spell);
                WouldLikeToGroundTarget = false;
                BlacklistedRaidwides.Add(spell);
                AutorotRaidwides++;
                MarkRaidwideMitUsed();
                return;
            }
        }
    }

    private static bool BluAutoActionAllowed(PresetStorage.PresetData data)
    {
        if (Player.Job is not Job.BLU)
            return true;

        if (data.IsBlueTank)
            return BLU.HasTankMimicry;

        if (data.IsBlueDPS)
            return !BLU.HasTankMimicry;

        if (data.IsBlueHealer)
            return BLU.HasHealerMimicry;

        return true;
    }

    private static bool ProcessAutoActions(ref uint _, bool canHeal, bool stOnly)
    {
        // Fork (1.0.4.325): while a treasure dungeon's mandragora pack is alive, AoE damage
        // presets stay off; the single-target presets kill the pack one at a time.
        var mandragoraHold = MandragoraHoldActive;

        // Pre-filter and cache attributes to avoid repeated lookups
        var filteredActions = _autoActions
            .Select(x => new { Preset = x.Key, Attributes = x.Key.Attributes() })
            .Where(x => x.Attributes is { AutoAction: not null, ReplaceSkill: not null })
            .Where(x => x.Attributes.AutoAction.IsHeal == canHeal)
            .Where(x => !stOnly || x.Attributes.AutoAction.IsAoE == false)
            .Where(x => MandragoraHold.MayRunPreset(mandragoraHold, x.Attributes.AutoAction.IsAoE, x.Attributes.AutoAction.IsHeal))
            .Where(x => BluAutoActionAllowed(x.Attributes))
            .OrderByDescending(x => x.Attributes.AutoAction.IsAoE);

        foreach (var entry in filteredActions)
        {
            var attributes = entry.Attributes;
            var action = attributes.AutoAction!;

            // Skip if locked
            if ((action.IsAoE && LockedST) || (!action.IsAoE && LockedAoE))
                continue;

            // Skip if rez invuln is up
            if (!action.IsHeal && HasStatusEffect(418))
                continue;


            // Amnesia (incl. deep dungeon floor enchantments/traps): skip oGCD abilities entirely
            if (HasAmnesia)
            {
                uint amnCheckAct = attributes.ReplaceSkill!.ActionIDs.First();
                if (amnCheckAct.ActionAttackType() is ActionAttackType.Ability)
                    continue;
            }

            // Pacification: skip weaponskills entirely
            if (HasStatusEffect(All.Debuffs.Pacification))
            {
                uint pacCheckAct = attributes.ReplaceSkill!.ActionIDs.First();
                if (pacCheckAct.ActionAttackType() is ActionAttackType.Weaponskill)
                    continue;
            }

            // Silence: try echo drops first, then skip spells
            if (HasStatusEffect(All.Debuffs.Silence))
            {
                uint silCheckAct = attributes.ReplaceSkill!.ActionIDs.First();
                if (silCheckAct.ActionAttackType() is ActionAttackType.Spell)
                {
                    // Try to use Echo Drops (item ID 4566, +1000000 for HQ offset)
                    if (AnimationLock == 0 && ActionManager.Instance()->GetActionStatus(ActionType.Item, 4566 + 1000000) == 0)
                    {
                        ActionManager.Instance()->UseAction(ActionType.Item, 4566 + 1000000);
                        return false;
                    }
                    continue; // Skip this spell, fall through to weaponskills
                }
            }

            uint gameAct = attributes.ReplaceSkill!.ActionIDs.First();

            // FORK: BLU's filler is user-selectable (see BLU_Fillers.cs), but the
            // [ReplaceSkill] attribute is frozen at startup and still names the stock
            // spell. Gating on it would kill auto-rotation for anyone who does not
            // have Sonic Boom / Electrogenesis / Goblin Punch / Right Round slotted.
            if (BLU.AutoActionOverride(entry.Preset) is { } bluAct)
                gameAct = bluAct;

            var status = ActionManager.Instance()->GetActionStatus(ActionType.Action, gameAct, checkCastingActive: false, checkRecastActive: false);

            if (!ActionLearned(gameAct) || status == 581)
                continue;

            if (action.IsHeal)
            {
                AutomateHealing(entry.Preset, attributes, gameAct);
                continue;
            }

            // Tank logic
            if (Player.Object?.GetRole() is CombatRole.Tank ||
                (Player.Job is Job.BLU && BLU.HasTankMimicry))
            {
                AutomateTanking(entry.Preset, attributes, gameAct);
                continue;
            }

            // DPS logic
            if (!action.IsHeal && AutomateDPS(entry.Preset, attributes, gameAct))
                return false;
        }

        return false;
    }

    private static void PreEmptiveHot()
    {
        if (PartyInCombat() || SimpleTarget.FocusTarget is null || (InDuty() && !Svc.DutyState.IsDutyStarted))
            return;

        ushort regenBuff = Player.Job switch
        {
            Job.AST => AST.Buffs.AspectedBenefic,
            Job.CNJ or Job.WHM => WHM.Buffs.Regen,
            _ => 0
        };

        uint regenSpell = Player.Job switch
        {
            Job.AST => AST.AspectedBenefic,
            Job.CNJ or Job.WHM => WHM.Regen,
            _ => 0
        };

        if (regenSpell != 0 && !JustUsed(regenSpell, 4) && SimpleTarget.FocusTarget != null && (!SimpleTarget.FocusTarget.HasStatus(regenBuff, out IStatus? regen) || regen?.RemainingTime <= 5f))
        {
            var query = Svc.Objects.GetBattleCharas().Where(x => !x.IsDead && x.IsTargetable && x.IsHostile());
            if (!query.Any())
                return;

            if (query.Min(x => GetTargetDistance(x, SimpleTarget.FocusTarget)) <= QueryRange)
            {
                var spell = ActionManager.Instance()->GetAdjustedActionId(regenSpell).Retarget(SimpleTarget.FocusTarget);

                if (SimpleTarget.FocusTarget.IsDead)
                    return;

                if (!ActionReady(spell))
                    return;

                if (Player.Object is not null && ActionManager.CanUseActionOnTarget(spell, SimpleTarget.FocusTarget.GameObject()) && !OutOfRange(spell, Player.Object, SimpleTarget.FocusTarget) && ActionManager.Instance()->GetActionStatus(ActionType.Action, spell) == 0)
                {
                    ActionManager.Instance()->UseAction(ActionType.Action, regenSpell, SimpleTarget.FocusTarget.GameObjectId);
                    return;
                }
            }
        }
    }

    private static void PreEmptiveShield()
    {
        if (PartyInCombat() || SimpleTarget.FocusTarget is null || (InDuty() && !Svc.DutyState.IsDutyStarted))
            return;

        ushort shieldBuff = Player.Job switch
        {
            Job.SGE => SGE.Buffs.EukrasianDiagnosis,
            Job.SCH => SCH.Buffs.Galvanize,
            _ => 0
        };

        uint shieldSpell = Player.Job switch
        {
            Job.SGE => SGE.EukrasianDiagnosis,
            Job.SCH => SCH.Adloquium,
            _ => 0
        };

        uint prepSpell = Player.Job switch
        {
            Job.SGE => SGE.Eukrasia,
            _ => 0
        };

        if (shieldSpell != 0 && !JustUsed(shieldSpell, 4) && SimpleTarget.FocusTarget != null && (!SimpleTarget.FocusTarget.HasStatus(shieldBuff, out IStatus? shield) || shield?.RemainingTime <= 1f))
        {
            if (prepSpell != 0 && !JustUsed(prepSpell, 4) && !LocalPlayer.HasStatus(SGE.Buffs.Eukrasia))
            {
                var spell = ActionManager.Instance()->GetAdjustedActionId(prepSpell).Retarget(SimpleTarget.FocusTarget);

                if (!ActionReady(prepSpell))
                    return;

                if (ActionManager.Instance()->GetActionStatus(ActionType.Action, spell) == 0)
                {
                    ActionManager.Instance()->UseAction(ActionType.Action, prepSpell);
                    return;
                }
            }

            var query = Svc.Objects.GetBattleCharas().Where(x => !x.IsDead && x.IsTargetable && x.IsHostile());
            if (!query.Any())
                return;

            if (query.Min(x => GetTargetDistance(x, SimpleTarget.FocusTarget)) <= QueryRange)
            {
                var spell = ActionManager.Instance()->GetAdjustedActionId(shieldSpell).Retarget(SimpleTarget.FocusTarget);

                if (SimpleTarget.FocusTarget.IsDead)
                    return;

                if (!ActionReady(spell) ||
                    ActionManager.GetAdjustedCastTime(ActionType.Action, spell) > 0 && TimeStoodStill < TimeSpan.FromSeconds(1))
                    return;

                if (Player.Object is not null && ActionManager.CanUseActionOnTarget(spell, SimpleTarget.FocusTarget.GameObject()) && !OutOfRange(spell, Player.Object, SimpleTarget.FocusTarget) && ActionManager.Instance()->GetActionStatus(ActionType.Action, spell) == 0)
                {
                    ActionManager.Instance()->UseAction(ActionType.Action, spell, SimpleTarget.FocusTarget.GameObjectId);
                    return;
                }
            }
        }
    }

    /// <summary>
    ///     Whether auto-rez must wait for an instant cast on the job being played.
    /// </summary>
    /// <remarks>
    ///     Reads through the IPC wrapper so a leased value still wins where one exists,
    ///     and keys on <see cref="Player.Job" /> rather than on the raise spell: SCH and
    ///     SMN both raise with <c>SCH.Resurrection</c>, so keying on the spell would fuse
    ///     two jobs into a single setting.
    /// </remarks>
    private static bool RequireSwiftForCurrentJob(AutoRotationConfigIPCWrapper config) =>
        config.HealerSettings.RequireSwiftFor(Player.Job);

    // Note: Similar to Kardia, because this has its own set of rules but regarding timings I'm not sure if I want to wire this up to retargeting
    private static bool RezParty()
    {
        if (HasStatusEffect(418)) return false;
        uint resSpell = 0;

        // Phantom White Mage's Occult Raise leads: it is instant with a 5s recast, so it beats
        // Chemist Revive and every job raise, none of which are instant. It was previously
        // reachable ONLY through the combo path, which requires the dead player to be the
        // current target - impossible under DPS autorotation, where the target is an enemy. On
        // any job without its own raise the switch below fell through to 0 and RezParty simply
        // returned, so the phantom rez never fired.
        if (OccultCrescent.IsEnabledAndUsable(Preset.Phantom_WhiteMage_OccultRaise, OccultCrescent.OccultRaise))
        {
            resSpell = OccultCrescent.OccultRaise;
        }
        else if (OccultCrescent.IsEnabledAndUsable(Preset.Phantom_Chemist_Revive, OccultCrescent.Revive))
        {
            resSpell = OccultCrescent.Revive;
        }
        else if (Variant.CanRaise())
        {
            resSpell = Variant.Raise;
        }
        else
        {
            resSpell = Player.Job switch
            {
                Job.CNJ or Job.WHM => WHM.Raise,
                Job.SCH or Job.SMN => SCH.Resurrection,
                Job.AST => AST.Ascend,
                Job.SGE => SGE.Egeiro,
                Job.RDM => RDM.Verraise,
                Job.BLU => IsSpellActive(BLU.AngelWhisper) ? BLU.AngelWhisper : 0,
                _ => 0,
            };
        }

        if (resSpell == 0)
            return false;

        IEnumerable<WrathPartyMember> deadPeople = DeadPeople.Where(x => x.BattleChara.CanUseOn(resSpell));

        if (cfg.HealerSettings.AutoRezDPSJobsHealersOnly && (resSpell is RDM.Verraise || (Player.Job is Job.SMN && resSpell is SCH.Resurrection)))
        {
            deadPeople = deadPeople.Where(x => x.GetRole() is CombatRole.Healer || x.RealJob?.GetJob() is Job.SMN or Job.RDM);
        }

        if (ActionManager.Instance()->QueuedActionId == resSpell)
            ActionManager.Instance()->QueuedActionId = 0;

        if (Player.Object.CurrentMp >= GetResourceCost(resSpell) && ActionReady(resSpell))
        {
            var timeSinceLastRez = TimeSinceLastSuccessfulCast(resSpell);
            if ((timeSinceLastRez != -1f && timeSinceLastRez < 4f) || Player.Object.IsCasting())
                return false;

            if (deadPeople.Where(CheckRezTarget).FindFirst(x => x is not null, out var member))
            {
                if (resSpell == OccultCrescent.Revive || resSpell == OccultCrescent.OccultRaise)
                {
                    ActionManager.Instance()->UseAction(ActionType.Action, resSpell, member.BattleChara.GameObjectId);
                    return true;
                }

                if (resSpell is Variant.Raise)
                {
                    //Try to Swiftcast if Magic DPS
                    if (GetRoleFromJob(Player.Job) is JobRole.MagicalDPS)
                    {
                        if (ActionReady(RoleActions.Magic.Swiftcast) && !HasStatusEffect(RDM.Buffs.Dualcast) &&
                            !HasOrExpectsOccultInstantCast)
                        {
                            if (ActionManager.Instance()->GetActionStatus(ActionType.Action, RoleActions.Magic.Swiftcast) == 0)
                            {
                                using var _ic = InstantCastAudit.Issuing("RezParty:variant-raise");
                                ActionManager.Instance()->UseAction(ActionType.Action, RoleActions.Magic.Swiftcast);
                                return true;
                            }
                        }
                    }

                    if (HasStatusEffect(RoleActions.Magic.Buffs.Swiftcast) || HasStatusEffect(RDM.Buffs.Dualcast) ||
                        HasOrExpectsOccultInstantCast || !IsMoving())
                    {
                        ActionManager.Instance()->UseAction(ActionType.Action, resSpell, member.BattleChara.GameObjectId);
                        return true;
                    }
                }

                if (Player.Job is Job.RDM)
                {
                    // When the full melee combo is due - chain underway, combo-entry mana,
                    // or Magicked Swordplay - every RDM raise press holds for this GCD:
                    // Swiftcast breaks the chain outright and a hard-cast Verraise locks
                    // the player into a 10-second cast, both throwing away six-odd GCDs of
                    // instant weaponskills. RezParty is re-evaluated every tick, so the
                    // raise goes out the moment the combo is no longer imminent; dead
                    // players cannot be deader. Same predicate the Occult Quick hold uses.
                    // Occult Raise, Chemist Revive and Variant Raise are untouched - those
                    // arms are instant and stay preferred regardless of combo state.
                    if (RDM.MeleeComboImminent)
                        return false;

                    if (ActionReady(RoleActions.Magic.Swiftcast) && !HasStatusEffect(RDM.Buffs.Dualcast) &&
                        !HasOrExpectsOccultInstantCast)
                    {
                        using var _ic = InstantCastAudit.Issuing("RezParty:rdm");
                        ActionManager.Instance()->UseAction(ActionType.Action, RoleActions.Magic.Swiftcast);
                        return true;
                    }

                    // An instant Verraise (Dualcast/Swiftcast/Occult) always goes out.
                    // Otherwise, hard-casting is allowed only when the RDM row is
                    // unticked - and only while standing still. Before this version RDM
                    // could never hard-cast, so it carried no movement guard; without
                    // one, a 10s Verraise would be started and instantly cancelled on
                    // loop while running. Mirrors the non-RDM wrapper below.
                    var rdmInstant = ActionManager.GetAdjustedCastTime(ActionType.Action, resSpell) == 0;
                    var rdmMayHardCast = cfg is not null &&
                                         !RequireSwiftForCurrentJob(cfg) &&
                                         !IsMoving();
                    if (rdmInstant || rdmMayHardCast)
                    {
                        ActionManager.Instance()->UseAction(ActionType.Action, resSpell, member.BattleChara.GameObjectId);
                        return true;
                    }

                }
                else
                {
                    if (ActionReady(RoleActions.Magic.Swiftcast) &&
                        !HasOrExpectsOccultInstantCast)
                    {
                        if (ActionManager.Instance()->GetActionStatus(ActionType.Action, RoleActions.Magic.Swiftcast) == 0)
                        {
                            using var _ic = InstantCastAudit.Issuing("RezParty:non-rdm");
                            ActionManager.Instance()->UseAction(ActionType.Action, RoleActions.Magic.Swiftcast);
                            return true;
                        }
                    }

                    if (!IsMoving() || HasStatusEffect(RoleActions.Magic.Buffs.Swiftcast) ||
                        HasOrExpectsOccultInstantCast)
                    {

                        // Keyed on Player.Job, never on resSpell: SCH and SMN share
                        // SCH.Resurrection, so keying on the spell would fuse two jobs
                        // into one setting that could never be split again.
                        var requireSwift = cfg is not null &&
                                           RequireSwiftForCurrentJob(cfg);
                        if ((cfg is not null) && ((requireSwift && ActionManager.GetAdjustedCastTime(ActionType.Action, resSpell) == 0) || !requireSwift))
                        {
                            ActionManager.Instance()->UseAction(ActionType.Action, resSpell, member.BattleChara.GameObjectId);
                            return true;
                        }
                    }
                }
            }
        }

        // Nothing fired this tick. Returning false leaves Run() to carry on exactly as it did
        // before this change, so RezParty can never stall the rotation.
        return false;
    }

    private static void CleanseParty()
    {
        // The frame guard fences the captured hazard windows (just after a reload, just after a
        // territory change), keeps the scan non-reentrant, and stands it down after any overrun.
        var nowUtc = DateTime.UtcNow;
        if (!CleanseFrameGuard.EnterTick(nowUtc)) return;
        try
        {
            if (Player.Object is not { } || !EzThrottler.Throttle("CleanseThrottle", 50)) return;

            uint cleanseSpell = Player.Job is Job.BLU ? BLU.Exuviation : RoleActions.Healer.Esuna;
            if (Player.Job is Job.BLU && !IsSpellActive(BLU.Exuviation))
                return;

            var scan = System.Diagnostics.Stopwatch.StartNew();
            if (SimpleTarget.Stack.AllyToEsuna is IBattleChara memberBC)
            {
                if (scan.Elapsed.TotalMilliseconds > CleanseFrameGuard.FrameBudgetMs)
                {
                    WarnCleanseOverrun(scan.Elapsed.TotalMilliseconds, "target-stack resolve", nowUtc);
                    return;
                }

                var res = ActionManager.GetActionInRangeOrLoS(cleanseSpell, Player.GameObject, memberBC.GameObject());
                if (res is 0 or 565 &&
                    CleanseGate.MayCleanse(
                        memberBC.GameObjectId,
                        memberBC.DispellableStatusIds(),
                        memberBC.HasCleansableDoom,
                        memberBC.CurrentHp * 100f / Math.Max(1u, memberBC.MaxHp),
                        Player.Object.CurrentHp * 100f / Math.Max(1u, Player.Object.MaxHp),
                        DateTime.Now))
                {
                    Svc.Log.Debug($"Cleansing {memberBC.Name}");
                    ActionManager.Instance()->UseAction(ActionType.Action, cleanseSpell.Retarget(memberBC), memberBC.GameObjectId);
                    CleanseGate.NoteSent(memberBC.GameObjectId, DateTime.Now);
                }
            }

            if (scan.Elapsed.TotalMilliseconds > CleanseFrameGuard.FrameBudgetMs)
                WarnCleanseOverrun(scan.Elapsed.TotalMilliseconds, "cleanse verdict", nowUtc);
        }
        finally
        {
            CleanseFrameGuard.ExitTick();
        }
    }

    // The managed stack in this warning is the evidence the 2026-10-24 captures could not give:
    // if a cleanse scan ever costs a frame again, the log names the stage and the stack it was in,
    // and the scan stands down instead of repeating next tick.
    private static void WarnCleanseOverrun(double elapsedMs, string stage, DateTime nowUtc)
    {
        CleanseFrameGuard.NoteOverrun(elapsedMs, nowUtc);
        Svc.Log.Warning($"Cleanse scan overrun: {stage} took {elapsedMs:F1}ms (budget {CleanseFrameGuard.FrameBudgetMs:F0}ms); standing down {CleanseFrameGuard.OverrunCooldownSeconds:F0}s\n{Environment.StackTrace}");
    }

    // Note: Not entirely sure what to do when the Kardia standalone retargeting is on since it doesn't follow this ruleset so this will be untouched for now but
    // it is known if it acts funny with the standalone retarget then that's what causes it.
    private static void UpdateKardiaTarget()
    {
        if (!ActionLearned(SGE.Kardia)) return;
        if (CombatEngageDuration().TotalSeconds < 3) return;

        foreach (var member in GetPartyMembers().Where(x => !x.BattleChara.IsDead).OrderByDescending(x => x.BattleChara?.GetRole() is CombatRole.Tank))
        {
            if (cfg.HealerSettings.KardiaTanksOnly && member.BattleChara?.GetRole() is not CombatRole.Tank &&
                !member.BattleChara.HasStatus(3615, true)) continue; // Duty Support Gosetsu Tank Stance

            var enemiesTargeting = Svc.Objects.GetBattleCharas().Count(x => x.IsTargetable && x.IsHostile() && x.TargetObjectId == member.BattleChara.GameObjectId);
            if (enemiesTargeting > 0 && !member.BattleChara.HasStatus(SGE.Buffs.Kardion))
            {
                ActionManager.Instance()->UseAction(ActionType.Action, SGE.Kardia.Retarget(member.BattleChara), member.BattleChara.GameObjectId);
                return;
            }
        }

    }

    // SGE tank-shield upkeep (testing 2026-06-27). When MORE THAN 2 enemies are on a tank, keep
    // Eukrasian Diagnosis up on that tank; and when Addersting is capped, spend it with Toxikon
    // so the gauge the breaking shields generate isn't wasted. Gated by the SGE_TankShield preset.
    // The pending flag drives the Eukrasia -> Eukrasian Diagnosis two-step WITHOUT hijacking an
    // Eukrasia the rotation pressed for Eukrasian Dosis.
    private static bool _sgeShieldEukrasiaPending;
    private static void UpdateSgeTankShield()
    {
        if (!IsEnabled(Preset.SGE_TankShield) || !ActionLearned(SGE.Eukrasia))
        {
            _sgeShieldEukrasiaPending = false;
            return;
        }
        if (CombatEngageDuration().TotalSeconds < 3) return;

        // Finish a tank-shield Eukrasia WE started: cast Eukrasian Diagnosis on the tank.
        if (_sgeShieldEukrasiaPending)
        {
            if (HasStatusEffect(SGE.Buffs.Eukrasia))
            {
                var t = MostTargetedUnshieldedTank();
                if (t is not null)
                {
                    ActionManager.Instance()->UseAction(ActionType.Action, SGE.EukrasianDiagnosis.Retarget(t), t.GameObjectId);
                    _sgeShieldEukrasiaPending = false;
                    return;
                }
            }
            else
            {
                _sgeShieldEukrasiaPending = false; // Eukrasia gone (consumed elsewhere) - stand down.
            }
        }

        // Don't touch an Eukrasia the rotation pressed for something else (e.g. Eukrasian Dosis).
        if (HasStatusEffect(SGE.Buffs.Eukrasia)) return;

        // 1) Spend capped Addersting (max 3) via Toxikon.
        if (GetJobGauge<SGEGauge>().Addersting >= 3 &&
            ActionReady(OriginalHook(SGE.Toxikon)) && HasBattleTarget() && InActionRange(OriginalHook(SGE.Toxikon)))
        {
            ActionManager.Instance()->UseAction(ActionType.Action, OriginalHook(SGE.Toxikon));
            return;
        }

        // 2) Start the Eukrasia -> Diagnosis sequence for a heavily-targeted, unshielded tank.
        if (MostTargetedUnshieldedTank() is not null && ActionReady(SGE.Eukrasia))
        {
            ActionManager.Instance()->UseAction(ActionType.Action, SGE.Eukrasia);
            _sgeShieldEukrasiaPending = true;
        }
    }

    // The first party tank that more than 2 enemies are targeting and that lacks the Eukrasian
    // Diagnosis shield, or null if none qualifies.
    private static IGameObject? MostTargetedUnshieldedTank()
    {
        foreach (var member in GetPartyMembers())
        {
            var bc = member.BattleChara;
            if (bc is null || bc.IsDead || bc.GetRole() is not CombatRole.Tank) continue;
            int enemies = Svc.Objects.Count(x => x.IsTargetable && x.IsHostile() && x.TargetObjectId == bc.GameObjectId);
            if (enemies <= 2) continue;
            if (HasStatusEffect(SGE.Buffs.EukrasianDiagnosis, bc, true)) continue;
            return bc;
        }
        return null;
    }

    private static bool AutomateDPS(Preset preset, PresetStorage.PresetData attributes, uint gameAct)
    {
        var mode = cfg.DPSRotationMode;
        try
        {
            if (attributes.AutoAction!.IsAoE)
            {
                return AutoRotationHelper.ExecuteAoE(mode, preset, attributes, gameAct);
            }
            else
            {
                return AutoRotationHelper.ExecuteST(mode, preset, attributes, gameAct);
            }
        }
        finally
        {
            AutoRotationHelper.RestoreAfterFallback();
        }
    }

    private static bool AutomateTanking(Preset preset, PresetStorage.PresetData attributes, uint gameAct)
    {
        var mode = cfg.DPSRotationMode;
        try
        {
            if (attributes.AutoAction!.IsAoE)
            {
                return AutoRotationHelper.ExecuteAoE(mode, preset, attributes, gameAct);
            }
            else
            {
                return AutoRotationHelper.ExecuteST(mode, preset, attributes, gameAct);
            }
        }
        finally
        {
            AutoRotationHelper.RestoreAfterFallback();
        }
    }

    private static bool AutomateHealing(Preset preset, PresetStorage.PresetData attributes, uint gameAct)
    {
        var mode = cfg.HealerRotationMode;
        if (Player.Object?.IsCasting() is true) return false;
        if (Environment.TickCount64 < HealThrottle) return false;

        if (attributes.AutoAction!.IsAoE)
        {
            var ret = AutoRotationHelper.ExecuteAoE(mode, preset, attributes, gameAct);
            return ret;
        }
        else
        {
            var ret = AutoRotationHelper.ExecuteST(mode, preset, attributes, gameAct);
            return ret;
        }
    }

    public static class AutoRotationHelper
    {
        public static IBattleChara? GetSingleTarget(Enum rotationMode)
        {
            if (rotationMode is DPSRotationMode dpsmode)
            {
                // Fork (Fight Brain 1a): the dead fork-only "Use boss-mod targeting when active"
                // path is gone. It needed BMR's `Hints.PriorityTarget`, which stock BossMod Reborn
                // does not provide, so it could never act and only logged on every load. The
                // targeting-mode dropdown below (and, through it, the BST Crucible priority table)
                // is the only DPS single-target rule again.
                if (Player.Object?.Role is CombatRole.Tank ||
                    (Player.Job is Job.BLU && BLU.HasTankMimicry))
                {
                    IBattleChara? target = dpsmode switch
                    {
                        DPSRotationMode.Manual => SimpleTarget.HardTarget,
                        DPSRotationMode.Highest_Max => TankTargeting.GetHighestMaxTarget(),
                        DPSRotationMode.Lowest_Max => TankTargeting.GetLowestMaxTarget(),
                        DPSRotationMode.Highest_Current => TankTargeting.GetHighestCurrentTarget(),
                        DPSRotationMode.Lowest_Current => TankTargeting.GetLowestCurrentTarget(),
                        DPSRotationMode.Tank_Target => SimpleTarget.HardTarget,
                        DPSRotationMode.Nearest => DPSTargeting.GetNearestTarget(),
                        DPSRotationMode.Furthest => DPSTargeting.GetFurthestTarget(),
                        _ => SimpleTarget.HardTarget,
                    };
                    return ResolveStatusImmuneTarget(ExternalControlHardTargetFilter(target));
                }
                else
                {
                    IBattleChara? target = dpsmode switch
                    {
                        DPSRotationMode.Manual => SimpleTarget.HardTarget,
                        DPSRotationMode.Highest_Max => DPSTargeting.GetHighestMaxTarget(),
                        DPSRotationMode.Lowest_Max => DPSTargeting.GetLowestMaxTarget(),
                        DPSRotationMode.Highest_Current => DPSTargeting.GetHighestCurrentTarget(),
                        DPSRotationMode.Lowest_Current => DPSTargeting.GetLowestCurrentTarget(),
                        DPSRotationMode.Tank_Target => DPSTargeting.GetTankTarget(),
                        DPSRotationMode.Nearest => DPSTargeting.GetNearestTarget(),
                        DPSRotationMode.Furthest => DPSTargeting.GetFurthestTarget(),
                        _ => SimpleTarget.HardTarget,
                    };
                    return ResolveStatusImmuneTarget(ExternalControlHardTargetFilter(target));
                }
            }
            if (rotationMode is HealerRotationMode healermode)
            {
                if (Player.Object?.Role != CombatRole.Healer &&
                    !(Player.Job is Job.BLU && BLU.HasHealerMimicry)) return null;
                IBattleChara? target = healermode switch
                {
                    HealerRotationMode.Manual => HealerTargeting.ManualTarget(),
                    HealerRotationMode.Highest_Current => HealerTargeting.GetHighestCurrent(),
                    HealerRotationMode.Lowest_Current => HealerTargeting.GetLowestCurrent(),
                    _ => HealerTargeting.ManualTarget(),
                };
                AutorotHealTarget = target;
                return target;
            }

            return null;
        }

        /// <summary>
        ///     Final guard and filtered fallback for direct dropdown, manual AoE, and action-retargeting
        ///     paths that can bypass <see cref="DPSTargeting.BaseSelection"/>.
        ///     Outside a Crucible duty <see cref="Combos.PvE.BST.IsCrucibleDamageImmune"/> is always false.
        /// </summary>
        private static IBattleChara? ResolveStatusImmuneTarget(
            IBattleChara? target,
            IBattleChara? fallbackTarget = null)
        {
            var statusDamageImmune = target is not null
                && Combos.PvE.BST.IsCrucibleDamageImmune(target);
            if (statusDamageImmune && fallbackTarget is null)
                fallbackTarget = DPSTargeting.GetNearestTarget();
            return BossModTargetingGate.ResolveStatusImmuneTarget(
                target,
                statusDamageImmune,
                fallbackTarget);
        }

        /// <summary>
        ///     Fork (1.0.4.283): one DPS target pick per second per player. The mode's pick, the Crucible kill
        ///     order and a mechanic target (interrupt, dispel carrier) are stateless per-tick functions of live
        ///     inputs; this is the cadence floor under them (decision core: <see cref="DpsTargetStability"/>).
        ///     The first pick, a pick whose held enemy died or became untargetable, and a mechanic target switch
        ///     at once. Single-target and AoE presses share it: both write the same current target.
        /// </summary>
        private static readonly DpsTargetStability _dpsPickFloor = new();

        /// <summary> Same floor for the enemy an out-of-range press is redirected to (one hold across presses). </summary>
        private static readonly DpsTargetStability _fallbackPickFloor = new();

        /// <summary> NameId of the pick last committed by <see cref="HoldDpsPick"/>, for the TS| line. </summary>
        private static uint _lastPickNameId;

        /// <summary> GameObjectId of the pick last committed by <see cref="HoldDpsPick"/>, for the TS| line. </summary>
        private static ulong _lastPickId;

        /// <summary> The enemy can still be attacked at all (alive, targetable, hostile, not immune). Reach and line of sight are the floor's business. </summary>
        private static bool DpsPickStillUsable(ulong id) =>
            id.GetBattleChara() is { } c
            && !c.IsDead
            && c.IsTargetable
            && c.IsHostile()
            && c.CurrentHp > 0
            && !c.IsInvincible
            && !Combos.PvE.BST.IsCrucibleDamageImmune(c);

        /// <summary> The enemy is a Crucible interrupt / kill-the-caster / dispel carrier. </summary>
        private static bool IsMechanicPick(IBattleChara? fresh) =>
            fresh is not null
            && Combos.PvE.BST.IsCrucibleMechanicTarget(fresh);

        /// <summary>
        ///     Runs the DPS pick of a press through the cadence floor; logs one TS| line per change of the pick
        ///     (why, from, to, how long the old one was held, how many different picks were turned down).
        /// </summary>
        private static IBattleChara? HoldDpsPick(string path, IBattleChara? fresh)
        {
            var freshId = fresh?.GameObjectId ?? 0;
            var r = _dpsPickFloor.Resolve(freshId, Environment.TickCount64, DpsPickStillUsable, IsMechanicPick(fresh));
            var pick = r.Id == freshId ? fresh : r.Id.GetBattleChara();
            if (r.Changed && pick is not null)
            {
                Svc.Log.Information(DpsTargetStability.BuildLine(
                    DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(), r.Why, path, _lastPickNameId, pick.NameId, r.HeldMs, r.Suppressed,
                    _lastPickId, pick.GameObjectId));
                _lastPickNameId = pick.NameId;
                _lastPickId = pick.GameObjectId;
            }

            return pick;
        }

        /// <summary> The mode's pick of the tick, saved by the out-of-range fallback; put back as the current target once the press is done. </summary>
        private static IBattleChara? _fallbackChosenTarget;

        /// <summary>
        ///     Fork (1.0.4.283): the out-of-range fallback redirects ONE press. It used to leave the enemy it aimed at as
        ///     the plugin-wide current target, so the current target alternated pick, fallback enemy, pick (the
        ///     thrash). Called after every DPS press (all returns of ExecuteST / ExecuteAoE).
        /// </summary>
        internal static void RestoreAfterFallback()
        {
            if (_fallbackChosenTarget is not { } chosen)
                return;

            _fallbackChosenTarget = null;
            OverrideTarget = DpsTargetExposure.AfterTick<IGameObject>(chosen, OverrideTarget);
        }

        public static bool ExecuteAoE(Enum mode, Preset preset, PresetStorage.PresetData attributes, uint gameAct)
        {
            if (LocalPlayer is not { } player)
                return false;

            if (ActionManager.Instance()->QueuedActionId != 0)
                return true;

            var autoTarget = DPSTargeting.BaseSelection.MaxBy(x => NumberOfEnemiesInRange(OriginalHook(gameAct), x, true));
            var manualTarget = ExternalControlHardTargetFilter(SimpleTarget.HardTarget);

            IBattleChara? target = null;
            // Determine target according to rotation mode and AoE settings

            var useAutoTarget = cfg.DPSRotationMode != DPSRotationMode.Manual || (cfg.DPSRotationMode == DPSRotationMode.Manual && cfg.DPSSettings.AoEIgnoreManual && (!cfg.DPSSettings.AoEOnlyWhenTargeting || manualTarget is not null));
            target = ResolveStatusImmuneTarget(
                useAutoTarget ? autoTarget : manualTarget,
                autoTarget);

            if ((target is not IBattleChara t || (!t.IsHostile() && !t.IsFriendly())) && cfg.PauseWhenNoTarget) return true;

            if (attributes.AutoAction!.IsHeal)
            {
                LockedAoE = false;
                LockedST = false;

                // Fork (1.0.4.335): one AoE heal press in flight at a time. The one-button tail
                // always names a heal, so without this the press path re-issued on every tick a
                // cast that movement had cancelled (the recorded back-to-back spam: four Helios
                // cast starts in 1.3s, then fifteen more across ten seconds, party effectively
                // full). Decision core: AoEHealPressGate (cast flight + land grace).
                if (AoEHealPressGate.StandsDown(Environment.TickCount64))
                    return false;

                uint outAct = OriginalHook(InvokeCombo(preset, attributes, ref gameAct, Player.Object));
                if (!ActionReady(outAct))
                    return false;

                var canQueue = outAct.ActionAttackType() is { } type && (type is ActionAttackType.Ability || type is not ActionAttackType.Ability && RemainingGCD <= cfg.QueueWindow);
                if (!canQueue)
                    return false;

                if (HealerTargeting.CanAoEHeal(outAct))
                {
                    var castTime = ActionManager.GetAdjustedCastTime(ActionType.Action, outAct);
                    bool orbwalking = cfg.OrbwalkerIntegration && OrbwalkerIPC.CanOrbwalk;
                    if (MovementBlocksCastStart(castTime, orbwalking))
                        return false;

                    // Fork (Fight Brain 1a): the forecast-aware cast gate, SHADOW - it logs a
                    // would-block line when the cast would still run at the moment the player must
                    // move, and never blocks (the page ships the gate in shadow first).
                    FightBrain.ShadowCastGate(castTime, outAct);

                    // One owner per raidwide (2026-10-19 report): while the timed lock holds the
                    // scheduling, or a committed timed cast's own HoT is live, this resolved action
                    // would be the same AoE HoT heal a second time - stand down.
                    if (TimedRegenGate.Owned && IsTimedRegenAction(outAct))
                        return false;

                    var targetId = player.GameObjectId;
                    var changed = CheckForChangedTarget(gameAct, ref targetId, out var replacedWith);
                    WouldLikeToGroundTarget = ActionSheet.TryGetValue(outAct, out var s) && s.TargetArea;
                    var ret = ActionManager.Instance()->UseAction(ActionType.Action, Service.Configuration.ActionChanging ? gameAct : outAct, targetId);
                    WouldLikeToGroundTarget = false;
                    if (ret && IsTimedRegenAction(outAct))
                        TimedRegenGate.MarkCast(TimeSpan.FromSeconds(castTime / 1000f + 15f));
                    if (ret)
                        AoEHealPressGate.NotePress((int)castTime, Environment.TickCount64);

                    return true;
                }
            }
            else
            {
                if (!LockedAoE)
                {
                    var st = GetSingleTarget(mode);
                    var maxHit = NumberOfEnemiesInRange(DontChangeForAoe(gameAct) ? gameAct : OriginalHook(gameAct), target, true);
                    var singleTargetModeTarget = NumberOfEnemiesInRange(OriginalHook(gameAct), st, true);

                    if (singleTargetModeTarget >= maxHit)
                        target = st;

                    if (!AoETargetGate.MayRunAoe(cfg.DPSSettings.DPSAoETargets, maxHit, Player.Job is Job.BLM))
                        return false;

                }
                if (useAutoTarget && mode is DPSRotationMode)
                    target = HoldDpsPick("aoe", target);

                ulong targetId = target?.GameObjectId ?? 0;
                var changed = CheckForChangedTarget(gameAct, ref targetId, out var replacedWith) && targetId != target?.GameObjectId;
                if (changed)
                {
                    target = ResolveStatusImmuneTarget(targetId.GetBattleChara(), autoTarget);
                    targetId = target?.GameObjectId ?? 0;
                }

                OverrideTarget = target ?? OverrideTarget;
                uint outAct = OriginalHook(InvokeCombo(preset, attributes, ref gameAct, OverrideTarget));
                if (outAct is All.Cease) return true;
                if (!ActionReady(outAct))
                    return false;

                // Fork (1.0.4.258): same out-of-range fallback as ExecuteST.
                var fellBack = TryFallbackToInRangeEnemy(preset, attributes, ref gameAct, ref outAct, ref target, ref targetId);
                if (fellBack && (outAct is All.Cease || !ActionReady(outAct)))
                    return false;

                var canQueue = outAct.ActionAttackType() is { } type && ((type is ActionAttackType.Ability && AnimationLock <= cfg.QueueWindow) || (type is not ActionAttackType.Ability && RemainingGCD <= cfg.QueueWindow));
                if (!canQueue)
                    return false;

                var s = ActionSheet.TryGetValue(outAct, out var sheet);
                var targetsHostile = s && sheet.CanTargetHostile;
                var canUseSelf = s && sheet.CanTargetSelf;
                var areaTargeted = s && sheet.TargetArea;

                // Same defect as ExecuteST, and worse here - this path had no IsHeal check at
                // all before forcing the hard target onto the enemy. A friendly-only action can
                // resolve out of a DAMAGE preset, because phantom cures come out of DPS combos.
                // Derive it from the resolved action: usable on us, not usable on hostiles, not
                // ground-targeted.
                var resolvedFriendlyOnly = canUseSelf && !targetsHostile && !areaTargeted;

                // Fork (1.0.4.277): same shared out-of-combat gate as ExecuteST - no
                // hostile-only press, no hard-target write, no AutoFaceTargetPosition
                // spin while the party is not in combat.
                //
                // Fork (1.0.4.278): out of combat a damage preset does not react - a
                // friendly-only resolution from a damage preset (Addersgall overcap
                // dumps, shields, regens - the 2026-10-04 Sage report) also waits
                // for combat. Heal presets keep their need-gated out-of-combat
                // behavior, and the plugin's own BypassBuffs prepull self-buff
                // class (self-usable, recast under 5s) keeps firing.
                // OutOfCombatGateHarness pins the semantics.
                //
                // Fork (1.0.4.324): while another plugin drives the rotation at a hostile
                // target, the opener's self-buffs are part of the pull it is starting.
                var blockedSelfBuffs = GetCooldown(outAct).CooldownTotal >= 5;
                if (NotInCombat && !OutOfCombatGate.MayFire(targetsHostile, canUseSelf, areaTargeted,
                        attributes.AutoAction!.IsHeal,
                        canUseSelf && cfg.BypassBuffs && !blockedSelfBuffs,
                        UserAllowsOutOfCombatAttacks,
                        OutOfCombatGate.ExternalPullAtHostile(ExternalControlActive, target is not null && target.IsHostile(), target is null ? float.MaxValue : GetTargetDistance(target))))
                    return false;

                var castTime = ActionManager.GetAdjustedCastTime(ActionType.Action, outAct);
                bool orbwalking = cfg.OrbwalkerIntegration && OrbwalkerIPC.CanOrbwalk;

                if (MovementBlocksCastStart(castTime, orbwalking))
                    return false;

                // Fork (Fight Brain 1a): the forecast-aware cast gate, SHADOW - logs, never blocks.
                FightBrain.ShadowCastGate(castTime, outAct);

                if (OutOfCombatGate.MayWriteTarget(!NotInCombat, UserAllowsOutOfCombatAttacks) && cfg.DPSSettings.DPSAlwaysHardTarget && OverrideTarget is not null && !resolvedFriendlyOnly && !fellBack)
                    Svc.Targets.Target = OverrideTarget;
                var acRangeCheck = ActionManager.GetActionInRangeOrLoS(outAct, player.GameObject(), OverrideTarget is null ? player.GameObject() : OverrideTarget.Struct());
                var inRange = acRangeCheck is 0 or 565 || canUseSelf || areaTargeted;

                if (targetsHostile && OverrideTarget is not null)
                {
                    Svc.GameConfig.TryGet(Dalamud.Game.Config.UiControlOption.AutoFaceTargetOnAction, out uint original);
                    Svc.GameConfig.Set(Dalamud.Game.Config.UiControlOption.AutoFaceTargetOnAction, 1);
                    Vector3 pos = new(Player.Object.Position.X, Player.Object.Position.Y, Player.Object.Position.Z);
                    ActionManager.Instance()->AutoFaceTargetPosition(&pos, OverrideTarget.GameObjectId);
                    Svc.GameConfig.Set(Dalamud.Game.Config.UiControlOption.AutoFaceTargetOnAction, original);
                }

                if (inRange)
                {
                    WouldLikeToGroundTarget = areaTargeted;
                    var actToSend = Service.Configuration.ActionChanging && !resolvedFriendlyOnly
                        ? gameAct
                        : outAct;
                    var ret = ActionManager.Instance()->UseAction(ActionType.Action, actToSend, targetId);
                    WouldLikeToGroundTarget = false;
                    if (NIN.MudraSigns.Contains(outAct))
                        _lockedAoE = true;
                    else
                        _lockedAoE = false;

                    return true;
                }

            }
            return false;
        }

        private static long _lastRangeFallbackMs;
        private static (ulong From, ulong To) _lastRangeFallbackKey;

        /// <summary>
        ///     Fork (1.0.4.258): when the enemy chosen for this tick is out of range of the resolved action while
        ///     another valid enemy is in range, point this tick's action at that enemy and re-resolve the
        ///     combo against it (the rotation reads distance and HP from the current target). Decision core:
        ///     <see cref="RangeFallbackGate"/>. Never changes the hard target; the next tick starts from the
        ///     chosen enemy again, so a target coming back into range is picked up at once.
        /// </summary>
        private static bool TryFallbackToInRangeEnemy(
            Preset preset,
            PresetStorage.PresetData attributes,
            ref uint gameAct,
            ref uint outAct,
            ref IBattleChara? target,
            ref ulong targetId)
        {
            if (!cfg.DPSSettings.FallbackToInRangeEnemy || attributes.AutoAction!.IsHeal || target is null)
                return false;

            if (LocalPlayer is not { } player)
                return false;

            var haveSheet = ActionSheet.TryGetValue(outAct, out var sheet);
            var canUseSelf = ActionManager.CanUseActionOnTarget(outAct, Player.GameObject);
            if (!RangeFallbackGate.NeedsFallback(
                    enabled: true,
                    hasTarget: true,
                    actionTargetsHostile: haveSheet && sheet.CanTargetHostile,
                    canUseSelf: canUseSelf,
                    areaTargeted: haveSheet && sheet.TargetArea,
                    targetReachable: DPSTargeting.Reaches(outAct, target)))
                return false;

            var near = DPSTargeting.InRangeFallback(outAct, target, _fallbackPickFloor);
            LogRangeFallback(outAct, target, near);
            if (near is null)
                return false;

            // The press is redirected; the pick is not. The current target goes back to the pick when the press is
            // done (RestoreAfterFallback), so the fallback enemy never reads as a new DPS target.
            _fallbackChosenTarget = target;
            target = near;
            targetId = near.GameObjectId;
            OverrideTarget = near;
            outAct = OriginalHook(InvokeCombo(preset, attributes, ref gameAct, near));
            return true;
        }

        /// <summary>
        ///     One <c>RF|</c> line per change of (chosen enemy, fallback enemy) and at most one per 2 s, so a run can be
        ///     graded for the fallback without per-tick volume. <c>to=none</c> names the ticks where the chosen enemy
        ///     was unreachable and nothing else was either: the chosen enemy's NameId and distance say why the GCD idled.
        /// </summary>
        private static void LogRangeFallback(uint action, IBattleChara from, IBattleChara? to)
        {
            var now = Environment.TickCount64;
            var key = (from.GameObjectId, to?.GameObjectId ?? 0ul);
            if (key == _lastRangeFallbackKey && now - _lastRangeFallbackMs < 2000)
                return;

            _lastRangeFallbackKey = key;
            _lastRangeFallbackMs = now;
            var dest = to is null ? "none" : $"{to.NameId}:{GetTargetDistance(to):0.#}";
            Svc.Log.Information(
                $"RF|{DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()}|act={action}|from={from.NameId}:{GetTargetDistance(from):0.#}|to={dest}");
        }

        private static bool DontChangeForAoe(uint gameAct)
        {
            return gameAct is DNC.Windmill or DNC.Bladeshower or DNC.RisingWindmill or DNC.Bloodshower;
        }

        public static bool ExecuteST(Enum mode, Preset preset, PresetStorage.PresetData attributes, uint gameAct)
        {
            if (LocalPlayer is not { } player)
                return false;

            if (ActionManager.Instance()->QueuedActionId != 0)
                return true;

            var target = GetSingleTarget(mode);
            if (mode is DPSRotationMode dpsMode && dpsMode is not DPSRotationMode.Manual)
                target = HoldDpsPick("st", target);

            if ((target is not { } t || (!t.IsHostile() && !t.IsFriendly())) && cfg.PauseWhenNoTarget) return true;

            ulong targetId = target?.GameObjectId ?? 0;
            var changed = CheckForChangedTarget(gameAct, ref targetId, out var replacedWith) && targetId != target?.GameObjectId;
            if (changed)
            {
                target = ResolveStatusImmuneTarget(targetId.GetBattleChara());
                targetId = target?.GameObjectId ?? 0;
            }

            OverrideTarget = target ?? OverrideTarget;
            var outAct = OriginalHook(InvokeCombo(preset, attributes, ref gameAct, target));
            if (outAct >= All.Items)
            {
                Svc.Log.Debug($"Using item {outAct.ActionName()}");
                ActionManager.Instance()->UseAction(ActionType.Action, outAct, extraParam: 0xFFFF);
                return true;
            }

            // Fork (1.0.4.325): while a treasure dungeon's mandragora pack is alive, a single-target
            // rotation's multi-target pick (Glare IV, Circle of Scorn, Flare Star...) never fires: a
            // GCD becomes the button's own single-target action, a weave is skipped for the GCD.
            var mandragoraSwapped = false;
            switch (MandragoraHoldResolve(outAct, gameAct, out var holdFallback))
            {
                case MandragoraHold.Outcome.Skip:
                    return false;
                case MandragoraHold.Outcome.Fallback:
                    outAct = holdFallback;
                    mandragoraSwapped = true;
                    break;
            }

            if (!ActionReady(outAct))
            {
                return false;
            }

            // Fork (1.0.4.258): the chosen enemy is out of this action's reach but another valid enemy is not -
            // hit that one this tick instead of idling. The hard target is left alone.
            var fellBack = TryFallbackToInRangeEnemy(preset, attributes, ref gameAct, ref outAct, ref target, ref targetId);
            if (fellBack && !ActionReady(outAct))
                return false;

            if (outAct is DNC.ClosedPosition && DNC.DancePartnerResolver() is IBattleChara dp)
                target = dp;

            var canUseSelf = NIN.MudraSigns.Contains(outAct)
                ? target is not null && target.IsHostile()
                : ActionManager.CanUseActionOnTarget(outAct, Player.GameObject);

            var blockedSelfBuffs = GetCooldown(outAct).CooldownTotal >= 5;

            if (cfg.InCombatOnly && NotInCombat && !CombatBypass && !ExternalControlActive &&
                !(canUseSelf && cfg.BypassBuffs && !blockedSelfBuffs))
                return false;

            if (target is null && !canUseSelf)
                return false;

            var areaTargeted = ActionSheet.TryGetValue(outAct, out var s) && s.TargetArea;
            var canUseTarget = target is not null && ActionManager.CanUseActionOnTarget(outAct, target.GameObject());

            var acRangeCheck = ActionManager.GetActionInRangeOrLoS(outAct, player.GameObject(), target is null ? player.GameObject() : target.GameObject());
            var inRange = acRangeCheck is 0 or 565 || canUseSelf;

            var canUse = (canUseSelf || canUseTarget || areaTargeted) && outAct.ActionAttackType() is { } type && ((type is ActionAttackType.Ability && AnimationLock <= cfg.QueueWindow) || (type is not ActionAttackType.Ability && RemainingGCD <= cfg.QueueWindow));
            // A friendly-only action can resolve out of a DAMAGE preset. IsHeal is a property of
            // the PRESET, not of whatever InvokeCombo actually returned, so a phantom cure fired
            // from a DPS combo arrived here flagged as damage: the DPS branch below then slammed
            // the hard target onto the enemy immediately before the cast, and the cure died on an
            // invalid target. Jobs carrying their own healing presets (RDM, SMN, the healers) have
            // a heal-flagged path that targets friendly correctly, which is exactly why phantom
            // healing worked there and never worked on Black Mage or any other pure-DPS job.
            //
            // Derive it from the resolved action instead: if the action can be used on us but NOT
            // on the current (hostile) target, and it is not ground-targeted, it is a friendly
            // action regardless of which preset emitted it. canUseSelf / canUseTarget /
            // areaTargeted are all computed above, so this costs nothing extra.
            var resolvedFriendlyOnly = canUseSelf && !canUseTarget && !areaTargeted;
            var isHeal = attributes.AutoAction!.IsHeal || resolvedFriendlyOnly;

            // Fork (1.0.4.277): the shared out-of-combat press gate. A hostile-only
            // action (attack, gap-close, dump aimed at an enemy - the Shield Charge
            // overcap dash of the 2026-10-04 report) waits for combat even with
            // quest/FATE bypass; prepull buffs, heals, raises and ground-targeted
            // actions keep their out-of-combat behavior. Without this, standing in
            // the field the rotation hard-targeted a FATE mob, pressed the pre-pull
            // chain and started the whole pull with no player input.
            //
            // Fork (1.0.4.278): out of combat, a damage preset does not react. A
            // friendly-only action resolved from a damage preset (the Kerachole/
            // Druochole Addersgall overcap dumps, Eukrasia chains, Physis and
            // shields of the 2026-10-04 Sage report) also waits for combat: with
            // nothing to heal there is nothing for the rotation to do. Heal presets
            // keep their need-gated out-of-combat behavior, and the plugin's own
            // BypassBuffs prepull class (self-usable, recast under 5s: tank
            // stances) keeps firing. OutOfCombatGateHarness pins the semantics.
            //
            // Fork (1.0.4.324): while another plugin drives the rotation at a hostile
            // target (Henchman's hunt mark in Manual mode), the opener's self-buffs -
            // Machinist's Reassemble before the first shot - are part of the pull it is
            // starting and fire too; refusing them left the pull waiting forever.
            if (NotInCombat && ActionSheet.TryGetValue(outAct, out var gateRow) && !OutOfCombatGate.MayFire(gateRow.CanTargetHostile, gateRow.CanTargetSelf, gateRow.TargetArea,
                    attributes.AutoAction!.IsHeal,
                    canUseSelf && cfg.BypassBuffs && !blockedSelfBuffs,
                    UserAllowsOutOfCombatAttacks,
                    OutOfCombatGate.ExternalPullAtHostile(ExternalControlActive, target is not null && target.IsHostile(), target is null ? float.MaxValue : GetTargetDistance(target))))
                return false;

            // 1.0.4.281: the DPS hard-target write follows the user's out-of-combat attack settings;
            // the healer hard-target write (and any friendly-only resolution) stays combat-only.
            if (target is not null && !fellBack && OutOfCombatGate.MayWriteTarget(!NotInCombat, !isHeal && UserAllowsOutOfCombatAttacks))
            {
                if ((!isHeal && cfg.DPSSettings.DPSAlwaysHardTarget && mode is not DPSRotationMode.Manual) || (isHeal && cfg.HealerSettings.HealerAlwaysHardTarget && mode is not HealerRotationMode.Manual))
                    Svc.Targets.Target = target;
            }

            var castTime = ActionManager.GetAdjustedCastTime(ActionType.Action, outAct);
            bool orbwalking = cfg.OrbwalkerIntegration && OrbwalkerIPC.CanOrbwalk;

            // Diagnostic: friendly-only actions (phantom cures) that reach here but never fire.
            // Prints every gate between this point and UseAction so the blocking one is named
            // rather than guessed. Throttled; only for friendly resolutions.
            if (resolvedFriendlyOnly && (DateTime.Now - _friendlyDiagLast).TotalSeconds >= 5)
            {
                _friendlyDiagLast = DateTime.Now;
                Svc.Log.Debug($"[FriendlyDiag] act={outAct.ActionName()} ({outAct}) inCombat={!NotInCombat} " +
                    $"castTime={castTime} timeMoving={TimeMoving.TotalMilliseconds}ms leeway={Service.Configuration.MovementLeeway} orbwalk={orbwalking} " +
                    $"=> movementBail={(TimeMoving.TotalMilliseconds > 0 && castTime > 0 && !orbwalking)} | " +
                    $"canUse={canUse} inRange={inRange} rangeCheck={acRangeCheck} canUseSelf={canUseSelf} canUseTarget={canUseTarget} " +
                    $"areaTargeted={areaTargeted} attackType={outAct.ActionAttackType()} animLock={AnimationLock} remainingGCD={RemainingGCD} queueWindow={cfg.QueueWindow} " +
                    $"queuedActionId={ActionManager.Instance()->QueuedActionId}");
            }

            if (MovementBlocksCastStart(castTime, orbwalking))
                return false;

            // Fork (Fight Brain 1a): the forecast-aware cast gate, SHADOW - logs, never blocks.
            FightBrain.ShadowCastGate(castTime, outAct);

            if (canUse && (inRange || areaTargeted))
            {
                WouldLikeToGroundTarget = areaTargeted;
                if (changed && target is not null)
                    Svc.Log.Debug($"Updated target to {target.Name} for {replacedWith.ActionName()}");
                // Friendly-only resolutions bypass ActionChanging: handing the hook `gameAct`
                // makes it re-derive the action from the pressed damage button, which cannot be
                // relied on to reproduce a content-specific replacement like a phantom cure.
                // The mandragora hold's single-target swap is sent as itself too: the button would
                // re-derive the held pick.
                var actToSend = Service.Configuration.ActionChanging && !resolvedFriendlyOnly && !mandragoraSwapped
                    ? gameAct
                    : outAct;
                // One owner per raidwide (2026-10-19 report): same stand-down as the AoE path -
                // the timed lock or a committed cast's live HoT owns the AoE HoT heal.
                if (isHeal && TimedRegenGate.Owned && IsTimedRegenAction(outAct))
                    return false;
                var ret = ActionManager.Instance()->UseAction(ActionType.Action, actToSend, targetId);
                WouldLikeToGroundTarget = false;
                if (ret && isHeal && IsTimedRegenAction(outAct))
                    TimedRegenGate.MarkCast(TimeSpan.FromSeconds(castTime / 1000f + 15f));

                if (NIN.MudraSigns.Contains(outAct))
                    _lockedST = true;
                else
                    _lockedST = false;

                return true;
            }

            return false;
        }

        /// <summary> Shared cast gate for ExecuteST, ExecuteAoE and the heal path: a cast cannot start while the character is moving (unless orbwalking). </summary>
        private static bool MovementBlocksCastStart(float castTime, bool orbwalking) =>
            castTime > 0f && TimeMoving.TotalMilliseconds > 0 && !orbwalking;

        /// <summary>True when <paramref name="act"/> resolves to the job's timed raidwide AoE regen
        ///     (WHM Medica II/III, AST Aspected Helios/Helios Conjunction). The TimedRegenGate uses
        ///     it to keep one owner per raidwide across the lock, the combo feature and the generic
        ///     heal paths (2026-10-19 report).</summary>
        private static bool IsTimedRegenAction(uint act) => Player.Job switch
        {
            Job.WHM => Combos.PvE.WHM.IsTimedRegenHot(act),
            Job.AST => Combos.PvE.AST.IsTimedRegenHot(act),
            _ => false,
        };

        private static bool SwitchOnDChole(PresetStorage.PresetData attributes, uint outAct, ref IBattleChara? newtarget)
        {
            if (outAct is SGE.Druochole && !attributes.AutoAction!.IsHeal)
            {
                if (GetPartyMembers()
                    .Where(x => !x.BattleChara.IsDead &&
                                x.BattleChara.IsTargetable &&
                                GetTargetDistance(x.BattleChara) <= QueryRange &&
                                IsInLineOfSight(x.BattleChara))
                    .OrderBy(x => GetTargetHPPercent(x.BattleChara))
                    .Select(x => x.BattleChara)
                    .TryGetFirst(out newtarget))
                {
                    return true;
                }
            }

            return false;
        }

        public static uint InvokeCombo(Preset preset, PresetStorage.PresetData attributes, ref uint originalAct, IGameObject? optionalTarget = null)
        {
            if (attributes.ReplaceSkill is null) return originalAct;
            var outAct = attributes.ReplaceSkill.ActionIDs.FirstOrDefault();
            var customReplaceType = CustomActionHelper.GetTypeByAttribute(attributes.AutoAction!);
            var customReplaced = CustomActionHelper.CustomActionEnabled(customReplaceType);
            var customCombo = Service.ActionReplacer.CustomCombos.FirstOrDefault(x => x.Preset == preset);
            foreach (var act in attributes.ReplaceSkill.ActionIDs)
            {
                var actToCheck = customReplaced ? CustomActionHelper.GetActionId(customReplaceType) : act;

                if (customCombo != null)
                {
                    if (customCombo.TryInvoke(actToCheck, out var changedAct, optionalTarget))
                    {
                        originalAct = actToCheck;
                        outAct = changedAct;
                        Service.ActionReplacer.LastActionInvokeFor[actToCheck] = outAct;
                        break;
                    }
                }
            }

            return outAct;
        }
    }

    public class DPSTargeting
    {
        // Fork (1.0.4.241): internal so AutoRotationHelper's boss-mod targeting gate can
        // validate the BMR-suggested actor through the exact same enemy filter the
        // dropdown getters use. No behavior change.
        internal static bool Query(IBattleChara chara) =>
            !chara.IsDead &&
            GetTargetCurrentHP(chara, true) > 0 &&
            chara.IsTargetable &&
            chara.IsHostile() &&
            (!OutOfCombatGate.IsTrainingDummy(chara.NameId) || ExternalControlDecision.MayTarget(chara.NameId)) &&
            IsInRange(chara, InBossEncounter() && cfg.DPSSettings.IgnoreRangeInBoss ? 50f : cfg.DPSSettings.MaxDistance) &&
            GetTargetHeightDifference(chara) <= (InBossEncounter() && cfg.DPSSettings.IgnoreRangeInBoss ? 100f : cfg.DPSSettings.MaxDistance) &&
            !chara.IsInvincible &&
            !Service.Configuration.IgnoredNPCs.ContainsKey(chara.BaseId) &&
            ((cfg.DPSSettings.OnlyAttackInCombat && chara.Struct()->InCombat) || !cfg.DPSSettings.OnlyAttackInCombat) &&
            IsInLineOfSight(chara);

        /// <summary> Every enemy that passes the standard filter and is not status-immune, before any priority narrowing. </summary>
        private static List<IBattleChara> ValidTargets() =>
            Svc.Objects.GetBattleCharas()
                .Where(Query)
                .Where(target => BossModTargetingGate.IsTargetUsable(
                    baseUsable: true,
                    statusDamageImmune: Combos.PvE.BST.IsCrucibleDamageImmune(target)))
                .ToList();

        /// <summary>
        ///     Fork (1.0.4.258): the enemy to hit when the chosen one is out of range of <paramref name="action"/>:
        ///     among every valid enemy (Crucible exclusions kept, priority narrowing dropped) the action can
        ///     reach, those the mode / kill order would allow first, then the nearest. Null when none is in reach.
        /// </summary>
        internal static IBattleChara? InRangeFallback(uint action, IBattleChara? selected, DpsTargetStability? hold = null)
        {
            var preferred = new HashSet<ulong>(BaseSelection.Select(x => x.GameObjectId));
            var pool = Combos.PvE.BST.SafeCrucibleTargets(ValidTargets());
            var candidates = new List<RangeFallbackGate.Candidate<IBattleChara>>(pool.Count);
            foreach (var x in pool)
                candidates.Add(new(x, Reaches(action, x), GetTargetDistance(x), preferred.Contains(x.GameObjectId)));

            var pick = RangeFallbackGate.PickInRange(selected, candidates);
            if (hold is null)
                return pick;

            // Fork (1.0.4.283): the enemy a press is redirected to is held (same floor and, since 1.0.4.301, same
            // stickiness as the DPS pick) while it stays reachable, instead of being re-picked (nearest, kill order)
            // from scratch every press.
            var pickId = pick?.GameObjectId ?? 0;
            var r = hold.Resolve(
                pickId,
                Environment.TickCount64,
                id => candidates.Any(c => c.Reachable && c.Enemy.GameObjectId == id && !ReferenceEquals(c.Enemy, selected)));
            if (r.Id == pickId)
                return pick;

            foreach (var c in candidates)
                if (c.Enemy.GameObjectId == r.Id)
                    return c.Enemy;

            return pick;
        }

        /// <summary> The action is in range of <paramref name="enemy"/> (line of sight included) and can be used on it: what ExecuteST / ExecuteAoE require before they press it. </summary>
        internal static bool Reaches(uint action, IBattleChara enemy)
        {
            if (LocalPlayer is not { } player)
                return false;

            var rc = ActionManager.GetActionInRangeOrLoS(action, player.GameObject(), enemy.GameObject());
            return rc is 0 or 565 && ActionManager.CanUseActionOnTarget(action, enemy.GameObject());
        }

        public static IEnumerable<IBattleChara> BaseSelection => BaseSelectionCore(applyReflectSkipFilter: true);

        // Fork (1.0.4.315): the same priority pipeline minus this tick's reflect-skip filter - the
        // detector's view, and the detector's alone. EnemyHasReflectPenalty() must count carriers
        // over a set the skip's own output cannot shrink (harness Group 7): a filtered count
        // disarms an armed skip on the next tick and hands the carrier back to the picker.
        internal static IEnumerable<IBattleChara> BaseSelectionUnfiltered => BaseSelectionCore(applyReflectSkipFilter: false);

        private static IEnumerable<IBattleChara> BaseSelectionCore(bool applyReflectSkipFilter)
        {
            var validTargets = ValidTargets();

            if (cfg.DPSSettings.FATEPriority || cfg.DPSSettings.QuestPriority)
            {
                bool playerInFate = cfg.DPSSettings.FATEPriority && InFATE();

                var priorityMatches = validTargets
                    .Where(x =>
                        (playerInFate && x.Struct()->FateId != 0) ||
                        (cfg.DPSSettings.QuestPriority && IsQuestMob(x)))
                    .ToList();

                if (priorityMatches.Count > 0)
                    validTargets = priorityMatches;
            }

            if (cfg.DPSSettings.TreasureHuntPriority)
                validTargets = RestrictToTreasureHuntKillOrder(validTargets);

            // Fork: Beastmaster in the Crucible of the Unbroken (no eggs / morphos, stances last, priority adds, paired kills).
            if (Combos.PvE.BST.CrucibleTargetingActive)
                validTargets = Combos.PvE.BST.RestrictCrucibleTargets(validTargets);

            // Fork (1.0.4.314): the FATE-grind reflect skip - while an external controller drives
            // the rotation inside a FATE, this tick's skipped reflect carriers are not picked;
            // the kill goes to the rest of the pack first. The full stop (manual play, forays,
            // the whole pack reflecting) never arms the skip. Picker view only: the detector
            // counts BaseSelectionUnfiltered, never this (1.0.4.315).
            if (applyReflectSkipFilter && ReflectSkipActive)
                validTargets = validTargets.Where(x => !ReflectSkipContains(x.GameObjectId)).ToList();

            return validTargets;
        }

        private static List<IBattleChara> RestrictToTreasureHuntKillOrder(List<IBattleChara> targets)
        {
            var minOrder = 0;
            List<IBattleChara>? atMinOrder = null;

            foreach (var target in targets)
            {
                var order = GetTreasureHuntOrder(target);
                if (order == 0)
                    continue;

                if (minOrder == 0 || order < minOrder)
                {
                    minOrder = order;
                    atMinOrder ??= new List<IBattleChara>(targets.Count);
                    atMinOrder.Clear();
                    atMinOrder.Add(target);
                }
                else if (order == minOrder)
                {
                    atMinOrder!.Add(target);
                }
            }

            return minOrder == 0 ? targets : atMinOrder!;
        }

        public static bool IsCombatPriority(IBattleChara x)
        {
            if (!cfg.DPSSettings.PreferNonCombat) return true;
            bool inCombat = cfg.DPSSettings.PreferNonCombat && !x.Struct()->InCombat;
            return inCombat;
        }

        public static IBattleChara? GetTankTarget()
        {
            var tank = GetPartyMembers().FirstOrDefault(x => x.BattleChara?.GetRole() == CombatRole.Tank ||
                x.BattleChara.HasStatus(1719, true) || // BLU Mighty Guard
                x.BattleChara.HasStatus(3615, true));  // Duty Support Gosetsu Tank Stance
            if (tank == null)
                return null;

            return ExternalControlHardTargetFilter(tank.BattleChara.TargetObject as IBattleChara);
        }

        public static IBattleChara? GetNearestTarget()
        {
            return BaseSelection
                .OrderByDescending(x => IsCombatPriority(x))
                .ThenBy(x => GetTargetDistance(x))
                .FirstOrDefault();
        }

        public static IBattleChara? GetFurthestTarget()
        {
            return BaseSelection
                .OrderByDescending(x => IsCombatPriority(x))
                .ThenByDescending(x => GetTargetDistance(x))
                .FirstOrDefault();
        }

        public static IBattleChara? GetLowestCurrentTarget()
        {
            return BaseSelection
                .OrderByDescending(x => IsCombatPriority(x))
                .ThenBy(x => GetTargetCurrentHP(x))
                .FirstOrDefault();
        }

        public static IBattleChara? GetHighestCurrentTarget()
        {
            return BaseSelection
                .OrderByDescending(x => IsCombatPriority(x))
                .ThenByDescending(x => GetTargetCurrentHP(x))
                .FirstOrDefault();
        }

        public static IBattleChara? GetLowestMaxTarget()
        {

            return BaseSelection
                .OrderByDescending(x => IsCombatPriority(x))
                .ThenBy(x => GetTargetMaxHP(x))
                .ThenBy(x => GetTargetHPPercent(x))
                .ThenBy(x => GetTargetDistance(x))
                .FirstOrDefault();
        }

        public static IBattleChara? GetHighestMaxTarget()
        {
            return BaseSelection
                .OrderByDescending(x => IsCombatPriority(x))
                .ThenByDescending(x => GetTargetMaxHP(x))
                .ThenBy(x => GetTargetHPPercent(x))
                .ThenBy(x => GetTargetDistance(x))
                .FirstOrDefault();
        }
    }

    public static class HealerTargeting
    {
        internal static IBattleChara? ManualTarget()
        {
            if (SimpleTarget.HardTarget is not { } t) return null;
            bool goodToHeal = t.IsFriendly() &&
                              (NeedsDoomTopUp(t) ||
                               GetTargetHPPercent(t) <=
                               (TargetHasExcog(t) ? cfg.HealerSettings.SingleTargetExcogHPP :
                                TargetHasRegen(t) ? cfg.HealerSettings.SingleTargetRegenHPP :
                                cfg.HealerSettings.SingleTargetHPP));
            if (goodToHeal && !t.IsHostile())
            {
                return t;
            }
            return null;
        }
        internal static IBattleChara? GetHighestCurrent()
        {
            if (GetPartyMembers().Count == 0) return Player.Object;
            return HealTargets().ThenByDescending(x => GetTargetHPPercent(x)).FirstOrDefault();
        }

        internal static IBattleChara? GetLowestCurrent()
        {
            if (GetPartyMembers().Count == 0) return Player.Object;
            return HealTargets().ThenBy(x => GetTargetHPPercent(x)).FirstOrDefault();
        }

        internal static IOrderedEnumerable<IBattleChara?> HealTargets()
        {
            return GetPartyMembers()
                .Where(x => !x.BattleChara.IsDead &&
                            x.BattleChara.IsTargetable &&
                            GetTargetDistance(x.BattleChara) <= QueryRange &&
                            !TargetHasImmortality(x.BattleChara) &&
                            !StatusCache.HasStatusInCacheList(StatusCache.DoNotHealStatuses, x.BattleChara) &&
                            (NeedsDoomTopUp(x.BattleChara) ||
                             GetTargetHPPercent(x.BattleChara, cfg.HealerSettings.IncludeShields) <=
                             (TargetHasExcog(x.BattleChara) ? cfg.HealerSettings.SingleTargetExcogHPP :
                                 TargetHasRegen(x.BattleChara) ? cfg.HealerSettings.SingleTargetRegenHPP :
                                 cfg.HealerSettings.SingleTargetHPP)) &&
                            IsInLineOfSight(x.BattleChara))
                .Select(x => x.BattleChara)
                .OrderByDescending(x => NeedsDoomTopUp(x))
                .ThenBy(x => TargetHasTrueInvuln(x));
        }

        internal static bool CanAoEHeal(uint outAct = 0)
        {
            int memberCount;
            try
            {
                memberCount = GetPartyMembers()
                    .Count(x => x.BattleChara is not null &&
                                !x.BattleChara.IsDead &&
                                x.BattleChara.IsTargetable &&
                                !x.IsOutOfPartyNPC &&
                                !StatusCache.HasStatusInCacheList(StatusCache.DoNotHealStatuses, x.BattleChara) &&
                                (outAct == 0
                                    ? GetTargetDistance(x.BattleChara) <= 20f
                                    : InActionRange(outAct, x.BattleChara)) &&
                                (NeedsDoomTopUp(x.BattleChara) ||
                                 AoEHealReachGate.IsActuallyBelowThreshold(
                                     GetTargetHPPercent(x.BattleChara, cfg.HealerSettings.IncludeShields),
                                     cfg.HealerSettings.AoETargetHPP)));
            }
            catch (Exception ex)
            {
                // Fork (error reporting): was a silent catch - an AoE heal that never fires with no trace.
                memberCount = 0;
                Lalalazy.Telemetry.LalaTelemetry.Swallowed("autorot.aoe-heal-count", ex);
            }

            // Fork (1.0.4.335): "enough members actually below the threshold" — a member only
            // counts on a REAL deficit (IsActuallyBelowThreshold clamps near-full bars out, so a
            // threshold set to ~100 can no longer make a full party eligible), and the count
            // floor is 1: a configured target count of 0 would make this comparison
            // tautological (0 hurt members is "enough") and the rotation would press AoE heals
            // on a full party every GCD — the reported back-to-back Helios spam. A null count
            // keeps its current meaning: the AoE heal gate is off entirely.
            var needCount = cfg.HealerSettings.AoEHealTargetCount;
            return needCount is not null && memberCount >= Math.Max(1, needCount.Value);
        }

        private static bool TargetHasRegen(IBattleChara target)
        {
            return JobID switch
            {
                Job.AST => target.HasStatus(AST.Buffs.AspectedBenefic),
                Job.WHM => target.HasStatus(WHM.Buffs.Regen),
                _ => false,
            };
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static bool TargetHasExcog(IBattleChara target) =>
            target.HasStatus(SCH.Buffs.Excogitation, true);

        /// Used to skip the healing of tanks that are invuln but still receive damage
        private static bool TargetHasImmortality(IBattleChara target)
        {
            //if (target is null) return false;

            return target.Status(DRK.Buffs.LivingDead, true).RemainingTimeOrZero() >= 3 ||
                   target.Status(DRK.Buffs.WalkingDead, true).RemainingTimeOrZero() >= 5 ||
                   target.Status(WAR.Buffs.Holmgang, true).RemainingTimeOrZero() >= 5;
        }
        /// Used to de-prioritize (not skip) the healing of invuln tanks
        private static bool TargetHasTrueInvuln(IBattleChara target)
        {
            //if (target is null) return false;

            return target.Status(GNB.Buffs.Superbolide).RemainingTimeOrZero() >= 5 ||
                   target.Status(PLD.Buffs.HallowedGround).RemainingTimeOrZero() >= 5;
        }
    }

    public static class TankTargeting
    {
        public static IBattleChara? GetLowestCurrentTarget()
        {
            return DPSTargeting.BaseSelection
                .OrderByDescending(x => DPSTargeting.IsCombatPriority(x))
                .ThenByDescending(x => x.TargetObject?.GameObjectId != Player.Object?.GameObjectId)
                .ThenBy(x => GetTargetCurrentHP(x))
                .ThenBy(x => GetTargetHPPercent(x)).FirstOrDefault();
        }

        public static IBattleChara? GetHighestCurrentTarget()
        {
            return DPSTargeting.BaseSelection
                .OrderByDescending(x => DPSTargeting.IsCombatPriority(x))
                .ThenByDescending(x => x.TargetObject?.GameObjectId != Player.Object?.GameObjectId)
                .ThenByDescending(x => GetTargetCurrentHP(x))
                .ThenBy(x => GetTargetHPPercent(x)).FirstOrDefault();
        }

        public static IBattleChara? GetLowestMaxTarget()
        {
            var t = DPSTargeting.BaseSelection
                .OrderByDescending(x => DPSTargeting.IsCombatPriority(x))
                .ThenByDescending(x => x.TargetObject?.GameObjectId != Player.Object?.GameObjectId)
                .ThenBy(x => GetTargetMaxHP(x))
                .ThenBy(x => GetTargetHPPercent(x)).FirstOrDefault();

            return t;
        }

        public static IBattleChara? GetHighestMaxTarget()
        {
            return DPSTargeting.BaseSelection
                .OrderByDescending(x => DPSTargeting.IsCombatPriority(x))
                .ThenByDescending(x => x.TargetObject?.GameObjectId != Player.Object?.GameObjectId)
                .ThenByDescending(x => GetTargetMaxHP(x))
                .ThenBy(x => GetTargetHPPercent(x)).FirstOrDefault();
        }
    }
}
