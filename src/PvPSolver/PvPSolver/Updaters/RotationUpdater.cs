using ECommons.DalamudServices;
using ECommons.ExcelServices;
using ECommons.GameHelpers;
using ECommons.Logging;
using Lumina.Excel.Sheets;
using RotationSolver.Helpers;


namespace RotationSolver.Updaters;

internal static class RotationUpdater
{
	internal record CustomRotationGroup(Job JobId, Job[] ClassJobIds, Type[] Rotations);
	internal static SortedList<JobRole, CustomRotationGroup[]> CustomRotationsDict { get; private set; } = [];

	internal static Dictionary<Job, Dictionary<CombatType, List<ICustomRotation>>> CustomRotationsLookup { get; private set; } = [];

	internal static CustomRotationGroup[] CustomRotations { get; set; } = [];

	public static IAction[] CurrentRotationActions { get; private set; } = [];

	private sealed record FailedRotation(Job Job, CombatType CombatType, Type RotationType, Type[] GroupOrder);

	private static readonly List<FailedRotation> _failedRotations = [];
	private static long _failedRotationsRetryTick;
	private const long FailedRotationRetryMs = 5000;


	/// <summary>
	/// Loads custom rotation groups from the current assembly
	/// </summary>
	public static void LoadBuiltInRotations()
	{
		List<Assembly> assemblies = [typeof(RotationUpdater).Assembly];

		// Load-bearing wiring, deleted with the duty-rotation removal (shipped v0.1.2.23,
		// broken in every session from v0.1.2.26): without this call the assembly scan never
		// runs, CustomRotations stays empty and every rotation consumer (InitReferenceDict,
		// CurrentRotation selection) silently no-ops. Kept loud: an empty scan is an error.
		CustomRotations = LoadCustomRotationGroup(assemblies);
		PluginLog.Information($"LoadBuiltInRotations: found {CustomRotations.Length} rotation groups");
		if (CustomRotations.Length == 0)
		{
			PluginLog.Error("LoadBuiltInRotations: found 0 rotation groups - the rotation scan is broken, no rotation will load");
		}


		Dictionary<JobRole, List<CustomRotationGroup>> customRotationsGroupedByJobRole = [];
		foreach (CustomRotationGroup customRotationGroup in CustomRotations)
		{
			Job job = customRotationGroup.Rotations[0].GetType().GetCustomAttribute<JobsAttribute>()?.Jobs[0] ?? Job.ADV;
			JobRole jobRole = Svc.Data.GetExcelSheet<ClassJob>()!.GetRow((uint)job)!.GetJobRole();
			if (!customRotationsGroupedByJobRole.TryGetValue(jobRole, out List<CustomRotationGroup>? value))
			{
				value = [];
				customRotationsGroupedByJobRole[jobRole] = value;
			}
			value.Add(customRotationGroup);
		}

		CustomRotationsDict = [];
		foreach (KeyValuePair<JobRole, List<CustomRotationGroup>> kvp in customRotationsGroupedByJobRole)
		{
			List<CustomRotationGroup> customRotationGroups = kvp.Value;
			// Sort by JobId
			for (int i = 0; i < customRotationGroups.Count - 1; i++)
			{
				for (int j = i + 1; j < customRotationGroups.Count; j++)
				{
					if (customRotationGroups[i].JobId > customRotationGroups[j].JobId)
					{
						(customRotationGroups[j], customRotationGroups[i]) = (customRotationGroups[i], customRotationGroups[j]);
					}
				}
			}
			CustomRotationsDict[kvp.Key] = [.. customRotationGroups];
		}
	}


