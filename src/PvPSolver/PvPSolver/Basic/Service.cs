using Dalamud.Utility.Signatures;
using ECommons.DalamudServices;
using ECommons.EzHookManager;
using ECommons.GameFunctions;
using ECommons.Logging;
using FFXIVClientStructs.Attributes;
using Lalalazy.HookGuard;
using FFXIVClientStructs.FFXIV.Client.Game;
using Lumina.Excel;
using RotationSolver.Basic.Configuration;
using System.Buffers;
using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using System.Text;

namespace RotationSolver.Basic;

/// <summary>
/// Provides various services and utilities for the RotationSolver.
/// </summary>
internal class Service : IDisposable
{
	public const string COMMAND = "/pvpsolver";
	public const string ALTCOMMAND = "/pvs";
	public const string AUTOCOMMAND = "/pvpsolver Auto";
	public const string OFFCOMMAND = "/pvpsolver Off";
	public const string USERNAME = "dajoey";
	public const string REPO = "lalalazy";

	[EzHook("40 53 55 56 57 48 81 EC ?? ?? ?? ?? 0F 29 B4 24 ?? ?? ?? ?? 48 8B 05 ?? ?? ?? ?? 48 33 C4 48 89 84 24 ?? ?? ?? ?? 0F B6 AC 24 ?? ?? ?? ?? 0F 28 F3 49 8B F8", nameof(ActorVfxCreateDetour), true)]
	private EzHook<ActorVfxCreateDelegate2> actorVfxCreateHook = null!;
	private unsafe delegate IntPtr ActorVfxCreateDelegate2(char* a1, nint a2, nint a3, float a4, char a5, ushort a6, char a7);

	// Detours of this module running right now; Dispose drains this before pulling the hook
	// (a detour that outlives its hook is the 2026-08-31 / 2026-10-03 game crash family).
	private static readonly HookInFlight InFlight = new();

	// From https://GitHub.com/PunishXIV/Orbwalker/blame/master/Orbwalker/Memory.cs#L74-L76
	[Signature("F3 0F 10 05 ?? ?? ?? ?? 0F 2E C7", ScanType = ScanType.StaticAddress, Fallibility = Fallibility.Infallible)]
#pragma warning disable IDE0044 // cannot be made readonly
	private static IntPtr forceDisableMovementPtr = IntPtr.Zero;

	[Signature("48 8B C2 0F B6 15 ?? ?? ?? ?? F6 C2 01 74 ?? F6 C2 02 74 ?? 48 8B D1 41 B0 01", Fallibility = Fallibility.Fallible)]
	private static IntPtr disabledFloorSectionPtr = IntPtr.Zero;
#pragma warning restore IDE0044

	internal static unsafe bool IsFloorDisabled(Vector3 position, ulong material)
		=> disabledFloorSectionPtr != IntPtr.Zero
			&& ((delegate* unmanaged<Vector3*, ulong, int>)disabledFloorSectionPtr)(&position, material) >= 0;

	private static unsafe int GetForceDisableMovement()
		=> forceDisableMovementPtr == IntPtr.Zero ? 0 : *(int*)(forceDisableMovementPtr + 4);

	private static unsafe void IncrementForceDisableMovement()
	{
		if (forceDisableMovementPtr != IntPtr.Zero)
		{
			(*(int*)(forceDisableMovementPtr + 4))++;
		}
	}

	private static unsafe void DecrementForceDisableMovement()
	{
		if (forceDisableMovementPtr != IntPtr.Zero && *(int*)(forceDisableMovementPtr + 4) > 0)
		{
			(*(int*)(forceDisableMovementPtr + 4))--;
		}
	}

	private static bool _canMove = true;
	private bool _disposed;

	/// <summary>
	/// Gets or sets a value indicating whether the player can move.
	/// </summary>
	internal static unsafe bool CanMove
	{
		get => GetForceDisableMovement() == 0;
		set
		{
			bool realCanMove = value || DataCenter.NoPoslock;
			if (_canMove == realCanMove)
			{
				return;
			}

			_canMove = realCanMove;

			if (!realCanMove)
			{
				IncrementForceDisableMovement();
			}
			else
			{
				DecrementForceDisableMovement();
			}
		}
	}

	private static unsafe bool IsTrackedVfxPrefix(char* a1)
	{
		if (a1 == null)
		{
			return false;
		}

		var ptr = (byte*)a1;
		var len = 0;
		while (len < 64 && ptr[len] != 0)
		{
			len++;
		}

		var span = new ReadOnlySpan<byte>(ptr, len);
		return StartsWithAsciiIgnoreCase(span, "vfx/lockon/"u8);
	}

	private static bool StartsWithAsciiIgnoreCase(ReadOnlySpan<byte> span, ReadOnlySpan<byte> prefix)
	{
		if (span.Length < prefix.Length)
		{
			return false;
		}

		for (var i = 0; i < prefix.Length; i++)
		{
			var a = span[i];
			var b = prefix[i];
			if (a == b)
			{
				continue;
			}

			if ((uint)(a - 'A') <= 'Z' - 'A')
			{
				a = (byte)(a + 32);
			}

			if ((uint)(b - 'A') <= 'Z' - 'A')
			{
				b = (byte)(b + 32);
			}

			if (a != b)
			{
				return false;
			}
		}

		return true;
	}

