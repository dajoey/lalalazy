using System.Reflection;
using System.Runtime.Loader;
using LazyHunt.Core;

namespace LazyHunt.Harness;

/// <summary>
///     Runs LazyHunt's real Sonar reading code (Core/SonarStateReader) over REAL Sonar objects: loads the
///     shipped Sonar.dll, builds hunt relays and relay states from Sonar's own hunt database, puts them in
///     Sonar's own RelayTrackerData collections, and checks what the reader gets back. This is the same
///     read path the plugin runs in game, minus finding Sonar's plugin object.
/// </summary>
internal static class SonarLiveCheck
{
    private const BindingFlags All = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;

    public sealed record Result(bool Ok, string Detail, List<HuntMark> Marks, uint ARankId, uint DeadARankId, int ARankExpansion);

    public static Result Run(string sonarDir)
    {
        var alc = new SonarAlc(sonarDir);
        var sonar = alc.LoadFromAssemblyPath(Path.Combine(sonarDir, "Sonar.dll"));

        var reader = SonarStateReader.Bind(sonar, out var missing);
        if (reader == null)
            return new Result(false, $"bind failed: missing {missing}", new(), 0, 0, 0);

        // Pick real hunts from Sonar's own database: two A ranks and one B rank.
        var db = sonar.GetType("Sonar.Data.Database", true)!;
        var hunts = (System.Collections.IEnumerable)db.GetProperty("Hunts", BindingFlags.Public | BindingFlags.Static)!.GetValue(null)!;
        var rowType = sonar.GetType(SonarContract.HuntRowType, true)!;
        var rows = new List<(uint id, int rank, int exp, uint zone)>();
        foreach (var pair in hunts)
        {
            var row = pair!.GetType().GetProperty("Value")!.GetValue(pair)!;
            var zones = (IEnumerable<uint>)rowType.GetProperty("ZoneIds")!.GetValue(row)!;
            rows.Add((Convert.ToUInt32(rowType.GetProperty("Id")!.GetValue(row)),
                Convert.ToInt32(rowType.GetProperty("Rank")!.GetValue(row)),
                Convert.ToInt32(rowType.GetProperty("Expansion")!.GetValue(row)),
                zones.FirstOrDefault()));
        }
        var aRanks = rows.Where(r => r.rank == SonarContract.RankA && r.zone != 0).OrderByDescending(r => r.exp).ThenBy(r => r.id).ToList();
        var bRank = rows.FirstOrDefault(r => r.rank == 1 && r.zone != 0);
        if (aRanks.Count < 2 || bRank.id == 0)
            return new Result(false, $"Sonar database has {aRanks.Count} A ranks and no B rank with a zone", new(), 0, 0, 0);
        var live = aRanks[0];
        var dead = aRanks[1];

        var relayType = sonar.GetType(SonarContract.HuntRelayType, true)!;
        var vecType = sonar.GetType(SonarContract.VectorType, true)!;
        object Relay((uint id, int rank, int exp, uint zone) h, uint world, uint inst, float x, float y, float z, uint hp, uint max)
        {
            var r = Activator.CreateInstance(relayType)!;
            relayType.GetProperty("Id")!.SetValue(r, h.id);
            relayType.GetProperty("ActorId")!.SetValue(r, 0x40000000u + h.id);
            relayType.GetProperty("WorldId")!.SetValue(r, world);
            relayType.GetProperty("ZoneId")!.SetValue(r, h.zone);
            relayType.GetProperty("InstanceId")!.SetValue(r, inst);
            relayType.GetProperty("Coords")!.SetValue(r, Activator.CreateInstance(vecType, x, y, z));
            relayType.GetProperty("MaxHp")!.SetValue(r, max);
            relayType.GetProperty("CurrentHp")!.SetValue(r, hp);
            return r;
        }

        var stateType = sonar.GetType("Sonar.Trackers.RelayState`1", true)!.MakeGenericType(relayType);
        // Sonar stamps every state it tracks with its synced unix time in milliseconds (RelayState(T, double now)).
        var now = (double)DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        object State(object relay) => Activator.CreateInstance(stateType, relay, now)!;

        var dataType = sonar.GetType("Sonar.Trackers.RelayTrackerData`1", true)!.MakeGenericType(relayType);
        object Data() => Activator.CreateInstance(dataType, All, null, new object[] { true }, null)!;
        var add = dataType.GetMethod("TryAddState", new[] { stateType })!;

        var liveState = State(Relay(live, world: 40, inst: 2, x: 100.5f, y: -250.25f, z: 12f, hp: 60, max: 100));
        var deadState = State(Relay(dead, world: 41, inst: 0, x: 1, y: 2, z: 3, hp: 0, max: 100));
        var bState = State(Relay(bRank, world: 40, inst: 1, x: 5, y: 6, z: 7, hp: 100, max: 100));

        var allData = Data();
        var sonarData = Data();
        foreach (var s in new[] { liveState, deadState, bState })
            add.Invoke(allData, new[] { s });
        add.Invoke(sonarData, new[] { liveState });

        var marks = reader.Read(sonarData, allData);
        return new Result(true, "", marks, live.id, dead.id, live.exp);
    }

    /// <summary>Loads Sonar.dll and its own dependencies from the Sonar folder, isolated like Dalamud does.</summary>
    private sealed class SonarAlc : AssemblyLoadContext
    {
        private readonly string _dir;

        public SonarAlc(string dir) : base("sonar-check", isCollectible: false) => _dir = dir;

        protected override Assembly? Load(AssemblyName name)
        {
            var path = Path.Combine(_dir, name.Name + ".dll");
            return File.Exists(path) ? LoadFromAssemblyPath(path) : null;
        }
    }
}
