using Dalamud.Configuration;
using LazyHunt.Core;
using Newtonsoft.Json;

namespace LazyHunt;

public class Configuration : IPluginConfiguration
{
    public int Version { get; set; } = 1;

    /// <summary>Which A ranks count: Sonar's own report settings, or the choices below.</summary>
    public FilterMode Mode { get; set; } = FilterMode.FollowSonar;

    /// <summary>Choose-here mode: index 1..6 = A Realm Reborn .. Dawntrail. Index 0 is unused.</summary>
    [JsonProperty(ObjectCreationHandling = ObjectCreationHandling.Replace)]
    public bool[] Expansions { get; set; } = { false, true, true, true, true, true, true };

    /// <summary>Choose-here mode: this world only, or every world on the data center.</summary>
    public HuntScope Scope { get; set; } = HuntScope.DataCenter;

    /// <summary>Marks outside the current zone below this HP percent are skipped.</summary>
    public float MinHpToTravel { get; set; } = 30f;

    /// <summary>Newest CHANGELOG version the in-game "What's new" popup has shown (shared LalaChangelog gate).</summary>
    public string? LastSeenChangelogVersion { get; set; }

    public PickerSettings ToPicker()
    {
        var exp = new bool[7];
        for (var i = 1; i < exp.Length && i < Expansions.Length; i++)
            exp[i] = Expansions[i];
        return new PickerSettings
        {
            Mode = Mode,
            Expansions = exp,
            Scope = Scope,
            MinHpToTravel = MinHpToTravel,
        };
    }
}
