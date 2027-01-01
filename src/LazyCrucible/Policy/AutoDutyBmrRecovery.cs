namespace LazyCrucible.Policy;

/// <summary>
///     Pure stale-AutoDuty BossMod recovery rules (Dalamud-free; compiled into LazyCrucible.Harness).
///     - Legacy BossMod (vbm) and BossModReborn &lt;= 7.5.8.39: AutoDuty activates a preset starting with
///       <c>"AutoDuty"</c> (<c>"AutoDuty"</c> or <c>"AutoDuty Passive"</c>).
///     - BossModReborn IPCV2 (&gt;= 7.5.8.40): Presets are removed; AutoDuty applies temporary config overrides
///       under owner <c>"AutoDuty"</c> and turns automovement on (<c>AI.SetEnabled(true)</c>). Only disable AI
///       when AutoDuty actually had active temporary overrides cleared, so manual user AI usage is never dropped.
/// </summary>
internal static class AutoDutyBmrRecovery
{
    internal const string AutoDutyOwner = "AutoDuty";

    internal static bool IsAutoDutyPreset(string? activePreset) =>
        !string.IsNullOrEmpty(activePreset)
        && activePreset.StartsWith(AutoDutyOwner, StringComparison.OrdinalIgnoreCase);

    internal static bool ShouldDisableV2Ai(int clearedOverrides, bool aiEnabled) =>
        clearedOverrides > 0 && aiEnabled;
}