	private static CustomRotationGroup[] LoadCustomRotationGroup(List<Assembly> assemblies)
	{
		List<Type> rotationList = [];
		int totalTypes = 0;
		int icrCount = 0;
		int ctorCount = 0;

		foreach (Assembly assembly in assemblies)
		{
			foreach (Type type in TryGetTypes(assembly))
			{
				totalTypes++;
				bool implementsICustomRotation = false;
				foreach (var iface in type.GetInterfaces())
				{
					if (iface == typeof(ICustomRotation))
					{
						implementsICustomRotation = true;
						break;
					}
				}

				if (!implementsICustomRotation || type.IsAbstract || type.IsInterface)
				{
					continue;
				}

				icrCount++;

				if (type.GetConstructor(Type.EmptyTypes) == null)
				{
					PluginLog.Warning($"LoadCustomRotationGroup: type {type.Name} has no parameterless constructor");
					continue;
				}

				ctorCount++;
				rotationList.Add(type);
			}
		}

		PluginLog.Information($"LoadCustomRotationGroup: scanned {totalTypes} types, {icrCount} implement ICustomRotation, {ctorCount} have parameterless ctor");

		Dictionary<Job, List<Type>> rotationGroups = [];
		foreach (Type rotation in rotationList)
		{
			JobsAttribute? attr = rotation.GetCustomAttribute<JobsAttribute>();
			if (attr == null)
			{
				continue;
			}

			Job jobId = attr.Jobs[0];
			if (!rotationGroups.TryGetValue(jobId, out List<Type>? value))
			{
				value = [];
				rotationGroups.Add(jobId, value);
			}

			value.Add(rotation);
		}

		List<CustomRotationGroup> result = [];
		foreach (KeyValuePair<Job, List<Type>> kvp in rotationGroups)
		{
			Job jobId = kvp.Key;
			Type[] rotations = [.. kvp.Value];

			result.Add(new CustomRotationGroup(jobId, rotations[0].GetCustomAttribute<JobsAttribute>()!.Jobs,
				rotations));
		}

		CustomRotationsLookup = [];
		_failedRotations.Clear(); // CustomRotations aren't disposed or we'd want to loop through and dispose them
		return [.. result];
	}

	public static Type[] TryGetTypes(Assembly assembly)
	{
		try
		{
			return assembly.GetTypes();
		}
		catch (Exception ex)
		{
			PluginLog.Warning($"Failed to load the types from {assembly.FullName}: {ex.Message}");
			return [];
		}
	}

	public static IEnumerable<IGrouping<string, IAction>>? AllGroupedActions
		=> GroupActions([
			.. DataCenter.CurrentRotation?.AllActions ?? []]);

	public static IEnumerable<IGrouping<string, IAction>>? GroupActions(IEnumerable<IAction> actions)
	{
		if (actions == null)
		{
			return null;
		}

		Dictionary<string, List<IAction>> groups = [];
		foreach (IAction a in actions)
		{
			string key = string.Empty;
			if (a is IBaseAction act)
			{
				// Filter out special actions, usually related to encounter-specific mechanics
				if (act.Info.IsSpecialAction)
				{
					continue;
				}
				// Filter out Mount actions
				else if (act.Info.IsMountAction)
				{
					continue;
				}
				// Filter out anything but sprint for now
				else if (act.Info.IsSystemAction && act.AdjustedID != 3)
				{
					continue;
				}
				else if (!act.Info.IsOnSlot && act.ID != 14415 && act.ID != 14414)
				{
					key = string.Empty;
				}
				else if (act.Info.IsSystemAction)
				{
					key = "System Action";
				}
				else if (act.Action.IsRoleAction)
				{
					key = "Role Action";
				}
				else if (act.Info.IsPvPLimitBreak && DataCenter.IsPvP)
				{
					key = "PvP Limit Break";
				}
				else if (act.Info.IsLimitBreak && !DataCenter.IsPvP)
				{
					key = "Limit Break";
				}
				else
				{
					key = act.Info.IsRealGCD ? "GCD" : "oGCD";
					if (act.Setting.IsFriendly)
					{
						key += "-Friendly";
					}
					else
					{
						key += "-Attack";
					}
				}
			}

			// Always add to groups since we now have meaningful keys for all cases
			if (!groups.TryGetValue(key, out List<IAction>? list))
			{
				list = [];
				groups[key] = list;
			}
			list.Add(a);
		}

		// Sort groups by key
		List<string> sortedKeys = [.. groups.Keys];
		sortedKeys.Sort(StringComparer.Ordinal);

		List<IGrouping<string, IAction>> result = [];
		foreach (string key in sortedKeys)
		{
			result.Add(new SimpleGrouping<string, IAction>(key, groups[key]));
		}
		return result;
	}

