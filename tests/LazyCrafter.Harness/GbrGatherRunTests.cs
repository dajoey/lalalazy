using System.Text.Json;
using LazyCrafter.Core;

namespace LazyCrafter.Harness;

/// <summary>
/// Core/GbrGatherRun: the request LazyCrafter sends to GatherBuddyReborn's automation IPC and the replies it reads.
/// The reply texts follow GBR's own serializer (camelCase, null fields left out).
/// </summary>
internal static class GbrGatherRunTests
{
    private const uint Ore = 5111, Log = 5380, Shard = 2;

    private const string Running = """
        {"active":true,"runId":"abc","name":"LazyCrafter","autoGatherEnabled":true,"waiting":false,"statusText":"Gathering...",
         "items":[{"itemId":5111,"name":"Iron Ore","isFish":false,"target":12,"have":5,"remaining":7},
                  {"itemId":5380,"name":"Ash Log","isFish":false,"target":3,"have":3,"remaining":0}]}
        """;

    private static string Ended(string state, string? reason, int have) =>
        $$"""{"ok":true,"runId":"abc","name":"LazyCrafter","state":"{{state}}",{{(reason is null ? "" : $"\"reason\":\"{reason}\",")}}"stoppedByCaller":false,"durationSeconds":61.5,"items":[{"itemId":5111,"name":"Iron Ore","isFish":false,"target":12,"have":{{have}},"remaining":{{12 - have}}}]}""";

    private static GbrGatherRun.Item Item(uint id, int target, int have) => new(id, target, have, Math.Max(0, target - have));

    public static readonly List<(string Name, Func<bool> Check)> Tests = new()
    {
        ("request: totals to hold, own lists off, retainer stock not counted", () =>
        {
            using var doc = JsonDocument.Parse(GbrGatherRun.Request(new Dictionary<uint, int> { [Ore] = 12, [Log] = 3 }));
            var root = doc.RootElement;
            var items = root.GetProperty("items").EnumerateArray().Select(i => (i.GetProperty("itemId").GetUInt32(), i.GetProperty("quantity").GetInt32())).ToList();
            return items.SequenceEqual([(Ore, 12), (Log, 3)]) && root.GetProperty("name").GetString() == "LazyCrafter"
                && root.GetProperty("exclusive").GetBoolean() && !root.GetProperty("countRetainers").GetBoolean();
        }),
        ("request: an item with nothing to gather is left out", () =>
        {
            using var doc = JsonDocument.Parse(GbrGatherRun.Request(new Dictionary<uint, int> { [Ore] = 0, [Log] = 3 }));
            return doc.RootElement.GetProperty("items").GetArrayLength() == 1;
        }),
        ("start: accepted, with a refused item and its reason", () =>
            GbrGatherRun.ParseStart("""{"ok":true,"runId":"abc","state":"running","items":[],"rejected":[{"itemId":2,"name":"Fire Shard","reason":"Not a gatherable item or fish."}]}""")
                is { RunId: "abc", Error: null, Rejected: [{ ItemId: Shard, Reason: "Not a gatherable item or fish." }] }),
        ("start: busy GBR gives its reason and no run", () =>
            GbrGatherRun.ParseStart("""{"ok":false,"error":"Auto-gather is running."}""") is { RunId: null, Error: "Auto-gather is running." }),
        ("start: ok without a run id is a refusal, not a run that never ends", () =>
            GbrGatherRun.ParseStart("""{"ok":true}""") is { RunId: null, Error.Length: > 0 }),
        ("start: empty, broken or non-object replies are refusals, never exceptions", () =>
            new[] { null, "", "  ", "{", "[]", "3" }.All(j => GbrGatherRun.ParseStart(j) is { RunId: null, Error.Length: > 0 })),
        ("status: running with per-item counts", () =>
            GbrGatherRun.ParseStatus(Running) is { Active: true, RunId: "abc", Waiting: false, StatusText: "Gathering...", Items: [{ ItemId: Ore, Target: 12, Have: 5, Remaining: 7 }, { ItemId: Log, Remaining: 0 }] }),
        ("status: idle has no run and no items", () =>
            GbrGatherRun.ParseStatus("""{"active":false,"autoGatherEnabled":false,"waiting":false,"statusText":"Idle..."}""") is { Active: false, RunId: null, Items.Count: 0 }),
        ("status: a failed read is unknown, not 'stopped'", () =>
            GbrGatherRun.ParseStatus("""{"ok":false,"error":"Could not read the gather status."}""") is null && GbrGatherRun.ParseStatus("{") is null),
        ("result: completed", () => GbrGatherRun.ParseResult(Ended("completed", null, 12)) is { Completed: true, Reason: null }),
        ("result: stopped keeps GBR's reason", () =>
            GbrGatherRun.ParseResult(Ended("stopped", "Inventory is full", 5)) is { Completed: false, Reason: "Inventory is full" }),
        ("result: 'Idle...' is not a reason", () => GbrGatherRun.ParseResult(Ended("stopped", "Idle...", 5)) is { Completed: false, Reason: null }),
        ("result: an unknown run id reads as no result", () => GbrGatherRun.ParseResult("""{"ok":false,"error":"No finished run with id 'x'."}""") is null),
        ("current: the item whose count rose", () =>
            GbrGatherRun.Current([Item(Ore, 12, 5), Item(Log, 3, 0)], [Item(Ore, 12, 5), Item(Log, 3, 1)], Ore) == Log),
        ("current: stays put while nothing changes", () =>
            GbrGatherRun.Current([Item(Ore, 12, 5), Item(Log, 3, 1)], [Item(Ore, 12, 5), Item(Log, 3, 1)], Log) == Log),
        ("current: moves on when its item is complete, and is nothing when all are", () =>
            GbrGatherRun.Current([Item(Ore, 12, 5), Item(Log, 3, 2)], [Item(Ore, 12, 5), Item(Log, 3, 3)], Log) == Ore
            && GbrGatherRun.Current([], [Item(Ore, 12, 12)], Ore) is null),
        ("short: names the count and GBR's reason", () =>
            GbrGatherRun.WhyShort(GbrGatherRun.ParseResult(Ended("stopped", "Inventory is full", 5)), [], Ore) == "GBR stopped at 5/12 in inventory (Inventory is full)"),
        ("short: a refused item says why GBR would not take it", () =>
            GbrGatherRun.WhyShort(null, [new(Shard, "Not a gatherable item or fish.")], Shard)?.Contains("Not a gatherable") == true),
        ("short: nothing to say for a complete item or without a GBR report", () =>
            GbrGatherRun.WhyShort(GbrGatherRun.ParseResult(Ended("completed", null, 12)), [], Ore) is null && GbrGatherRun.WhyShort(null, [], Ore) is null),
    };
}
