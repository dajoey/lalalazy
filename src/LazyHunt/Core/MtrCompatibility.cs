namespace LazyHunt.Core;

/// <summary>
///     Decides whether the loaded Mapping The Realm IPC surface is compatible with LazyHunt.
///     Mapping The Realm 2.0.0.0+ (PunishXIV) reset ApiVersion to 1 and publishes v2 endpoints such as
///     IsReady / StopAsync. Mapping The Realm 1.x is refused whatever ApiVersion it reports: it has no
///     LandAndDismount option, and every LazyHunt landing depends on it. This is deliberately stricter
///     than MtrTrip.IsCompatibleApi, whose plugins do not need that option.
/// </summary>
public static class MtrCompatibility
{
    public static string? Problem(bool available, int apiVersion, bool hasV2Endpoint)
    {
        if (!available)
            return "Mapping The Realm is not installed or not loaded.";
        if (apiVersion >= 1 && hasV2Endpoint)
            return null;
        return "Mapping The Realm is too old (update to 2.0 or later).";
    }
}
