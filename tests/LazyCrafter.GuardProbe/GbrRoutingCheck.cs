using System.Reflection;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;
using LazyCrafter.Adapters;
using LazyCrafter.Adapters.Dispatch;

/// <summary>
/// Runs the real <see cref="GbrDispatch"/> against a scripted GatherBuddyReborn: which hand-off is chosen, what is
/// called on it, and what LazyCrafter reports. No GBR is installed in this world, so the reflection path ends in the
/// guard's own refusal - enough to prove it was the path taken.
/// </summary>
internal static class GbrRoutingCheck
{
    private sealed class World
    {
        public int? ApiVersion = 1;
        public string? ActiveRun;
        public bool AutoGather, StatusBroken;
        public string? RefuseWith;
        public readonly List<string> Calls = [], Chat = [];
        public int InstalledPluginsChecks;
        private int _runs;

        public object? Call(string channel, object?[] args)
        {
            var gate = channel["GatherBuddyReborn.".Length..];
            if (gate != "AutoGather.GetRunStatus") Calls.Add(gate + (args.Length > 0 && args[0] is bool b ? $"({b})" : ""));
            switch (gate)
            {
                case "Automation.ApiVersion": return ApiVersion ?? throw new InvalidOperationException("not registered");
                case "AutoGather.StartList":
                    if (RefuseWith is not null) return $$"""{"ok":false,"error":"{{RefuseWith}}"}""";
                    if (AutoGather) return """{"ok":false,"error":"Auto-gather is running."}""";
                    ActiveRun = "run" + ++_runs;
                    AutoGather = true;
                    return $$"""{"ok":true,"runId":"{{ActiveRun}}","state":"running","items":[],"rejected":[{"itemId":9,"reason":"Not a gatherable item or fish."}]}""";
                case "AutoGather.GetRunStatus":
                    if (StatusBroken) throw new InvalidOperationException("gone");
                    return ActiveRun is null ? """{"active":false,"waiting":false,"statusText":"Idle..."}"""
                        : $$"""{"active":true,"runId":"{{ActiveRun}}","waiting":false,"statusText":"Gathering...","items":[{"itemId":5,"target":12,"have":5,"remaining":7}]}""";
                case "AutoGather.GetResult":
                    return $$"""{"ok":true,"runId":"{{args[0]}}","state":"completed","items":[{"itemId":5,"target":12,"have":12,"remaining":0}]}""";
                case "AutoGather.Stop": ActiveRun = null; AutoGather = false; return true;
                case "IsAutoGatherEnabled": return AutoGather;
                case "IsAutoGatherWaiting": return false;
                case "GetAutoGatherStatusText": return "";
                default: return null;
            }
        }

        public void FinishRun() { ActiveRun = null; AutoGather = false; }
    }

    /// <summary>Answers any interface: IPC subscribers go to the world, everything else returns a default.</summary>
    public class Fake : DispatchProxy
    {
        internal Func<MethodInfo, object?[], object?> Handler = (_, _) => null;
        protected override object? Invoke(MethodInfo? method, object?[]? args)
        {
            var result = Handler(method!, args ?? []);
            return result ?? (method!.ReturnType is { IsValueType: true } t && t != typeof(void) ? Activator.CreateInstance(t) : null);
        }
    }

    private static object Make(Type type, Func<MethodInfo, object?[], object?> handler)
    {
        var proxy = DispatchProxy.Create(type, typeof(Fake));
        ((Fake)proxy).Handler = handler;
        return proxy;
    }

    private static GbrDispatch Build(World w)
    {
        var pi = (IDalamudPluginInterface)Make(typeof(IDalamudPluginInterface), (m, a) =>
            m.Name == "GetIpcSubscriber" ? Make(m.ReturnType, (_, args) => w.Call((string)a[0]!, args))
            : m.Name == "get_InstalledPlugins" ? CountInstalledPlugins(w) : null);
        var chat = (IChatGui)Make(typeof(IChatGui), (m, a) => { if (m.Name.StartsWith("Print")) w.Chat.Add(a[0]?.ToString() ?? ""); return null; });
        var log = (IPluginLog)Make(typeof(IPluginLog), (_, _) => null);
        return new GbrDispatch(pi, new ReflectionGuard(pi, chat, log), chat, log);
    }

    private static IReadOnlyList<IExposedPlugin> CountInstalledPlugins(World w)
    {
        w.InstalledPluginsChecks++;
        return Array.Empty<IExposedPlugin>();
    }

