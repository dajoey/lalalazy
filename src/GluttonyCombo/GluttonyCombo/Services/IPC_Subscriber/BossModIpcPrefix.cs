namespace GluttonyCombo.Services.IPC_Subscriber;

/// <summary>
///     BossMod / BossModReborn IPC prefix constants and dual-prefix selection.
///     BossModReborn IPCV2 (7.5.8.40+) moved all BMR endpoints from <c>BossMod.</c>
///     to <c>BossModReborn.</c> with no legacy alias, while original BossMod (vbm)
///     and BMR &lt;= 7.5.8.39 register under <c>BossMod.</c>.
///     Pure and Dalamud-free so offline harnesses compile and test it directly.
/// </summary>
internal static class BossModIpcPrefix
{
    internal const string Reborn = "BossModReborn.";
    internal const string Legacy = "BossMod.";

    /// <summary>
    ///     Selects the active subscriber: prefers <paramref name="reborn"/> when it has a
    ///     registered provider, falls back to <paramref name="legacy"/> when it has one,
    ///     otherwise returns null.
    /// </summary>
    internal static T? Pick<T>(T? reborn, bool rebornHasFunc, T? legacy, bool legacyHasFunc)
        where T : class =>
        rebornHasFunc ? reborn : legacyHasFunc ? legacy : null;

    /// <summary> Full IPC endpoint name for the selected prefix. </summary>
    internal static string Endpoint(bool reborn, string suffix) =>
        (reborn ? Reborn : Legacy) + suffix;
}
