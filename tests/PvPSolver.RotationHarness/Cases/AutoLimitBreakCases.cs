using System.Text.RegularExpressions;
using RotationSolver.Decisions;

namespace PvPSolver.RotationHarness.Cases;

/// <summary>
///     0.1.2.41: PvP Solver fires the player's PvP Limit Break again, decided by code alone. The firing went away in
///     0.1.2.13 together with the decision model that drove it; the plain Limit Break rule that ran beside that model
///     (ops pvp-jev questions.py plain_lb_call, fixed 2026-11-06) now decides in the plugin.
///     T1: <see cref="LimitBreakRule"/> on every case of the rule's own Python suite (tests/test_plain_rules.py
///     PlainLbTests), plus every Limit Break shape the suite did not cover, the 21-job table and the fire-window
///     timing, with a canary.
///     T2: the rotation asks the rule before its GCD pick behind the setting, a pending Limit Break target goes first
///     in the target order ahead of the sticky-target hold, the setting is on by default and listed in the settings
///     window, and the rule's table names exactly the 21 generated PvP Limit Break actions.
/// </summary>
internal static class AutoLimitBreakCases
{
    private const float FullHp = 55000f;

    // ops pvp-jev tests: E(i, job, hp, x, z, maxhp=55000, **kw) - dist rounded to 0.1, hp_now = int(hp * maxhp).
    private static LimitBreakEnemy E(ulong id, float hp, float x, float z, bool guard = false, bool invuln = false,
        bool onMe = false, bool kuzushi = false, bool lbOk = true, float maxHp = FullHp) =>
        new(id, hp, (uint)(hp * maxHp), MathF.Round(MathF.Sqrt((x * x) + (z * z)), 1), x, z, guard, invuln, onMe, kuzushi, lbOk);

    private static LimitBreakAlly A(float hp, float x, float z) => new(hp, MathF.Round(MathF.Sqrt((x * x) + (z * z)), 1));

    private static LimitBreakCall Call(string job, LimitBreakEnemy[] enemies, LimitBreakAlly[]? party = null, float hp = 0.9f,
        float facing = 0f, bool ready = true, bool selfOk = true) =>
        LimitBreakRule.Decide(job, ready, selfOk, hp, facing, enemies, party ?? []);

    private static bool Fires(LimitBreakCall c, ulong? at) => c.Verdict == LimitBreakVerdict.Fire && c.Target == at;

    private static bool Holds(LimitBreakCall c) => c.Verdict == LimitBreakVerdict.Hold && c.Target == null;

    private static bool NotAsked(LimitBreakCall c) => c.Verdict == LimitBreakVerdict.NotAsked;

    private static string Show(LimitBreakCall c) => $"{c.Verdict}@{c.Target?.ToString() ?? "-"} ({c.Why})";

    public static void Run()
    {
        Console.WriteLine("-- automatic Limit Break (T1 rule + timing, T2 wiring) --");
        PortedPythonSuite();
        UncoveredShapes();
        TableAndTiming();
        Wiring();
    }

