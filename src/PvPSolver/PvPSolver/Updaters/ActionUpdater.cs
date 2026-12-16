using Dalamud.Game.ClientState.Conditions;
using Dalamud.Game.ClientState.Objects.SubKinds;
using ECommons.DalamudServices;
using ECommons.EzIpcManager;
using ECommons.GameHelpers;
using ECommons.Logging;
using FFXIVClientStructs.FFXIV.Client.Game;
using RotationSolver.Commands;

namespace RotationSolver.Updaters;

internal static class ActionUpdater
{
	internal static long AutoCancelTick { get; set; }

	static ActionUpdater()
	{
		_ = EzIPC.Init(typeof(ActionUpdater), "PvPSolver.ActionUpdater");
	}

	[EzIPCEvent] public static Action<uint> NextGCDActionChanged = delegate { };
	[EzIPCEvent] public static Action<uint> NextActionChanged = delegate { };

	private static IAction? _nextAction;
	internal static IAction? NextAction
	{
		get => _nextAction;
		set
		{
			if (_nextAction != value)
			{
				_nextAction = value;
				NextActionChanged?.Invoke(_nextAction?.ID ?? 0);
			}
		}
	}

	private static IBaseAction? _nextGCDAction;
	internal static IBaseAction? NextGCDAction
	{
		get => _nextGCDAction;
		set
		{
			if (_nextGCDAction != value)
			{
				_nextGCDAction = value;
				NextGCDActionChanged?.Invoke(_nextGCDAction?.AdjustedID ?? 0);
			}
		}
	}

	internal static void ClearNextAction()
	{
		SetAction(0);
		NextAction = NextGCDAction = null;
	}

	internal static void UpdateNextAction()
	{
		IPlayerCharacter? localPlayer = Player.Object;
		ICustomRotation? customRotation = DataCenter.CurrentRotation;

		try
		{
			if (localPlayer != null && customRotation != null
				&& customRotation.TryInvoke(out IAction? newAction, out IAction? gcdAction))
			{
				NextAction = newAction;
				NextGCDAction = gcdAction as IBaseAction;
				return;
			}
		}
		catch (Exception ex)
		{
			LogError("Failed to update the next action in the rotation", ex);
		}

		NextAction = NextGCDAction = null;
	}

	internal static void UpdateCombatInfo()
	{
		var now = Environment.TickCount64;
		SetAction(NextGCDAction?.AdjustedID ?? 0);
		UpdateCombatTime(now);
		UpdateMoving(now);
		UpdateLifetime(now);
		UpdateMPTimer(DateTime.Now); // fork-only BLM MP timer stays on wall clock (fork-specific code, not upstream)
	}

	private static uint actionOverride = 0;
	private static void SetAction(uint id)
	{
		actionOverride = id;
	}

	private static long _startCombatTick;
	private static void UpdateCombatTime(long now)
	{
		bool lastInCombat = DataCenter.InCombat;
		DataCenter.InCombat = Svc.Condition[ConditionFlag.InCombat];

		if (!lastInCombat && DataCenter.InCombat)
		{
			_startCombatTick = now;
		}
		else if (lastInCombat && !DataCenter.InCombat)
		{
			_startCombatTick = 0;

			if (Service.Config.AutoOffAfterCombat)
			{
				AutoCancelTick = now + (long)(Service.Config.AutoOffAfterCombatTime * 1000f);
			}
		}

		DataCenter.CombatTimeRaw = _startCombatTick == 0
			? 0
			: Math.Max(0, (now - _startCombatTick) * 0.001f);
	}

	private static bool _lastIsMoving = false;
	private static long _startMovingTick = Environment.TickCount64;
	private static long _stopMovingTick = Environment.TickCount64 - 10000;
	private static void UpdateMoving(long now)
	{
		if (_lastIsMoving && !DataCenter.IsMoving)
		{
			_stopMovingTick = now;
		}
		else if (DataCenter.IsMoving && !_lastIsMoving)
		{
			_startMovingTick = now;
		}

		DataCenter.StopMovingRaw = DataCenter.IsMoving
			? 0
			: Math.Min(10, (now - _stopMovingTick) * 0.001f);

		DataCenter.MovingRaw = DataCenter.IsMoving
			? Math.Min(10, (now - _startMovingTick) * 0.001f)
			: 0;

		_lastIsMoving = DataCenter.IsMoving;
	}

