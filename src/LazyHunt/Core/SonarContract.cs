using System.Collections.Generic;

namespace LazyHunt.Core;

/// <summary>
///     Every Sonar type and member name the reader touches. Sonar has no API for other plugins, so the
///     reader walks Sonar's own objects by name; this list is the whole dependency. The offline harness
///     checks it against a shipped Sonar build's metadata, so a Sonar update that renames any of these
///     fails a test instead of failing silently in game.
///     Verified against Sonar 15.757.0.0.
/// </summary>
public static class SonarContract
{
    public const string PluginInternalName = "SonarPlugin";

    public const string PluginType = "SonarPlugin.SonarPluginIoC";
    public const string ContainerField = "_container";

    public const string ViewsType = "SonarPlugin.Trackers.RelayTrackerViews";
    /// <summary>View of hunts inside Sonar's own report settings (all ranks).</summary>
    public const string ViewsSonarHunts = "Hunts";
    /// <summary>Every hunt Sonar has received.</summary>
    public const string ViewsAllHunts = "HuntsTracker";

    /// <summary>Trackers and views both implement it; its Data holds the relay states.</summary>
    public const string TrackerType = "Sonar.Trackers.IRelayTracker";
    public const string TrackerData = "Data";
    public const string DataType = "Sonar.Trackers.IRelayTrackerData";
    public const string DataStates = "States";

    public const string StateType = "Sonar.Trackers.RelayState";
    public const string StateKey = "RelayKey";
    public const string StateId = "Id";
    public const string StateWorld = "WorldId";
    public const string StateZone = "ZoneId";
    public const string StateInstance = "InstanceId";
    public const string StateLastSeenAgo = "LastSeenAgo";
    public const string StateRelay = "Relay";
    public const string StateInfo = "Info";

    public const string HuntRelayType = "Sonar.Relays.HuntRelay";
    public const string HuntRelayHpPercent = "HpPercent";
    public const string HuntRelayIsAlive = "IsAlive";

    public const string PositionType = "Sonar.Models.GamePosition";
    public const string PositionCoords = "Coords";

    public const string VectorType = "Sonar.Numerics.SonarVector3";

    public const string HuntRowType = "Sonar.Data.Rows.HuntRow";
    public const string HuntRowRank = "Rank";
    public const string HuntRowExpansion = "Expansion";

    /// <summary>Sonar.Enums.HuntRank.A.</summary>
    public const int RankA = 2;

    /// <summary>(assembly, type, member) triples the harness verifies. Assembly is "SonarPlugin" or "Sonar".</summary>
    public static IReadOnlyList<(string Assembly, string Type, string Member)> Required { get; } = new[]
    {
        ("SonarPlugin", PluginType, ContainerField),
        ("SonarPlugin", ViewsType, ViewsSonarHunts),
        ("SonarPlugin", ViewsType, ViewsAllHunts),
        ("Sonar", TrackerType, TrackerData),
        ("Sonar", DataType, DataStates),
        ("Sonar", StateType, StateKey),
        ("Sonar", StateType, StateId),
        ("Sonar", StateType, StateWorld),
        ("Sonar", StateType, StateZone),
        ("Sonar", StateType, StateInstance),
        ("Sonar", StateType, StateLastSeenAgo),
        ("Sonar", StateType, StateRelay),
        ("Sonar", StateType, StateInfo),
        ("Sonar", HuntRelayType, HuntRelayHpPercent),
        ("Sonar", HuntRelayType, HuntRelayIsAlive),
        ("Sonar", PositionType, PositionCoords),
        ("Sonar", VectorType, "X"),
        ("Sonar", VectorType, "Y"),
        ("Sonar", VectorType, "Z"),
        ("Sonar", HuntRowType, HuntRowRank),
        ("Sonar", HuntRowType, HuntRowExpansion),
    };

    /// <summary>
    ///     Sonar stores positions with height and depth swapped (its Y is the game's Z). Returns the
    ///     game position (X, height, Z).
    /// </summary>
    public static System.Numerics.Vector3 ToGame(float sx, float sy, float sz) => new(sx, sz, sy);
}
