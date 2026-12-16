using Dalamud.Game.Config;
using ECommons.DalamudServices;
using ECommons.Logging;
using ECommons.GameHelpers;
using RotationSolver.IPC;
using RotationSolver.Updaters;

namespace RotationSolver.Commands
{
	public static partial class RSCommands
	{
		public static string _stateString = "Off", _specialString = string.Empty;

		internal static string EntryString
		{
			get
			{
				if (DataCenter.SpecialType == SpecialCommandType.EndSpecial)
				{
					return _stateString;
				}

				var timeLeft = DataCenter.SpecialTimeLeft;
				return timeLeft < 0 ? _stateString : $"{_stateString} - {_specialString}: {timeLeft:F2}s";
			}
		}

		private static string _lastToastMessage = string.Empty;

		private static void UpdateToast()
		{
			if (!Service.Config.ShowInfoOnToast)
			{
				return;
			}

			string currentMessage = $" {EntryString}";
			if (currentMessage == _lastToastMessage)
			{
				return;
			}

			Svc.Toasts.ShowQuest(currentMessage, new Dalamud.Game.Gui.Toast.QuestToastOptions
			{
				IconId = 101,
			});

			_lastToastMessage = currentMessage;
		}

		public static void DoStateCommandType(StateCommandType stateType, int index = -1)
		{
			DoOneCommandType((type, role) => type.ToStateString(role), role =>
			{
				if (!DataCenter.State && stateType != StateCommandType.Off && !DataCenter.IsPvP)
				{
					// Silently ignore — PvP Solver only activates in PvP zones.
					return stateType;
				}

				// PvP-only: force PvP state when toggling on in PvP
				if (!DataCenter.State && DataCenter.IsPvP)
				{
					stateType = StateCommandType.PvP;
				}

				if (DataCenter.State)
				{
					stateType = AdjustStateType(stateType, ref index);
				}
				UpdateState(stateType, role);

				if (DataCenter.State && !DataCenter.AutoFaceTargetOnActionSetting() && DataCenter.MoveModeSetting() == 1)
				{
					Svc.GameConfig.UiControl.Set(UiControlOption.AutoFaceTargetOnAction.ToString(), 1);
				}
				return stateType;
			}
			, stateType == StateCommandType.Off);
		}

		private static StateCommandType AdjustStateType(StateCommandType stateType, ref int index)
		{
			if (DataCenter.IsInDutyReplay())
			{
				return StateCommandType.Off;
			}

			// PvP-only: one state � PvP (on) or Off
			return StateCommandType.Off;
		}

		// PvP-only: all cycle methods toggle between Off and PvP
		public static void CycleStateManualAuto()
		{
			if (!DataCenter.State)
				DoStateCommandType(StateCommandType.PvP);
			else
				DoStateCommandType(StateCommandType.Off);
		}

		public static void CycleStateAuto()
		{
			if (!DataCenter.State)
				DoStateCommandType(StateCommandType.PvP);
			else
				DoStateCommandType(StateCommandType.Off);
		}

		public static void CycleStateManual()
		{
			if (!DataCenter.State)
				DoStateCommandType(StateCommandType.PvP);
			else
				DoStateCommandType(StateCommandType.Off);
		}

		public static void CycleStateWithAllTargetTypes()
		{
			if (!DataCenter.State)
				DoStateCommandType(StateCommandType.PvP);
			else
				DoStateCommandType(StateCommandType.Off);
		}

		public static void CycleStateWithOneTargetTypes()
		{
			if (!DataCenter.State)
				DoStateCommandType(StateCommandType.PvP);
			else
				DoStateCommandType(StateCommandType.Off);
		}

		private static void UpdateTargetingIndex(ref int index)
		{
			int count = Service.Config.TargetingTypes.Count;
			if (count == 0)
			{
				index = 0;
				Service.Config.TargetingIndex = 0;
				return;
			}

			if (index == -1)
			{
				index = Service.Config.TargetingIndex + 1;
			}
			index = ((index % count) + count) % count;
			Service.Config.TargetingIndex = index;
		}

