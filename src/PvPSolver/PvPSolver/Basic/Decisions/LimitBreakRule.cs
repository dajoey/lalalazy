namespace RotationSolver.Decisions;

/// <summary>How a job's PvP Limit Break lands, which decides which facts the rule weighs.</summary>
public enum LimitBreakKind
{
    /// <summary>One enemy (MCH, MNK, NIN).</summary>
    Target,

    /// <summary>One enemy plus every enemy within <see cref="LimitBreakSpec.Radius"/> of it (SAM, VPR).</summary>
    Splash,

    /// <summary>A line from the player toward one enemy (WHM).</summary>
    Line,

    /// <summary>A cone from the player toward one enemy (WAR).</summary>
    Cone,

    /// <summary>A line in front of and behind the player, along the player's facing (DRK).</summary>
    LineBoth,

    /// <summary>An area around the player (DNC, RPR, GNB, PCT).</summary>
    SelfArea,

    /// <summary>Placed by PvP Solver on the biggest enemy group (SMN).</summary>
    GroundAuto,

    /// <summary>Heals allies and damages enemies around where PvP Solver places it (RDM).</summary>
    TeamMixed,

    /// <summary>Team defence around the player or where PvP Solver places it (SGE, PLD).</summary>
    TeamDef,

    /// <summary>Team buff around the player (AST, BRD, SCH).</summary>
    TeamBuff,

    /// <summary>A buff on the player only (BLM).</summary>
    SelfBuff,

    /// <summary>An escape (DRG).</summary>
    Escape,
}

/// <summary>
/// One job's PvP Limit Break, from the game's Action sheet and description (patch 7.x). <see cref="Potency"/> is
/// roughly the damage dealt before mitigation; <see cref="Reach"/> is how far away its enemy target may be;
/// <see cref="Protects"/>: it heals, shields or cuts damage taken, so a hurt ally inside it is a reason to fire.
/// </summary>
public sealed record LimitBreakSpec(
    string Name,
    LimitBreakKind Kind,
    float Potency = 0f,
    float Reach = 25f,
    float Radius = 0f,
    float Length = 0f,
    float Width = 0f,
    float HalfAngle = 0f,
    bool IgnoresGuard = false,
    bool RemovesGuard = false,
    float ExecuteBelow = 0f,
    bool KuzushiKills = false,
    bool Protects = false,
    float AllyRadius = 0f);

/// <summary>
/// One enemy in view. <see cref="Hp"/> is the real HP ratio and <see cref="HpNow"/> the real HP left;
/// <see cref="Dx"/>/<see cref="Dz"/> are yalms relative to the player (x east, z south); <see cref="OnPlayer"/>: it is
/// targeting the player; <see cref="Kuzushi"/>: it carries the player's Kuzushi; <see cref="LimitBreakOk"/>: the game
/// says the Limit Break can be used on it right now.
/// </summary>
public readonly record struct LimitBreakEnemy(
    ulong Id,
    float Hp,
    uint HpNow,
    float Dist,
    float Dx,
    float Dz,
    bool Guard,
    bool Invuln,
    bool OnPlayer,
    bool Kuzushi,
    bool LimitBreakOk);

/// <summary>A party member (never an alliance member: party Limit Break effects reach the party only). Real HP ratio.</summary>
public readonly record struct LimitBreakAlly(float Hp, float Dist);

public enum LimitBreakVerdict
{
    /// <summary>Not ready, or nothing the Limit Break could be used on: nothing to decide.</summary>
    NotAsked,

    Hold,

    Fire,
}

/// <summary>The rule's call: fire at <see cref="Target"/> (null for a Limit Break with no enemy target) or hold, and why.</summary>
public readonly record struct LimitBreakCall(LimitBreakVerdict Verdict, ulong? Target, string Why)
{
    public static readonly LimitBreakCall NotAsked = new(LimitBreakVerdict.NotAsked, null, "not-asked");

    public static LimitBreakCall Hold(string why) => new(LimitBreakVerdict.Hold, null, why);

    public static LimitBreakCall Fire(ulong? target, string why) => new(LimitBreakVerdict.Fire, target, why);
}