    private static int Go(GbrDispatch g) => g.Dispatch(new Dictionary<uint, int> { [5] = 12, [9] = 1 }, id => $"item {id}");

    private static readonly (string Name, Func<bool> Check)[] Checks =
    [
        ("a GBR with the IPC gets a run, never the auto-gather switch", () =>
        {
            var w = new World(); var g = Build(w);
            return Go(g) == 1 && w.ActiveRun == "run1" && !w.Calls.Any(c => c.StartsWith("SetAutoGather")) && g.Rejected is [{ ItemId: 9 }] && w.Chat is [var line] && line.Contains("item 9");
        }),
        ("the run is followed to its end, then reported once", () =>
        {
            var w = new World(); var g = Build(w); Go(g);
            var live = g.Poll(); w.FinishRun(); var after = g.Poll();
            return live is { Running: true, Items: [{ Have: 5 }] } && !after.Running && g.End() is { Completed: true } && g.End() is null;
        }),
        ("a run is over when GBR has moved on to somebody else's", () =>
        {
            var w = new World(); var g = Build(w); Go(g); w.ActiveRun = "other";
            return !g.Poll().Running;
        }),
        ("a busy GBR is a refusal with its reason, and is left running", () =>
        {
            var w = new World { AutoGather = true }; var g = Build(w);
            return Go(g) == -1 && g.Refusal == "Auto-gather is running" && w.AutoGather && w.Chat is [var line] && line.Contains("Auto-gather is running");
        }),
        ("a refusal does not outlive the next good hand-off", () =>
        {
            var w = new World { RefuseWith = "No character is logged in." }; var g = Build(w); var first = Go(g); w.RefuseWith = null;
            return first == -1 && Go(g) == 1 && g.Refusal is null;
        }),
        ("stop ends our run; a second stop does nothing", () =>
        {
            var w = new World(); var g = Build(w); Go(g); g.Stop(); g.Stop();
            return !w.AutoGather && w.Calls.Count(c => c == "AutoGather.Stop") == 1;
        }),
        ("stop leaves another plugin's run and the player's own auto-gather alone", () =>
        {
            var w = new World(); var g = Build(w); Go(g); w.ActiveRun = "other"; g.Stop();
            var own = new World { AutoGather = true }; Build(own).Stop();
            return w is { ActiveRun: "other", AutoGather: true } && own.AutoGather && own.Calls.Count == 0;
        }),
        ("a second dispatch replaces an interrupted one instead of finding GBR busy", () =>
        {
            var w = new World(); var g = Build(w);
            return Go(g) == 1 && Go(g) == 1 && w.ActiveRun == "run2";
        }),
        ("an unreadable status falls back to the auto-gather switch, not to 'finished'", () =>
        {
            var w = new World(); var g = Build(w); Go(g); w.StatusBroken = true; var broken = g.Poll(); w.AutoGather = false;
            return broken.Running && !g.Poll().Running;
        }),
        ("plugin unload stops the run", () =>
        {
            var w = new World(); var g = Build(w); Go(g); g.StopOrphan();
            return !w.AutoGather;
        }),
        ("no IPC, or an unknown version of it, takes the reflection hand-off", () => new int?[] { null, 2 }.All(v =>
        {
            var w = new World { ApiVersion = v }; var g = Build(w);
            return Go(g) == -1 && !w.Calls.Contains("AutoGather.StartList") && w.Chat is [var line] && line.Contains("is not installed");
        })),
        ("legacy list cleanup runs once across repeated IPC dispatches", () =>
        {
            var w = new World(); var g = Build(w);
            return Go(g) == 1 && w.InstalledPluginsChecks == 1
                && Go(g) == 1 && w.InstalledPluginsChecks == 1;
        }),
        ("stop after a finished run is a no-op", () =>
        {
            var w = new World(); var g = Build(w);
            Go(g); w.FinishRun(); g.End(); w.Calls.Clear();
            g.Stop();
            return w.Calls.Count == 0;
        }),
    ];

    public static int Run()
    {
        var failures = 0;
        foreach (var (name, check) in Checks)
        {
            string? error = null;
            try { if (!check()) error = "wrong outcome"; }
            catch (Exception ex) { error = $"{ex.GetType().Name}: {ex.Message}"; }
            Console.WriteLine($"  routing: {name} -> {(error is null ? "OK" : "FAIL - " + error)}");
            if (error is not null) failures++;
        }
        return failures;
    }
}
