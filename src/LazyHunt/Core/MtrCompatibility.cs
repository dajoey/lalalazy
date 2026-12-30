namespace LazyHunt.Core;

/// <summary>
///     Decides whether the loaded Mapping The Realm IPC surface is compatible with LazyHunt.
///     Mapping The Realm 1.0.0.16+ reports ApiVersion 6+; Mapping The Realm 2.0.0.0+ (PunishXIV)
///     reset ApiVersion to 1 and publishes v2 endpoints such as IsReady / StopAsync.
/// </summary>
public static class MtrCompatibility
{
    public static string? Problem(bool available, int apiVersion, bool hasV2Endpoint)
    {
        if (!available)
            return "Mapping The Realm is not installed or not loaded.";
        if (apiVersion >= 6 || (apiVersion >= 1 && hasV2Endpoint))
            return null;
        return "Mapping The Realm is too old (update to 2.0+ or IPC version 6 or later).";
    }
}
