using System.Numerics;

namespace LazyHunt.Core;

/// <summary>
///     One A-rank mark as Sonar reports it, copied out of Sonar's tracker into plain data so every
///     decision about it can run without Dalamud or Sonar loaded.
/// </summary>
public sealed record HuntMark
{
    /// <summary>Sonar's relay key: stable for one mark on one world/zone/instance.</summary>
    public required string Key { get; init; }

    /// <summary>BNpcName row id (Sonar's hunt id).</summary>
    public required uint NameId { get; init; }

    public string Name { get; init; } = "";

    /// <summary>Expansion: 1 = A Realm Reborn ... 6 = Dawntrail, 0 = unknown.</summary>
    public required int Expansion { get; init; }

    public required uint WorldId { get; init; }

    /// <summary>TerritoryType row id.</summary>
    public required uint TerritoryId { get; init; }

    /// <summary>Instance number, 0 when the zone is not instanced.</summary>
    public required uint Instance { get; init; }

    /// <summary>Last known game position (X, height, Z).</summary>
    public required Vector3 Position { get; init; }

    public float HpPercent { get; init; } = 100f;

    public required bool Alive { get; init; }

    /// <summary>How long ago Sonar last had an update for this mark, in seconds.</summary>
    public double LastSeenAgoSeconds { get; init; }

    /// <summary>True when this mark is in Sonar's own A-rank list (Sonar's report settings allow it).</summary>
    public bool SonarAllows { get; init; }
}

/// <summary>Where the player is right now.</summary>
public readonly record struct PlayerPlace(uint WorldId, uint TerritoryId, uint Instance, Vector3 Position);
