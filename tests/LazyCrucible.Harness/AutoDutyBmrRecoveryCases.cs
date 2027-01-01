using LazyCrucible.Policy;

namespace LazyCrucible.Harness;

/// <summary>
///     Offline proof for stale AutoDuty BossMod recovery across both legacy presets (vbm / BMR &lt;= 7.5.8.39)
///     and BMR IPCV2 (7.5.8.40+ temporary overrides under owner "AutoDuty").
/// </summary>
internal static class AutoDutyBmrRecoveryCases
{
    private static void Check(string what, bool ok, string? detail = null) => Program.Check(what, ok, detail);

    public static void Run()
    {
        Console.WriteLine("-- AutoDuty BossMod recovery (legacy presets + BMR IPCV2) --");

        // Legacy preset matching.
        Check("legacy: AutoDuty preset matches", AutoDutyBmrRecovery.IsAutoDutyPreset("AutoDuty"));
        Check("legacy: AutoDuty Passive preset matches", AutoDutyBmrRecovery.IsAutoDutyPreset("AutoDuty Passive"));
        Check("legacy: case-insensitive match", AutoDutyBmrRecovery.IsAutoDutyPreset("autoduty"));
        Check("legacy: user preset is untouched", !AutoDutyBmrRecovery.IsAutoDutyPreset("Gluttony"));
        Check("legacy: null/empty preset is untouched",
            !AutoDutyBmrRecovery.IsAutoDutyPreset(null) && !AutoDutyBmrRecovery.IsAutoDutyPreset(""));

        // BMR IPCV2 recovery: disable AI only when AutoDuty actually had active temporary overrides cleared.
        Check("v2: cleared AutoDuty overrides + AI enabled -> disable AI",
            AutoDutyBmrRecovery.ShouldDisableV2Ai(clearedOverrides: 5, aiEnabled: true));
        Check("v2: cleared AutoDuty overrides + AI already off -> no-op",
            !AutoDutyBmrRecovery.ShouldDisableV2Ai(clearedOverrides: 5, aiEnabled: false));
        Check("v2: zero AutoDuty overrides + AI enabled -> leave manual user AI untouched",
            !AutoDutyBmrRecovery.ShouldDisableV2Ai(clearedOverrides: 0, aiEnabled: true));

        // Source wiring check on ExternalDrivers.cs.
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "src", "LazyCrucible", "ExternalDrivers.cs")))
            dir = dir.Parent;
        var src = dir is null ? "" : File.ReadAllText(Path.Combine(dir.FullName, "src", "LazyCrucible", "ExternalDrivers.cs"));
        Check("wiring: ExternalDrivers clears BMR IPCV2 temporary overrides for AutoDuty",
            src.Contains("\"BossModReborn.Config.ClearTemporary\"", StringComparison.Ordinal)
            && src.Contains("\"BossModReborn.AI.IsEnabled\"", StringComparison.Ordinal)
            && src.Contains("\"BossModReborn.AI.SetEnabled\"", StringComparison.Ordinal));
        Check("wiring: ExternalDrivers guards legacy BossMod.Presets.* with HasFunction",
            src.Contains("\"BossMod.Presets.GetActive\"", StringComparison.Ordinal)
            && src.Contains("getActive.HasFunction", StringComparison.Ordinal)
            && src.Contains("clearActive.HasFunction", StringComparison.Ordinal));
    }
}