	private unsafe IntPtr ActorVfxCreateDetour(char* a1, nint a2, nint a3, float a4, char a5, ushort a6, char a7)
	{
		// Count this detour so Dispose can wait for it before the hook is pulled, and never touch a
		// torn-down hook: an exception escaping here takes the game down (2026-10-03 crash family).
		using var inFlight = InFlight.Enter();
		var hook = actorVfxCreateHook;
		if (hook == null)
		{
			return IntPtr.Zero;
		}

		try
		{
			// Upstream 5c0ae7580 port: probe the raw VFX path prefix before any memory read or
			// object-reference allocation. PvP consumers only ever match lock-on VFX, so the
			// tracked set here is narrower than upstream's (which also tracks two PvE-duty
			// gimmick paths).
			if (IsTrackedVfxPrefix(a1))
			{
				string path = Dalamud.Memory.MemoryHelper.ReadString(new nint(a1), Encoding.ASCII, 256);
				if (!string.IsNullOrEmpty(path) && Svc.Objects.CreateObjectReference(a2) is IBattleChara battleChara)
				{
					VfxNewData newVfx = new(battleChara.GameObjectId, path, battleChara.RemainingCastTime);
					DataCenter.VfxDataQueue.Enqueue(newVfx);
				}
			}
		}
		catch (Exception ex)
		{
			PluginLog.Warning($"Failed to process VfxCreateDetour: {ex.Message}");
		}

		return hook.Original(a1, a2, a3, a4, a5, a6, a7);
	}

	/// <summary>
	/// Gets the remaining countdown time.
	/// </summary>
	public static float CountDownTime => Countdown.TimeRemaining;

	/// <summary>
	/// Gets or sets the configuration.
	/// </summary>
	public static Configs Config { get; set; } = new Configs();

	/// <summary>
	/// Gets the default configuration.
	/// </summary>
	public static Configs ConfigDefault { get; set; } = new Configs();

	/// <summary>
	/// Initializes a new instance of the <see cref="Service"/> class.
	/// </summary>
	public Service()
	{
		Svc.Hook.InitializeFromAttributes(this);
		EzSignatureHelper.Initialize(this);
	}

	/// <summary>
	/// Gets the adjusted action ID.
	/// </summary>
	/// <param name="id">The action ID.</param>
	/// <returns>The adjusted action ID.</returns>
	public static ActionID GetAdjustedActionId(ActionID id)
	{
		return (ActionID)GetAdjustedActionId((uint)id);
	}

	/// <summary>
	/// Gets the adjusted action ID.
	/// </summary>
	/// <param name="id">The action ID.</param>
	/// <returns>The adjusted action ID.</returns>
	public static unsafe uint GetAdjustedActionId(uint id)
	{
		var actionManager = ActionManager.Instance();
		return actionManager == null ? id : actionManager->GetAdjustedActionId(id);
	}

	private static readonly ConcurrentDictionary<Type, AddonAttribute?> AddonCache = new();

	/// <summary>
	/// Gets the addons of the specified type.
	/// </summary>
	/// <typeparam name="T">The type of the addon.</typeparam>
	/// <returns>A collection of addon pointers.</returns>
	public static IEnumerable<IntPtr> GetAddons<T>() where T : struct
	{
		AddonAttribute? addon = AddonCache.GetOrAdd(typeof(T), t => t.GetCustomAttribute<AddonAttribute>());

		if (addon is null)
		{
			return [];
		}

		int identifierCount = 0;
		foreach (var _ in addon.AddonIdentifiers)
		{
			identifierCount++;
		}
		if (identifierCount == 0)
		{
			return [];
		}

		// Use ArrayPool to minimize allocations
		var pool = ArrayPool<nint>.Shared;
		var buffer = pool.Rent(identifierCount);
		int count = 0;

		try
		{
			foreach (string str in addon.AddonIdentifiers)
			{
				nint ptr = Svc.GameGui.GetAddonByName(str, 1);
				if (ptr != IntPtr.Zero)
				{
					buffer[count++] = ptr;
				}
			}

			var result = new nint[count];
			for (int i = 0; i < count; i++)
			{
				result[i] = buffer[i];
			}
			return result;
		}
		finally
		{
			pool.Return(buffer, clearArray: RuntimeHelpers.IsReferenceOrContainsReferences<nint>());
		}
	}

	/// <summary>
	/// Gets the Excel sheet of the specified type.
	/// </summary>
	/// <typeparam name="T">The type of the Excel row.</typeparam>
	/// <returns>The Excel sheet.</returns>
	public static ExcelSheet<T> GetSheet<T>() where T : struct, IExcelRow<T>
	{
		return Svc.Data.GetExcelSheet<T>()!;
	}

	/// <summary>
	/// Releases unmanaged resources and performs other cleanup operations.
	/// </summary>
	protected virtual void Dispose(bool disposing)
	{
		if (_disposed)
		{
			return;
		}
		_disposed = true;

		if (disposing)
		{
			// Stop new calls, let the detours already inside finish (EzHook.Disable disposes the
			// underlying Dalamud hook), only then drop the reference a running detour could read.
			actorVfxCreateHook?.Disable();
			InFlight.Drain("RotationSolver.Basic.Service", static m => PluginLog.Warning(m));
			actorVfxCreateHook = null;

			// Clean up ForceDisableMovement if necessary
			if (!_canMove)
			{
				DecrementForceDisableMovement();
				_canMove = true;
			}
		}
	}

	/// <summary>
	/// Releases unmanaged resources and performs other cleanup operations.
	/// </summary>
	public void Dispose()
	{
		Dispose(true);
		GC.SuppressFinalize(this);
	}
}