	private static long _startDeadTick = Environment.TickCount64 - 10000;
	private static long _startAliveTick = Environment.TickCount64;
	private static bool _isDead = true;
	public static void UpdateLifetime(long now)
	{
		var player = Player.Object;
		if (player == null)
		{
			DataCenter.DeadTimeRaw = 0;
			DataCenter.AliveTimeRaw = 0;
			return;
		}

		bool lastDead = _isDead;
		_isDead = player.IsDead;

		if (Svc.Condition[ConditionFlag.BetweenAreas])
		{
			_startAliveTick = now;
		}
		switch (lastDead)
		{
			case true when !_isDead:
				_startAliveTick = now;
				break;
			case false when _isDead:
				_startDeadTick = now;
				break;
		}

		DataCenter.DeadTimeRaw = _isDead
			? Math.Min(10, (now - _startDeadTick) * 0.001f)
			: 0;

		DataCenter.AliveTimeRaw = _isDead
			? 0
			: Math.Min(10, (now - _startAliveTick) * 0.001f);
	}

	private static uint _lastMP = 0;
	private static DateTime _lastMPUpdate = DateTime.Now;

	internal static float MPUpdateElapsed => (float)((DateTime.Now - _lastMPUpdate).TotalSeconds % 3);

	private static void UpdateMPTimer(DateTime now)
	{
		if (Player.Object == null)
		{
			return;
		}

		if (Player.Object.ClassJob.RowId != (uint)ECommons.ExcelServices.Job.BLM)
		{
			return;
		}

		if (StatusHelper.PlayerHasStatus(true, StatusID.LucidDreaming))
		{
			return;
		}

		if (_lastMP < Player.Object.CurrentMp)
		{
			_lastMPUpdate = now;
		}
		_lastMP = Player.Object.CurrentMp;
	}

	internal static bool CanDoAction()
	{
		// In Target-Only mode we never perform actions.
		if (DataCenter.IsTargetOnly)
		{
			return false;
		}

		var player = Player.Object;
		if (player == null || player.CurrentHp == 0)
		{
			return false;
		}

		bool isPvPPurifyNeeded = DataCenter.IsPvP && StatusHelper.PlayerHasStatus(false, StatusHelper.PurifyPvPStatuses);
		if (!isPvPPurifyNeeded && IsPlayerOccupied())
		{
			return false;
		}

		if (PlayerHasLockActions())
		{
			return false;
		}

		if (NextAction == null)
		{
			return false;
		}

		// Skip when casting
		if (player.IsCasting && (player.TotalCastTime - player.CurrentCastTime) > DataCenter.CalculatedActionAhead)
		{
			return false;
		}

		if (DataCenter.AnimationLock > 0f)
		{
			return false;
		}

		// GCD
		return RSCommands.CanDoAnAction(ActionHelper.CanUseGCD);
	}

	internal static bool PlayerHasLockActions()
	{
		if (Player.Object == null)
		{
			return false;
		}

		// Status-lock detection stays a PvE-only gate in this fork.
		if (DataCenter.IsPvP)
		{
			return false;
		}

		float minRemaining = 1 + DataCenter.DefaultGCDRemain;
		foreach (ref readonly var status in Player.Object.GetStatuses())
		{
			if (StatusHelper.LocksActions(status, minRemaining))
			{
				return true;
			}
		}
		return false;
	}

	private unsafe static bool IsPlayerOccupied()
	{
		if (Svc.Objects.LocalPlayer?.IsTargetable != true)
		{
			return true;
		}

		if (Svc.Condition[ConditionFlag.OccupiedInQuestEvent]
			|| Svc.Condition[ConditionFlag.OccupiedInCutSceneEvent]
			|| Svc.Condition[ConditionFlag.Occupied33]
			|| Svc.Condition[ConditionFlag.Occupied38]
			|| Svc.Condition[ConditionFlag.Jumping61]
			|| Svc.Condition[ConditionFlag.BetweenAreas]
			|| Svc.Condition[ConditionFlag.BetweenAreas51]
			|| Svc.Condition[ConditionFlag.Mounted]
			|| Svc.Condition[ConditionFlag.SufferingStatusAffliction2]
			|| Svc.Condition[ConditionFlag.RolePlaying]
			|| Svc.Condition[ConditionFlag.InFlight]
			|| Svc.Condition[ConditionFlag.Diving]
			|| Svc.Condition[ConditionFlag.Swimming]
			|| Svc.Condition[ConditionFlag.Unconscious]
			|| Svc.Condition[ConditionFlag.InThisState89] // frog state in Tower of Babil
			|| Svc.Condition[ConditionFlag.MeldingMateria])
		{
			return true;
		}

		ActionManager* am = ActionManager.Instance();
		if (am != null
			&& am->ActionQueued
			&& NextAction != null
			&& am->QueuedActionId != NextAction.AdjustedID)
		{
			return true;
		}

		return false;
	}

	private static void LogError(string message, Exception ex)
	{
		BasicWarningHelper.AddSystemWarning($"{message} because: {ex.Message}");
		PluginLog.Error($"{message} because: {ex.Message}");
	}
}