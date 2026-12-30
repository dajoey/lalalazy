using System.Text.Json;

namespace LazyCrafter.Core;

/// <summary>
/// The JSON shapes of GatherBuddyReborn's automation IPC gather run (GBR <c>docs/AutomationIPC.md</c>, api version 1)
/// and what LazyCrafter reads out of them. Pure text in, records out; the calls themselves live in
/// <c>Adapters/Dispatch/GbrGatherIpc.cs</c>. Every parser answers <c>null</c> (or a failed <see cref="Start"/>) for a
/// reply it cannot read and never throws.
/// </summary>
public static class GbrGatherRun
{
    /// <summary>GBR bumps its version on breaking changes, so any other number means the shapes below are unverified.</summary>
    public const int SupportedApiVersion = 1;

    /// <summary>GBR names the run's temporary list "[IPC] " + this.</summary>
    public const string RunName = "LazyCrafter";

    /// <summary>One material of the run. <paramref name="Target"/> is the total to hold, <paramref name="Have"/> what GBR counts now.</summary>
    public sealed record Item(uint ItemId, int Target, int Have, int Remaining)
    {
        public string Describe() => $"{Have}/{Target} in inventory";
    }

    public sealed record Rejection(uint ItemId, string Reason);

    /// <summary>Reply to a start request: a run id, or the reason GBR refused.</summary>
    public sealed record Start(string? RunId, string? Error, IReadOnlyList<Rejection> Rejected);

    public sealed record Status(string? RunId, bool Active, bool Waiting, string StatusText, IReadOnlyList<Item> Items);

    /// <summary>How a run ended. <paramref name="Reason"/> is GBR's own status text, <c>null</c> when it said nothing useful.</summary>
    public sealed record Result(bool Completed, string? Reason, IReadOnlyList<Item> Items);

    /// <summary>
    /// The start request. Quantities are totals to hold. The player's other lists are switched off for the run
    /// (<c>exclusive</c>), because GBR adds up the quantities of every enabled list; retainer stock is not counted,
    /// because a craft can only use what is in the bags.
    /// </summary>
    public static string Request(IReadOnlyDictionary<uint, int> targets) => JsonSerializer.Serialize(new
    {
        name = RunName,
        items = targets.Where(t => t.Key != 0 && t.Value > 0).Select(t => new { itemId = t.Key, quantity = t.Value }),
        exclusive = true,
        countRetainers = false,
    });

    public static Start ParseStart(string? json) => Read(json, root =>
    {
        var rejected = Array(root, "rejected").Select(r => new Rejection((uint)Int(r, "itemId"), Text(r, "reason") ?? "refused")).ToList();
        if (Flag(root, "ok") && Text(root, "runId") is { Length: > 0 } id) return new Start(id, null, rejected);
        return new Start(null, Text(root, "error") ?? "GBR did not start the run and gave no reason.", rejected);
    }) ?? new Start(null, "GBR sent a reply LazyCrafter cannot read.", []);

    public static Status? ParseStatus(string? json) => Read(json, root =>
        root.TryGetProperty("active", out _)
            ? new Status(Text(root, "runId"), Flag(root, "active"), Flag(root, "waiting"), Text(root, "statusText") ?? "", Items(root))
            : null);

    public static Result? ParseResult(string? json) => Read(json, root =>
    {
        if (!Flag(root, "ok") || Text(root, "state") is not { } state) return null;
        var reason = Text(root, "reason");
        // GBR resets its status to "Idle..." when auto-gather goes off without a message of its own.
        if (string.IsNullOrWhiteSpace(reason) || reason.StartsWith("Idle", StringComparison.OrdinalIgnoreCase)) reason = null;
        return new Result(state == "completed", reason, Items(root));
    });

    /// <summary>
    /// The item GBR is working on, which it does not report: the one whose count just rose, else the previous answer
    /// while it is still short, else the first short item. <c>null</c> when nothing is short.
    /// </summary>
    public static uint? Current(IReadOnlyList<Item> before, IReadOnlyList<Item> now, uint? previous)
    {
        var rising = now.FirstOrDefault(i => i.Remaining > 0 && before.FirstOrDefault(b => b.ItemId == i.ItemId) is { } b && i.Have > b.Have);
        if (rising is not null) return rising.ItemId;
        if (now.Any(i => i.ItemId == previous && i.Remaining > 0)) return previous;
        return now.FirstOrDefault(i => i.Remaining > 0)?.ItemId;
    }

    /// <summary>Why an item is still short after the run, or <c>null</c> when it is not short or GBR did not report on it.</summary>
    public static string? WhyShort(Result? result, IReadOnlyList<Rejection> rejected, uint itemId)
    {
        if (rejected.FirstOrDefault(r => r.ItemId == itemId) is { } refused) return $"GBR cannot gather it: {refused.Reason}";
        if (result?.Items.FirstOrDefault(i => i.ItemId == itemId) is not { Remaining: > 0 } item) return null;
        return $"GBR stopped at {item.Describe()} ({result.Reason ?? "auto-gather was switched off or gave up"})";
    }

    private static List<Item> Items(JsonElement root) => Array(root, "items")
        .Select(i => new Item((uint)Int(i, "itemId"), Int(i, "target"), Int(i, "have"), Int(i, "remaining"))).ToList();

    private static T? Read<T>(string? json, Func<JsonElement, T?> read) where T : class
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        try
        {
            using var doc = JsonDocument.Parse(json);
            return doc.RootElement.ValueKind == JsonValueKind.Object ? read(doc.RootElement) : null;
        }
        catch (JsonException) { return null; }
    }

    private static bool Flag(JsonElement e, string name) => e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.True;
    private static string? Text(JsonElement e, string name) => e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
    private static int Int(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt64(out var n) ? (int)Math.Clamp(n, 0, int.MaxValue) : 0;
    private static IEnumerable<JsonElement> Array(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Array ? v.EnumerateArray().Where(x => x.ValueKind == JsonValueKind.Object) : [];
}
