// Verbatim copy of MovementOptions.cs from github.com/Knightmore/MappingTheRealm (docs/). The upstream docs (IPC.md) say to
// copy this file into the consuming plugin. Do not edit; re-copy from upstream when MTR's API changes.
namespace MappingTheRealm.Ipc;

public sealed record MovementOptions
{
    public bool? UseMount { get; init; }
    public bool? UseMountRoulette { get; init; }
    public uint? MountId { get; init; }
    public bool? UseFlight { get; init; }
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
}
