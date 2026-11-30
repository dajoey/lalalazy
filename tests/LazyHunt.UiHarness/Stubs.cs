using LazyHunt.Core;

namespace LazyHunt;

/// <summary>
/// The game/runtime boundary of the plugin, stubbed. The real <c>Plugin</c> needs the Dalamud plugin host and the real
/// <c>HuntService</c> reads Sonar and drives other plugins; the window only touches the members declared here (same
/// names and shapes). The mark list is ranked by the REAL <see cref="MarkPicker" />, so every status word is real.
/// </summary>
public sealed class Plugin
{
    public Configuration Config { get; set; } = new();

    internal HuntService Service { get; }

    public Plugin() => Service = new HuntService(this);

    public void SaveConfig() { }
}

internal sealed class HuntService
{
    private readonly Plugin _p;

    public HuntService(Plugin p) => _p = p;

    public bool Running { get; set; }
    public bool Paused { get; set; }
    public string? Blocker { get; set; }
    public string Status { get; set; } = "Off.";
    public HuntMark? Current { get; set; }
    public IReadOnlyList<MarkRow> Rows { get; private set; } = Array.Empty<MarkRow>();
    public GameData Data { get; } = new();
    public SonarReader Sonar { get; } = new();
    public string Requirements { get; set; } = "Sonar ready · Mapping The Realm ready · Lifestream ready · Gluttony ready";

    public string RequirementsLine() => Requirements;

    public string? Start() { Running = Blocker == null; return Blocker; }

    public void Stop(string reason = "Stopped.") { Running = false; Status = reason; }

    /// <summary>Rank marks exactly like the real service does each tick.</summary>
    public void SetMarks(IEnumerable<HuntMark> marks, PlayerPlace place, ISet<string>? skipped = null) =>
        Rows = MarkPicker.Rank(marks, place, _p.Config.ToPicker(), w => w is GameData.Hyperion or GameData.Famfrit or GameData.Lamia or GameData.Leviathan or GameData.Ultros or GameData.Behemoth,
            skipped ?? new HashSet<string>());
}

internal sealed class GameData
{
    public const uint Behemoth = 78, Famfrit = 35, Hyperion = 95, Lamia = 55, Leviathan = 64, Ultros = 77, Siren = 57;

    private static readonly Dictionary<uint, string> Worlds = new()
    {
        [Behemoth] = "Behemoth", [Famfrit] = "Famfrit", [Hyperion] = "Hyperion", [Lamia] = "Lamia",
        [Leviathan] = "Leviathan", [Ultros] = "Ultros", [Siren] = "Siren",
    };

    private static readonly Dictionary<uint, string> Zones = new()
    {
        [153] = "South Shroud", [154] = "North Shroud", [152] = "East Shroud", [1187] = "Urqopacha", [1188] = "Kozama'uka",
        [1189] = "Yak T'el", [1190] = "Shaaloani", [1191] = "Heritage Found", [1192] = "Living Memory", [961] = "Elpis",
        [397] = "Coerthas Western Highlands", [401] = "The Sea of Clouds", [155] = "Coerthas Central Highlands",
        [1055] = "Unnamed Island",
    };

    public string WorldName(uint id) => Worlds.TryGetValue(id, out var n) ? n : $"World {id}";

    public string ZoneName(uint id) => Zones.TryGetValue(id, out var n) ? n : $"Zone {id}";
}

internal sealed class SonarReader
{
    public string? Problem { get; set; }
}
