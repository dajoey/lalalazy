using Dalamud.Plugin.Services;
using Lumina.Excel.Sheets;

namespace LazyHunt.Game;

/// <summary>Names and lookups from the game's own sheets.</summary>
internal sealed class GameData
{
    private readonly IDataManager _data;
    private readonly Dictionary<uint, uint> _worldDc = new();
    private readonly Dictionary<uint, string> _worldNames = new();
    private readonly Dictionary<uint, string> _zoneNames = new();
    private readonly Dictionary<uint, string> _mobNames = new();
    private readonly Dictionary<uint, List<(uint Id, System.Numerics.Vector3 Pos)>> _zoneAetherytes = new();

    public GameData(IDataManager data) => _data = data;

    public uint DataCenterOf(uint worldId)
    {
        if (!_worldDc.TryGetValue(worldId, out var dc))
        {
            dc = _data.GetExcelSheet<World>().GetRowOrDefault(worldId)?.DataCenter.RowId ?? 0;
            _worldDc[worldId] = dc;
        }
        return dc;
    }

    public string WorldName(uint worldId)
    {
        if (!_worldNames.TryGetValue(worldId, out var name))
        {
            name = _data.GetExcelSheet<World>().GetRowOrDefault(worldId)?.Name.ExtractText() ?? $"World {worldId}";
            _worldNames[worldId] = name;
        }
        return name;
    }

    public string ZoneName(uint territoryId)
    {
        if (!_zoneNames.TryGetValue(territoryId, out var name))
        {
            var row = _data.GetExcelSheet<TerritoryType>().GetRowOrDefault(territoryId);
            name = row?.PlaceName.ValueNullable?.Name.ExtractText() ?? "";
            if (name.Length == 0)
                name = $"Zone {territoryId}";
            _zoneNames[territoryId] = name;
        }
        return name;
    }

    public string MobName(uint nameId)
    {
        if (!_mobNames.TryGetValue(nameId, out var name))
        {
            name = _data.GetExcelSheet<BNpcName>().GetRowOrDefault(nameId)?.Singular.ExtractText() ?? "";
            if (name.Length == 0)
                name = $"Mark {nameId}";
            else
                name = char.ToUpperInvariant(name[0]) + name[1..];
            _mobNames[nameId] = name;
        }
        return name;
    }

    /// <summary>The zone's aetheryte (not an aethernet shard) nearest to <paramref name="from" />, 0 when it has none.</summary>
    public uint AetheryteNear(uint territoryId, System.Numerics.Vector3 from)
    {
        if (!_zoneAetherytes.TryGetValue(territoryId, out var list))
        {
            list = new List<(uint, System.Numerics.Vector3)>();
            foreach (var a in _data.GetExcelSheet<Aetheryte>())
            {
                if (!a.IsAetheryte || a.Territory.RowId != territoryId)
                    continue;
                var level = a.Level.Count > 0 ? a.Level[0].ValueNullable : null;
                var pos = level is { } l ? new System.Numerics.Vector3(l.X, l.Y, l.Z) : new System.Numerics.Vector3(float.NaN);
                list.Add((a.RowId, pos));
            }
            _zoneAetherytes[territoryId] = list;
        }
        if (list.Count == 0)
            return 0;
        var best = list[0];
        var bestD = float.MaxValue;
        foreach (var e in list)
        {
            if (float.IsNaN(e.Pos.X))
                continue;
            var d = System.Numerics.Vector3.Distance(e.Pos, from);
            if (d < bestD)
            {
                best = e;
                bestD = d;
            }
        }
        return best.Id;
    }

    /// <summary>ClassJob.Role: 1 tank, 2 melee, 3 ranged, 4 healer.</summary>
    public byte RoleOf(uint classJobId) => _data.GetExcelSheet<ClassJob>().GetRowOrDefault(classJobId)?.Role ?? 0;
}