    // Every case of PlainLbTests in ops pvp-jev tests/test_plain_rules.py, same inputs, same answers.
    private static void PortedPythonSuite()
    {
        LimitBreakCall c = Call("NIN", [E(1, .9f, 0, 10), E(2, .4f, 0, 12), E(3, .2f, 0, 14)]);
        Harness.Case("NIN Seiton Tenchu fires at the lowest-HP enemy it executes (below 50%)", Fires(c, 3), Show(c));

        c = Call("MCH", [E(1, .18f, 0, 20), E(2, .9f, 0, 10)]);
        Harness.Case("MCH Marksman's Spite fires at an 18% SCH (40,000 damage against 9,900 HP left)", Fires(c, 1), Show(c));

        c = Call("SAM", [E(1, .95f, 0, 10), E(2, .9f, 0, 19)]);
        Harness.Case("SAM holds when no enemy dies and none stands near another", Holds(c), Show(c));

        c = Call("SAM", [E(1, .6f, 0, 10), E(2, .6f, 1, 12)]);
        Harness.Case("SAM Zantetsuken fires when its splash catches two enemies", Fires(c, 1), Show(c));

        c = Call("MCH", [E(1, .1f, 0, 20, guard: true)]);
        Harness.Case("a lone Guarded enemy leaves nothing to fire at for a Limit Break that does not pierce Guard", NotAsked(c), Show(c));
        c = Call("MCH", [E(1, .1f, 0, 20, guard: true), E(2, .95f, 0, 10)]);
        Harness.Case("a Guarded kill plus a healthy enemy holds", Holds(c), Show(c));
        c = Call("NIN", [E(1, .1f, 0, 20, guard: true)]);
        Harness.Case("NIN Seiton Tenchu ignores Guard and fires at a Guarded 10% enemy", Fires(c, 1), Show(c));

        c = Call("MCH", [E(1, .2f, 0, 20)], ready: false);
        Harness.Case("not ready: nothing to decide", NotAsked(c), Show(c));
        c = Call("MCH", [E(1, .2f, 0, 20, lbOk: false), E(2, .9f, 0, 10, lbOk: false)]);
        Harness.Case("no enemy the game allows it on: nothing to decide", NotAsked(c), Show(c));

        c = Call("RPR", [E(1, .9f, 0, 8), E(2, .5f, 0, 20)]);
        Harness.Case("RPR Tenebrae Lemurum holds with one enemy inside 10 yalms", Holds(c), Show(c));
        c = Call("RPR", [E(1, .9f, 0, 8), E(2, .5f, 0, 9)]);
        Harness.Case("RPR Tenebrae Lemurum fires with two enemies inside 10 yalms", Fires(c, null), Show(c));
        c = Call("RPR", [E(1, .9f, 0, 8), E(2, .5f, 0, 9)], selfOk: false);
        Harness.Case("an area Limit Break the game does not allow on the player: nothing to decide", NotAsked(c), Show(c));

        c = Call("PCT", [E(1, .9f, 0, 20)], [A(.4f, 2, 2)]);
        Harness.Case("PCT Advent of Chocobastion fires for a 40% party member inside 8 yalms", Fires(c, null), Show(c));

        c = Call("DRG", [E(1, .9f, 0, 20, onMe: true)]);
        Harness.Case("DRG Sky High fires when an enemy is attacking the player", Fires(c, null), Show(c));
        c = Call("DRG", [E(1, .9f, 0, 20)]);
        Harness.Case("DRG Sky High holds when nobody is attacking the player", Holds(c), Show(c));
    }

