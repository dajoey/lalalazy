// Copied verbatim from github.com/PunishXIV/MappingTheRealm (tag 2.0.0.6, IPC/MovementOptions.cs).
namespace MappingTheRealm.Ipc;

public sealed record MovementOptions
{
    public bool? ReplaceOwnRoute { get; init; }
    public bool? QueueIfBusy { get; init; }
    public float? InteractionRange { get; init; }
    public float? MaxGroundSnapDistance { get; init; }
    public bool? EnterHouse { get; init; }
    public bool? StayInZone { get; init; }
    public string? Profile { get; init; }
    public bool? PreferCheapest { get; init; }
    public bool? PreferFastest { get; init; }
    public int? MinimumPaidTravelSavingsSeconds { get; init; }
    public bool? UseMount { get; init; }
    public bool? UseMountRoulette { get; init; }
    public uint? MountId { get; init; }
    public bool? LandAndDismount { get; init; }
    public bool? UseFlight { get; init; }
    public bool? UseJumps { get; init; }
    public bool? UseSprint { get; init; }
    public uint? MinMountDistance { get; init; }
    public uint? MinRunDistance { get; init; }
    public bool? UseAetherytes { get; init; }
    public bool? UseAethernet { get; init; }
    public bool? UseWarps { get; init; }
    public bool? UseChocoboPorter { get; init; }
    public bool? UseConnectionCheck { get; init; }
    public int? MinimumGilReserve { get; init; }
    public uint[]? ExcludedAetheryteIds { get; init; }

    internal static float ResolveInteractionRange(MovementOptions? options, float range = 0)
    {
        if (range == 0) range = options?.InteractionRange ?? 0;
        if (!float.IsFinite(range) || range < 0)
            throw new System.ArgumentOutOfRangeException(nameof(range), range, "Range must be finite and nonnegative.");
        return range;
    }
}