/// <summary>
/// When PvP Solver fires the player's PvP Limit Break, decided by code alone. This is the plain Limit Break rule
/// fixed on 2026-11-06 and run beside the decision model until that model was removed (ops pvp-jev questions.py
/// <c>plain_lb_call</c>), ported unchanged:
/// <list type="bullet">
/// <item>Enemy-target kinds (target, splash, line, cone): candidates are enemies the game allows it on, within the
/// Limit Break's reach (plus 1 yalm), not invulnerable, and Guarded only when it ignores or removes Guard. Fire at a kill
/// (an execute, the player's Kuzushi, or damage at least the HP left), lowest HP first; with no kill, a splash, line
/// or cone fires at the candidate that also catches another enemy, most caught first; otherwise hold.</item>
/// <item>Line both ways: fire when the facing line catches two or more enemies.</item>
/// <item>Area around the player: fire when two or more enemies stand inside; one that protects also fires when a
/// party member inside it, or the player, is below half HP.</item>
/// <item>Placed on a group: fire when the biggest enemy group within 30 yalms is two or more.</item>
/// <item>Team kinds: protecting ones fire when a party member inside or the player is below half HP; plain buffs
/// fire when two or more party members are inside.</item>
/// <item>Self buff: fire when an enemy that can be hurt is within 25 yalms. Escape: fire when an enemy is
/// attacking the player.</item>
/// </list>
/// Pure: no game types, so the harness proves it offline.
/// </summary>
public static class LimitBreakRule
{
    /// <summary>Below this HP ratio a protecting Limit Break fires for the player or a party member inside it.</summary>
    public const float HurtBelow = 0.5f;

    /// <summary>Slack on an enemy-target Limit Break's reach (positions move between the read and the use).</summary>
    public const float ReachSlack = 1f;

    /// <summary>How far a placed Limit Break looks for an enemy group, and a self buff for an enemy.</summary>
    public const float GroupRange = 30f;

    public const float SelfBuffRange = 25f;

    /// <summary>Every PvP Limit Break, keyed by the job's abbreviation.</summary>
    public static readonly IReadOnlyDictionary<string, LimitBreakSpec> Specs = new Dictionary<string, LimitBreakSpec>
    {
        ["MCH"] = new("Marksman's Spite", LimitBreakKind.Target, Potency: 40000f, Reach: 50f),
        ["MNK"] = new("Meteodrive", LimitBreakKind.Target, Potency: 24000f, Reach: 20f, RemovesGuard: true),
        ["NIN"] = new("Seiton Tenchu", LimitBreakKind.Target, Potency: 12000f, Reach: 20f, IgnoresGuard: true, ExecuteBelow: 0.5f),
        ["SAM"] = new("Zantetsuken", LimitBreakKind.Splash, Potency: 24000f, Reach: 20f, Radius: 5f, IgnoresGuard: true, KuzushiKills: true),
        ["VPR"] = new("World-swallower", LimitBreakKind.Splash, Potency: 15000f, Reach: 20f, Radius: 5f),
        ["WHM"] = new("Afflatus Purgation", LimitBreakKind.Line, Potency: 18000f, Reach: 40f, Length: 40f, Width: 6f),
        ["WAR"] = new("Primal Scream", LimitBreakKind.Cone, Reach: 12f, Length: 12f, HalfAngle: 45f),
        ["DRK"] = new("Eventide", LimitBreakKind.LineBoth, Length: 30f, Width: 6f),
        ["DNC"] = new("Contradance", LimitBreakKind.SelfArea, Radius: 15f),
        ["RPR"] = new("Tenebrae Lemurum", LimitBreakKind.SelfArea, Radius: 10f),
        ["GNB"] = new("Relentless Rush", LimitBreakKind.SelfArea, Potency: 4500f, Radius: 6f),
        ["PCT"] = new("Advent of Chocobastion", LimitBreakKind.SelfArea, Radius: 15f, Protects: true, AllyRadius: 8f),
        ["SMN"] = new("Summon Bahamut", LimitBreakKind.GroundAuto, Radius: 15f),
        ["RDM"] = new("Southern Cross", LimitBreakKind.TeamMixed, Potency: 12000f, Radius: 15f, Protects: true),
        ["SGE"] = new("Mesotes", LimitBreakKind.TeamDef, Radius: 5f, Protects: true),
        ["PLD"] = new("Phalanx", LimitBreakKind.TeamDef, Radius: 15f, Protects: true),
        ["AST"] = new("Celestial River", LimitBreakKind.TeamBuff, Radius: 15f, Protects: true),
        ["BRD"] = new("Final Fantasia", LimitBreakKind.TeamBuff, Radius: 30f),
        ["SCH"] = new("Seraphism", LimitBreakKind.TeamBuff, Radius: 30f, Protects: true),
        ["BLM"] = new("Soul Resonance", LimitBreakKind.SelfBuff),
        ["DRG"] = new("Sky High", LimitBreakKind.Escape),
    };