    // The shapes the Python suite left out, each with a fire and a hold case.
    private static void UncoveredShapes()
    {
        LimitBreakCall c = Call("WHM", [E(1, .9f, 0, 10), E(2, .9f, 1, 20)]);
        Harness.Case("WHM Afflatus Purgation fires down a line that catches two enemies", Fires(c, 1), Show(c));
        c = Call("WHM", [E(1, .9f, 0, 10), E(2, .9f, 10, 0)]);
        Harness.Case("WHM holds when the two enemies are not in one line and neither dies", Holds(c), Show(c));
        c = Call("WHM", [E(1, .3f, 0, 30)]);
        Harness.Case("WHM fires at a lone enemy the line kills (18,000 against 16,500 HP left)", Fires(c, 1), Show(c));

        c = Call("WAR", [E(1, .9f, 0, 5), E(2, .9f, 3, 6)]);
        Harness.Case("WAR Primal Scream fires when its cone catches two enemies", Fires(c, 1), Show(c));
        c = Call("WAR", [E(1, .9f, 0, 5), E(2, .9f, 0, -6)]);
        Harness.Case("WAR holds when the second enemy is behind the player", Holds(c), Show(c));

        c = Call("DRK", [E(1, .9f, 0, 10), E(2, .9f, 0, -10)], facing: 0f);
        Harness.Case("DRK Eventide fires when the line in front and behind catches two enemies", Fires(c, null), Show(c));
        c = Call("DRK", [E(1, .9f, 0, 10), E(2, .9f, 10, 0)], facing: 0f);
        Harness.Case("DRK holds when one of the two stands off the line", Holds(c), Show(c));
        c = Call("DRK", [E(1, .9f, 0, 10), E(2, .9f, 10, 0)], facing: MathF.PI / 4f);
        Harness.Case("DRK reads the player's facing: turned 45 degrees, neither enemy is on the line", Holds(c), Show(c));

        c = Call("SMN", [E(1, .9f, 0, 10), E(2, .9f, 2, 11)]);
        Harness.Case("SMN Summon Bahamut fires on a group of two within 30 yalms", Fires(c, null), Show(c));
        c = Call("SMN", [E(1, .9f, 0, 10), E(2, .9f, 0, 28)]);
        Harness.Case("SMN holds when no two enemies stand within 15 yalms of each other", Holds(c), Show(c));

        c = Call("PLD", [E(1, .9f, 0, 10)], [A(.4f, 0, 10)]);
        Harness.Case("PLD Phalanx fires for a 40% party member inside 15 yalms", Fires(c, null), Show(c));
        c = Call("PLD", [E(1, .9f, 0, 10)], [A(.4f, 0, 20)]);
        Harness.Case("PLD holds when the hurt party member is outside 15 yalms", Holds(c), Show(c));
        c = Call("PLD", [E(1, .9f, 0, 10)], [], hp: 0.4f);
        Harness.Case("PLD Phalanx fires when the player is below half HP", Fires(c, null), Show(c));

        c = Call("BRD", [E(1, .9f, 0, 10)], [A(.9f, 0, 10), A(.9f, 5, 5)]);
        Harness.Case("BRD Final Fantasia fires with two party members inside 30 yalms", Fires(c, null), Show(c));
        c = Call("BRD", [E(1, .9f, 0, 10)], [A(.2f, 0, 10)]);
        Harness.Case("BRD holds with one party member inside (a plain buff ignores HP)", Holds(c), Show(c));

        c = Call("BLM", [E(1, .9f, 0, 20)]);
        Harness.Case("BLM Soul Resonance fires with an enemy within 25 yalms", Fires(c, null), Show(c));
        c = Call("BLM", [E(1, .9f, 0, 20, invuln: true), E(2, .9f, 0, 30)]);
        Harness.Case("BLM holds when the only near enemy is invulnerable", Holds(c), Show(c));

        c = Call("MCH", [E(1, .1f, 0, 20, invuln: true), E(2, .9f, 0, 10)]);
        Harness.Case("an invulnerable 10% enemy is never a kill", Holds(c), Show(c));
        c = Call("MNK", [E(1, .1f, 0, 25)]);
        Harness.Case("MNK Meteodrive leaves an enemy 25 yalms away alone (reach 20, slack 1)", NotAsked(c), Show(c));
        c = Call("SAM", [E(1, .95f, 0, 4, kuzushi: true), E(2, .5f, 0, 15)]);
        Harness.Case("SAM fires at the Kuzushi target (killed outright) over a 50% enemy it cannot kill", Fires(c, 1), Show(c));
        c = Call("XYZ", [E(1, .1f, 0, 10)]);
        Harness.Case("an unknown job: nothing to decide", NotAsked(c), Show(c));
    }

    private static void TableAndTiming()
    {
        string[] missing = [.. JobKey.All.Where(j => !LimitBreakRule.Specs.ContainsKey(j))];
        Harness.Case("the rule knows the Limit Break of each of the 21 PvP jobs",
            missing.Length == 0 && LimitBreakRule.Specs.Count == 21, string.Join(",", missing));

        // Window opens at t=10: open until 11, the next decision no sooner than 13.5.
        double until = 10 + LimitBreakTiming.WindowSeconds, end = until;
        Harness.Case("no new decision while a fire window is open", !LimitBreakTiming.MayDecide(10.5, until, end, 10));
        Harness.Case("no new decision within the 2.5 s retry gap after a window", !LimitBreakTiming.MayDecide(13.4, until, end, 10));
        Harness.Case("a new decision once the retry gap has passed", LimitBreakTiming.MayDecide(13.5, until, end, 10));
        Harness.Case("the rule is asked at most every 0.25 s", !LimitBreakTiming.MayDecide(20.1, until, end, 20.0) && LimitBreakTiming.MayDecide(20.25, until, end, 20.0));
        Harness.Case("the first decision is allowed (no window yet)", LimitBreakTiming.MayDecide(5, 0, double.MinValue / 2, double.MinValue / 2));

        Harness.Canary("a 90% WAR is a kill for Marksman's Spite",
            LimitBreakRule.Kills(LimitBreakRule.Specs["MCH"], E(1, .9f, 0, 10)));
    }