	public static ICustomRotation[] GetRotations(Job playerJob, CombatType combatType)
	{
		if (Player.Object == null || CustomRotations.Length == 0)
		{
			return [];
		}

		if (!CustomRotationsLookup.TryGetValue(playerJob, out _))
		{
			InitReferenceDict(playerJob);
		}

		if (CustomRotationsLookup.TryGetValue(playerJob, out Dictionary<CombatType, List<ICustomRotation>>? validCustomRotations))
		{
			if (validCustomRotations.Count == 0)
			{
				PluginLog.Warning($"No valid rotations found for {playerJob}");
				return [];
			}

			if (validCustomRotations.TryGetValue(combatType, out List<ICustomRotation>? validCustomRotationsList))
			{
				return [.. validCustomRotationsList];
			}
		}

		return [];
	}

	private class SimpleGrouping<TKey, TElement>(TKey key, IEnumerable<TElement> elements) : IGrouping<TKey, TElement>
	{
		private readonly IEnumerable<TElement> _elements = elements;

		public TKey Key { get; } = key;
		public IEnumerator<TElement> GetEnumerator()
		{
			return _elements.GetEnumerator();
		}

		System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator()
		{
			return _elements.GetEnumerator();
		}
	}

	private static (Job Job, CombatType Type)? _lastNoRotationLogged;

	public static void UpdateRotation()
	{
		if (Player.Object == null || CustomRotations.Length == 0)
		{
			return;
		}

		// PvPSolver is PvP-only and ships no PvE rotations, so outside PvP the lookup below is
		// guaranteed to miss. The miss path nulls CurrentRotation, which permanently defeats the
		// unchanged-state guard further down - so this ran, and logged, on every framework tick for
		// the whole time the player was in PvE content. Bail before doing any of that. (Issue #3)
		if (!DataCenter.IsPvP)
		{
			if (DataCenter.CurrentRotation != null)
			{
				DataCenter.CurrentRotation = null;
				CurrentRotationActions = [];
			}

			return;
		}

		Job nowJob = Player.Job;
		CombatType curCombatType = CombatType.PvP;

		var recovered = RetryFailedRotations();
		if (!recovered && DataCenter.CurrentRotation?.Job == nowJob && DataCenter.CurrentRotation?.GetAttributes()?.Type == curCombatType)
		{
			return; // Nothing has changed, so we don't need to try and find a new rotation
		}

		if (!CustomRotationsLookup.TryGetValue(nowJob, out _))
		{
			InitReferenceDict(nowJob);
		}

		if (CustomRotationsLookup.TryGetValue(nowJob, out Dictionary<CombatType, List<ICustomRotation>>? validCustomRotations)) // Because default rotations exist, this *should* always have something; if not, no rotations
		{
			if (validCustomRotations.Count == 0) // We successfully got something, but we'll still check if there are any valid rotations
			{
				if (_lastNoRotationLogged != (nowJob, curCombatType))
				{
					_lastNoRotationLogged = (nowJob, curCombatType);
					PluginLog.Warning($"No valid rotations found for {nowJob}");
				}

				return;
			}

			if (validCustomRotations.TryGetValue(curCombatType, out List<ICustomRotation>? validCustomRotationsList)
				&& validCustomRotationsList.Count > 0)
			{
				string desiredRotationName = DataCenter.IsPvP ? Service.Config.PvPRotationChoice : Service.Config.RotationChoice;

				// Check if we have a matching rotation for the config, or use the first rotation which should be our default
				ICustomRotation rotation = validCustomRotationsList[0];
				foreach (var possibleRotation in validCustomRotationsList)
				{
					if (MatchesRotationName(possibleRotation.GetType(), desiredRotationName))
					{
						rotation = possibleRotation;
						break;
					}
				}

				//If the rotation has changed, perform a clear
				if (rotation != DataCenter.CurrentRotation)
				{
					ChangeRotation(rotation);
				}

				return;
			}
		}

		DataCenter.CurrentRotation = null;
		CurrentRotationActions = [];

		if (_lastNoRotationLogged != (nowJob, curCombatType))
		{
			_lastNoRotationLogged = (nowJob, curCombatType);
			PluginLog.Warning($"UpdateCustomRotation: no rotation found for job={nowJob} combatType={curCombatType}");
		}
	}

	public static void ChangeRotation(ICustomRotation rotation)
	{
		_lastNoRotationLogged = null;
		DataCenter.CurrentRotation = rotation;

		try
		{
			rotation.OnTerritoryChanged();
		}
		catch (Exception ex)
		{
			PluginLog.Warning($"Failed on territory changed for {rotation.GetType().Name}: {ex.Message}");
		}

		CurrentRotationActions = rotation.AllActions;
	}

