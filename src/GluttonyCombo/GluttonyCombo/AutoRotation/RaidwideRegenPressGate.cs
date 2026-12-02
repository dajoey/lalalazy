namespace GluttonyCombo.AutoRotation;

/// <summary>
///     Pure decision core for the healer raidwide regen locks' press guard (2026-12-01,
///     Mistwake WHM defect). May the lock hand the regen to the GCD queue this tick?
///     <para>The movement rule is absolute: a moving player gets no hard regen cast, whether or
///     not the lock has already latched (<paramref name="pending"/>) its first press. The latch
///     and its 4 s expiry stay in the locks; while pending and moving the lock returns false
///     (instant GCDs may go) and presses again on the first still tick before expiry. The
///     orbwalk integration is the one exception: when the Orbwalker IPC owns the player's
///     movement (<paramref name="orbwalkAllowed"/>) a moving player may still press.</para>
///     <para><paramref name="pending"/> is accepted but does not affect the result. It stays in
///     the signature so the harness compiles unchanged across the before/after runs, and the
///     call sites keep naming the latch they are deliberately ignoring.</para>
/// </summary>
internal static class RaidwideRegenPressGate
{
    internal static bool MayPress(bool moving, bool orbwalkAllowed, bool pending) => !moving || orbwalkAllowed;
}