    private static void Wiring()
    {
        string basic = Path.Combine(Program.SrcRoot, "PvPSolver", "Basic");
        string invoke = File.ReadAllText(Path.Combine(basic, "Rotations", "CustomRotation_Invoke.cs"));
        int fire = invoke.IndexOf("AutoLimitBreakCaller.TryFire(LimitBreakPvP", StringComparison.Ordinal);
        int gcd = invoke.IndexOf("gcdAction = GCD();", StringComparison.Ordinal);
        Harness.Case("the rotation offers the Limit Break before its GCD pick", fire >= 0 && gcd > fire, $"fire@{fire}, gcd@{gcd}");
        Harness.Case("the Limit Break is offered only in PvP, in combat, with the setting on",
            Regex.IsMatch(invoke, @"if\s*\(\s*DataCenter\.IsPvP\s*&&\s*DataCenter\.InCombat\s*&&\s*Service\.Config\.AutoLimitBreak\s*&&\s*AutoLimitBreakCaller\.TryFire\(LimitBreakPvP"));

        string targeting = File.ReadAllText(Path.Combine(basic, "Actions", "ActionTargetInfo.cs"));
        int pending = targeting.IndexOf("AutoLimitBreakCaller.PendingTarget", StringComparison.Ordinal);
        int sticky = targeting.IndexOf("FindStickyTarget(filtered);", StringComparison.Ordinal);
        Harness.Case("a pending Limit Break target goes first, ahead of the sticky-target hold", pending >= 0 && sticky > pending, $"pending@{pending}, sticky@{sticky}");

        string configs = File.ReadAllText(Path.Combine(basic, "Configuration", "Configs.cs"));
        Harness.Case("the setting exists and is on by default", Regex.IsMatch(configs, @"private static readonly bool _autoLimitBreak = true;"));
        string catalog = File.ReadAllText(Path.Combine(basic, "Decisions", "PvpSettingsCatalog.cs"));
        Harness.Case("the settings window lists the setting, on by default",
            Regex.IsMatch(catalog, @"Toggle\(Targeting,\s*""Attacks"",\s*""AutoLimitBreak"",\s*""[^""]+"",\s*(?:""[^""]*""\s*\+?\s*)+,\s*true\)"));

        string caller = File.ReadAllText(Path.Combine(basic, "Helpers", "AutoLimitBreakCaller.cs"));
        Harness.Case("an aimed Limit Break counts an enemy only when the game says it is usable on it AND in range and sight",
            Regex.IsMatch(caller, @"areaLb \? selfOk && dist <= lbRange : Usable\(limitBreak, b\.GameObjectId\) && InRangeAndSight\(limitBreak\.AdjustedID, b\)"));
        int sort = caller.IndexOf("enemies.Sort(", StringComparison.Ordinal);
        int decide = caller.IndexOf("LimitBreakRule.Decide(", StringComparison.Ordinal);
        Harness.Case("enemies reach the rule nearest first", sort >= 0 && decide > sort, $"sort@{sort}, decide@{decide}");
        Harness.Case("a failed fact read is caught and logged, never taking the rotation's frame",
            Regex.IsMatch(caller, @"try\s*\{\s*call = Decide\(limitBreak, me\);\s*\}\s*catch \(Exception ex\)\s*\{(?:(?!\breturn\b).)*PluginLog\.Debug(?:(?!\breturn\b).)*return false;", RegexOptions.Singleline));

        // Each job's generated LimitBreakPvP (its doc comment names the job, e.g. "<i>PvP</i> (MNK)") against the rule's entry for that job.
        string resx = File.ReadAllText(Path.Combine(Program.SrcRoot, "PvPSolver.SourceGenerators", "Properties", "Resources.resx"));
        var generated = new Dictionary<string, string>();
        foreach (Match m in Regex.Matches(resx, @"PvP&lt;/i&gt; \((\w{3})\)[^\n]*\n(?:[^\n]*\n){0,4}?private sealed protected override IBaseAction LimitBreakPvP =&gt; (\w+)PvP;"))
            generated[m.Groups[1].Value] = m.Groups[2].Value;
        static string Ident(string name) => string.Concat(name.Replace("'", "").Replace("-", "").Split(' ').Select(w => char.ToUpperInvariant(w[0]) + w[1..]));
        string[] wrong = [.. LimitBreakRule.Specs.Where(s => !generated.TryGetValue(s.Key, out string? g) || g != Ident(s.Value.Name))
            .Select(s => s.Key + "=" + Ident(s.Value.Name) + "/" + (generated.TryGetValue(s.Key, out string? g) ? g : "?"))];
        Harness.Case("each job's entry in the rule's table is that job's generated PvP Limit Break action",
            generated.Count == 21 && wrong.Length == 0, $"{generated.Count} generated; " + string.Join(",", wrong));
    }
}