    /// <summary>
    /// The call for the player's Limit Break. <paramref name="ready"/>: the game says it can be used on the player or
    /// on at least one enemy; <paramref name="selfOk"/>: on the player (or, placed, with no target);
    /// <paramref name="playerHp"/> is the real HP ratio; <paramref name="facing"/> the game's rotation in radians
    /// (0 faces +z).
    /// </summary>
    public static LimitBreakCall Decide(string job, bool ready, bool selfOk, float playerHp, float facing,
        IReadOnlyList<LimitBreakEnemy> enemies, IReadOnlyList<LimitBreakAlly> party)
    {
        if (!ready || !Specs.TryGetValue(job, out LimitBreakSpec? spec))
        {
            return LimitBreakCall.NotAsked;
        }

        switch (spec.Kind)
        {
            case LimitBreakKind.Target:
            case LimitBreakKind.Splash:
            case LimitBreakKind.Line:
            case LimitBreakKind.Cone:
                return AtEnemy(spec, enemies);
        }

        if (!selfOk)
        {
            return LimitBreakCall.NotAsked;
        }

        switch (spec.Kind)
        {
            case LimitBreakKind.LineBoth:
            {
                (float fx, float fz) = (MathF.Sin(facing), MathF.Cos(facing));
                int hit = enemies.Count(e => InLine(e.Dx, e.Dz, fx, fz, spec.Length, spec.Width, both: true));
                return hit >= 2 ? LimitBreakCall.Fire(null, "line-2+") : LimitBreakCall.Hold("line-under-2");
            }

            case LimitBreakKind.SelfArea:
            {
                if (enemies.Count(e => D(e.Dist) <= spec.Radius) >= 2)
                {
                    return LimitBreakCall.Fire(null, "area-2+");
                }

                float allyRadius = spec.AllyRadius > 0f ? spec.AllyRadius : spec.Radius;
                return spec.Protects && SomeoneHurt(party, allyRadius, playerHp)
                    ? LimitBreakCall.Fire(null, "protect")
                    : LimitBreakCall.Hold("area-under-2");
            }

            case LimitBreakKind.GroundAuto:
            {
                int best = 0;
                foreach (LimitBreakEnemy e in enemies)
                {
                    if (D(e.Dist) > GroupRange)
                    {
                        continue;
                    }

                    int group = 1 + enemies.Count(x => x.Id != e.Id && Dist(x.Dx, x.Dz, e.Dx, e.Dz) <= spec.Radius);
                    best = Math.Max(best, group);
                }

                return best >= 2 ? LimitBreakCall.Fire(null, "group-2+") : LimitBreakCall.Hold("group-under-2");
            }

            case LimitBreakKind.TeamMixed:
            case LimitBreakKind.TeamDef:
            case LimitBreakKind.TeamBuff:
            {
                if (spec.Protects)
                {
                    return SomeoneHurt(party, spec.Radius, playerHp) ? LimitBreakCall.Fire(null, "protect") : LimitBreakCall.Hold("nobody-hurt");
                }

                return party.Count(a => D(a.Dist) <= spec.Radius) >= 2
                    ? LimitBreakCall.Fire(null, "buff-2+")
                    : LimitBreakCall.Hold("buff-under-2");
            }

            case LimitBreakKind.SelfBuff:
                return enemies.Any(e => D(e.Dist) <= SelfBuffRange && !e.Invuln)
                    ? LimitBreakCall.Fire(null, "enemy-near")
                    : LimitBreakCall.Hold("no-enemy-near");

            case LimitBreakKind.Escape:
                return enemies.Any(e => e.OnPlayer) ? LimitBreakCall.Fire(null, "on-player") : LimitBreakCall.Hold("nobody-on-player");
        }

        return LimitBreakCall.NotAsked;
    }

    /// <summary>Would this Limit Break kill this enemy outright: an execute, the player's Kuzushi, or damage at least its HP left.</summary>
    public static bool Kills(LimitBreakSpec spec, LimitBreakEnemy e)
    {
        if (e.Invuln)
        {
            return false;
        }

        if (spec.ExecuteBelow > 0f && e.Hp < spec.ExecuteBelow)
        {
            return true;
        }

        if (spec.KuzushiKills && e.Kuzushi)
        {
            return true;
        }

        return spec.Potency > 0f && spec.Potency >= e.HpNow;
    }