		public static void UpdateState(StateCommandType stateType, JobRole role)
		{
			PluginLog.Information($"UpdateState: {stateType} (state was {(DataCenter.State ? "on" : "off")})");

			if (stateType != StateCommandType.Off && DataCenter.IsInDutyReplay())
			{
				stateType = StateCommandType.Off;
			}

			if (stateType == StateCommandType.PvP && !DataCenter.IsPvP)
			{
				// Silently ignore — PvP Solver only activates in PvP zones.
				return;
			}

			switch (stateType)
			{
				case StateCommandType.Off:
					DataCenter.State = false;
					DataCenter.IsManual = false;
					DataCenter.IsTargetOnly = false;
					DataCenter.IsPvPStateEnabled = false;
					DataCenter.ResetAllRecords();
					ActionUpdater.NextAction = ActionUpdater.NextGCDAction = null;
					DataCenter.TargetingTypeOverride = null;
					if (Service.Config.ShowToggledSettingInChat) { Svc.Chat.Print($"Targeting : Off"); }
					break;

				case StateCommandType.Auto:
					DataCenter.State = true;
					DataCenter.IsManual = false;
					DataCenter.IsTargetOnly = false;
					DataCenter.IsPvPStateEnabled = false;
					ActionUpdater.AutoCancelTick = 0;
					DataCenter.TargetingTypeOverride = null;
					if (Service.Config.ShowToggledSettingInChat) { Svc.Chat.Print($"Auto Targeting : {DataCenter.TargetingType}"); }
					break;

				case StateCommandType.TargetOnly:
					DataCenter.State = true;
					DataCenter.IsManual = false;
					DataCenter.IsTargetOnly = true;
					DataCenter.IsPvPStateEnabled = false;
					ActionUpdater.AutoCancelTick = 0;
					DataCenter.TargetingTypeOverride = null;
					if (Service.Config.ShowToggledSettingInChat) { Svc.Chat.Print($"Auto Targeting Only : {DataCenter.TargetingType}"); }
					break;

				case StateCommandType.Manual:
					DataCenter.State = true;
					DataCenter.IsManual = true;
					DataCenter.IsTargetOnly = false;
					DataCenter.IsPvPStateEnabled = false;
					ActionUpdater.AutoCancelTick = 0;
					DataCenter.TargetingTypeOverride = null;
					if (Service.Config.ShowToggledSettingInChat) { Svc.Chat.Print($"Targeting : Manual"); }
					break;

				case StateCommandType.PvP:
					DataCenter.State = true;
					DataCenter.IsManual = false;
					DataCenter.IsTargetOnly = false;
					DataCenter.IsPvPStateEnabled = true;
					ActionUpdater.AutoCancelTick = 0;
					DataCenter.TargetingTypeOverride = null;
					if (Service.Config.ShowToggledSettingInChat) { Svc.Chat.Print($"Targeting : PvP"); }
					break;
			}

			_stateString = stateType.ToStateString(role);
			UpdateToast();
		}

		public static void DoSpecialCommandType(SpecialCommandType specialType, bool sayout = true)
		{
			DoOneCommandType((type, role) => type.ToSpecialString(role), role =>
			{
				_specialString = specialType.ToSpecialString(role);
				DataCenter.SpecialType = specialType;
				if (sayout)
				{
					UpdateToast();
				}

				return specialType;
			}
			, specialType == SpecialCommandType.EndSpecial);
		}

		private static void DoOneCommandType<T>(Func<T, JobRole, string> sayout, Func<JobRole, T> doingSomething, bool allowWithoutPlayer = false)
			where T : struct, Enum
		{
			JobRole role = Player.Object?.ClassJob.Value.GetJobRole() ?? JobRole.None;

			if (role == JobRole.None)
			{
				if (!allowWithoutPlayer)
				{
					PluginLog.Information("DoOneCommandType: no player or job role, command ignored");
					return;
				}

				role = DataCenter.Role;
			}

			_ = doingSomething(role);
		}
	}
}