	private static ICustomRotation? GetRotation(Type t, bool reportFailure)
	{
		try
		{
			return (ICustomRotation?)Activator.CreateInstance(t);
		}
		catch (Exception ex)
		{
			if (reportFailure)
			{
				_ = BasicWarningHelper.AddSystemWarning($"Failed to create the rotation: {t.Name}");
				PluginLog.Error($"Failed to create the rotation: {t.Name}: {ex}");
			}

			return null;
		}
	}

	private static bool RetryFailedRotations()
	{
		if (_failedRotations.Count == 0)
		{
			return false;
		}

		var now = Environment.TickCount64;
		if (now < _failedRotationsRetryTick)
		{
			return false;
		}

		_failedRotationsRetryTick = now + FailedRotationRetryMs;

		var recovered = false;
		for (var i = _failedRotations.Count - 1; i >= 0; i--)
		{
			var failed = _failedRotations[i];
			if (!CustomRotationsLookup.TryGetValue(failed.Job, out var rotationsByType)
				|| !rotationsByType.TryGetValue(failed.CombatType, out var rotations))
			{
				_failedRotations.RemoveAt(i);
				continue;
			}

			var rotation = GetRotation(failed.RotationType, reportFailure: false);
			if (rotation == null)
			{
				continue;
			}

			var order = Array.IndexOf(failed.GroupOrder, failed.RotationType);
			var index = rotations.Count;
			for (var j = 0; j < rotations.Count; j++)
			{
				if (Array.IndexOf(failed.GroupOrder, rotations[j].GetType()) > order)
				{
					index = j;
					break;
				}
			}

			rotations.Insert(index, rotation);
			_failedRotations.RemoveAt(i);
			PluginLog.Verbose($"Created the rotation {failed.RotationType.Name} after an earlier failure.");
			recovered = true;
		}

		return recovered;
	}

	private static void InitReferenceDict(Job currentJob)
	{
		int addedPvE = 0;
		int addedPvP = 0;
		foreach (CustomRotationGroup customRotationGroup in CustomRotations)
		{
			bool classMatch = false;
			var classJobs = customRotationGroup.ClassJobIds;
			for (int i = 0; i < classJobs.Length; i++)
			{
				if (classJobs[i] == currentJob)
				{
					classMatch = true;
					break;
				}
			}
			if (!classMatch)
			{
				continue;
			}

			// Add this group for every job in ClassJobIds
			foreach (var job in customRotationGroup.ClassJobIds)
			{
				if (!CustomRotationsLookup.TryGetValue(job, out var rotationsListByType))
				{
					rotationsListByType = new Dictionary<CombatType, List<ICustomRotation>>
				{
					{ CombatType.PvE, new List<ICustomRotation>() },
					{ CombatType.PvP, new List<ICustomRotation>() }
				};
					CustomRotationsLookup[job] = rotationsListByType;
				}

				foreach (Type rotationType in customRotationGroup.Rotations)
				{
					var rotAttr = rotationType.GetCustomAttribute<RotationAttribute>();
					if (rotAttr == null)
					{
						continue;
					}

					// Skip rotations that are explicitly disabled
					if (rotAttr.Disabled)
					{
						continue;
					}

					CombatType? comType = rotAttr.Type;
					if (comType == null)
					{
						continue;
					}

					var possibleRotation = GetRotation(rotationType, reportFailure: true);
					if (possibleRotation == null)
					{
						_failedRotations.Add(new FailedRotation(job, (CombatType)comType, rotationType, customRotationGroup.Rotations));
						_failedRotationsRetryTick = Environment.TickCount64 + FailedRotationRetryMs;
						continue;
					}

					rotationsListByType[(CombatType)comType].Add(possibleRotation);
					if (comType == CombatType.PvE) addedPvE++;
					else if (comType == CombatType.PvP) addedPvP++;
				}
			}
		}
		PluginLog.Information($"InitReferenceDict for {currentJob}: added {addedPvE} PvE, {addedPvP} PvP rotations");
	}


	private static bool MatchesRotationName(Type type, string? name)
	{
		if (string.IsNullOrEmpty(name))
		{
			return false;
		}

		return type.FullName == name
			|| type.Name == name
			|| name.EndsWith("." + type.Name, StringComparison.Ordinal);
	}
}