    private static LimitBreakCall AtEnemy(LimitBreakSpec spec, IReadOnlyList<LimitBreakEnemy> enemies)
    {
        var candidates = enemies
            .Where(e => e.LimitBreakOk && D(e.Dist) <= spec.Reach + ReachSlack && !e.Invuln
                        && (!e.Guard || spec.IgnoresGuard || spec.RemovesGuard))
            .ToList();
        if (candidates.Count == 0)
        {
            return LimitBreakCall.NotAsked;
        }

        LimitBreakEnemy[] kills = [.. candidates.Where(e => Kills(spec, e))];
        if (kills.Length > 0)
        {
            LimitBreakEnemy kill = kills.OrderBy(e => e.Hp).ThenBy(e => D(e.Dist)).First();
            return LimitBreakCall.Fire(kill.Id, "kill");
        }

        if (spec.Kind != LimitBreakKind.Target)
        {
            // OrderBy is stable: equal (caught, HP) keeps the enemies' input order (the caller passes them nearest first).
            LimitBreakEnemy best = candidates.OrderByDescending(e => Caught(spec, e, enemies)).ThenBy(e => e.Hp).First();
            if (Caught(spec, best, enemies) >= 1)
            {
                return LimitBreakCall.Fire(best.Id, "catch-2+");
            }
        }

        return LimitBreakCall.Hold("no-kill-no-catch");
    }

    /// <summary>How many OTHER enemies a splash, line or cone aimed at <paramref name="at"/> also catches.</summary>
    public static int Caught(LimitBreakSpec spec, LimitBreakEnemy at, IReadOnlyList<LimitBreakEnemy> enemies)
    {
        if (spec.Kind == LimitBreakKind.Splash)
        {
            return enemies.Count(x => x.Id != at.Id && Dist(x.Dx, x.Dz, at.Dx, at.Dz) <= spec.Radius);
        }

        (float ux, float uz) = Unit(at.Dx, at.Dz);
        return spec.Kind switch
        {
            LimitBreakKind.Line => enemies.Count(x => x.Id != at.Id && InLine(x.Dx, x.Dz, ux, uz, spec.Length, spec.Width, both: false)),
            LimitBreakKind.Cone => enemies.Count(x => x.Id != at.Id && InCone(x.Dx, x.Dz, ux, uz, spec.Length, spec.HalfAngle)),
            _ => 0,
        };
    }

    private static bool SomeoneHurt(IReadOnlyList<LimitBreakAlly> party, float radius, float playerHp) =>
        playerHp < HurtBelow || party.Any(a => D(a.Dist) <= radius && a.Hp < HurtBelow);

    /// <summary>Distance in yalms, never negative (the game subtracts hitbox radii).</summary>
    private static float D(float dist) => MathF.Max(0f, dist);

    private static float Dist(float ax, float az, float bx, float bz) => MathF.Sqrt(((ax - bx) * (ax - bx)) + ((az - bz) * (az - bz)));

    private static (float X, float Z) Unit(float x, float z)
    {
        float d = MathF.Sqrt((x * x) + (z * z));
        if (d == 0f)
        {
            d = 1f;
        }

        return (x / d, z / d);
    }

    /// <summary>Inside a line of this length and width from the player along (dx, dz); <paramref name="both"/>: also behind.</summary>
    public static bool InLine(float px, float pz, float dx, float dz, float length, float width, bool both)
    {
        float along = (px * dx) + (pz * dz);
        float across = MathF.Abs((px * dz) - (pz * dx));
        float lo = both ? -length : 0f;
        return lo <= along && along <= length && across <= (width / 2f) + 0.5f;
    }

    /// <summary>Inside a cone of this length and half angle (degrees) from the player along (dx, dz).</summary>
    public static bool InCone(float px, float pz, float dx, float dz, float length, float halfAngle)
    {
        float d = MathF.Sqrt((px * px) + (pz * pz));
        if (d < 0.5f)
        {
            return true;
        }

        if (d > length)
        {
            return false;
        }

        float cos = ((px * dx) + (pz * dz)) / d;
        return cos >= MathF.Cos(halfAngle * MathF.PI / 180f);
    }
}

/// <summary>
/// Fire-window timing for the automatic Limit Break. A "fire" call opens a window of <see cref="WindowSeconds"/> in
/// which the Limit Break is offered on every frame the game says it is usable (the rotation only gets some frames to
/// act, so a single frame is not enough). The rule is asked again no sooner than <see cref="RetrySeconds"/> after a
/// window's end, so a use the game rejects never stalls the rotation, and at most every <see cref="DecideEverySeconds"/>.
/// </summary>
public static class LimitBreakTiming
{
    public const double WindowSeconds = 1.0;
    public const double RetrySeconds = 2.5;
    public const double DecideEverySeconds = 0.25;

    /// <summary>May the rule be asked now: no window open, the retry gap after the last window passed, and not asked in the last <see cref="DecideEverySeconds"/>.</summary>
    public static bool MayDecide(double now, double windowUntil, double lastWindowEnd, double lastDecided) =>
        now >= windowUntil && now - lastWindowEnd >= RetrySeconds && now - lastDecided >= DecideEverySeconds;
}
