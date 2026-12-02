// Predicted-HP tracker cases (GluttonyCombo 1.0.4.347; source cases C9-C11 in 1.0.4.348).
//
// Defect: every hit seen on the wire is recorded as a pending HP change and is only cleared when the
// matching "effect resolved" packet is recognised. When that packet is not recognised (opcode table out
// of step with the game build), no entry is ever cleared, so the predicted HP is the real HP minus all
// direct damage dealt in the fight. It reaches 0 once the enemy is at about half health, the enemy filter
// drops it, and the auto-rotation stops attacking while manual presses still work.
//
// Semantics under test: an entry stops counting MaxAgeMs after it was recorded, whatever the packets do;
// a hit still in flight keeps counting (overkill avoidance is unchanged).
//
// Cases C9-C11 read the shipped source as text (the way CancelledCastHarness does) and assert that no
// HP decoded from a network packet reaches SimpleTargetState: the tracker's HP comes only from the game
// object's own CurrentHp plus in-flight pending changes, recomputed every framework tick, so a wrong
// opcode table can no longer put a wrong HP in front of the rotation.

using GluttonyCombo.Data;

var failures = 0;

void Check(string name, bool ok, string detail = "")
{
    if (!ok) failures++;
    Console.WriteLine($"{(ok ? "PASS" : "FAIL")}  {name}{(ok || detail.Length == 0 ? "" : "  [" + detail + "]")}");
}

const ulong Boss = 0x40006F79;
const ulong Other = 0x40006F81;

// ---- 1. replay of the failing pull: 12,156,648 HP boss, a party hit every 250 ms, the game applies each
//         hit 600 ms after the effect, and no resolving packet is ever recognised.
{
    const long maxHp = 12_156_648;
    const int hit = 24_000;           // ~96k party DPS from direct hits
    const long applyDelayMs = 600;
    var pending = new List<PendingHPChange>();
    var applied = new List<(long AtMs, int Value)>();
    long realHp = maxHp;
    double? predictedZeroAtPct = null;
    long now = 0;
    for (; now <= 130_000 && realHp > 0; now += 50)
    {
        if (now % 250 == 0)
        {
            pending.Add(new PendingHPChange(Boss, hit, false, now, (uint)(now / 250)));
            applied.Add((now + applyDelayMs, hit));
        }

        for (var i = applied.Count - 1; i >= 0; i--)
            if (applied[i].AtMs <= now)
            {
                realHp = Math.Max(0, realHp - applied[i].Value);
                applied.RemoveAt(i);
            }

        PendingHpLedger.Prune(pending, now);
        var predicted = PendingHpLedger.PredictedHp(pending, Boss, realHp, maxHp);
        if (predicted == 0 && predictedZeroAtPct is null)
            predictedZeroAtPct = 100.0 * realHp / maxHp;
    }

    var zeroAt = predictedZeroAtPct ?? 0;
    // In flight at 4 hits/s for up to 1.5 s is at most ~150k = ~1.2% of this boss.
    Check("replay: predicted HP does not reach 0 while the boss is above 2% real HP",
        zeroAt < 2.0, $"predicted HP hit 0 at {zeroAt:F1}% real HP");
    Check("replay: the pending list stays bounded (old entries are pruned)",
        pending.Count <= (int)(PendingHpLedger.MaxAgeMs / 250) + 1, $"{pending.Count} entries left");
}

// ---- 2. a hit still in flight keeps counting (overkill avoidance)
{
    var pending = new List<PendingHPChange> { new(Boss, 12_000, false, 1_000, 1) };
    PendingHpLedger.Prune(pending, 1_200);
    Check("in-flight hit 200 ms old: predicted HP = current - hit",
        PendingHpLedger.PredictedHp(pending, Boss, 50_000, 100_000) == 38_000);
    Check("in-flight hit larger than current HP: predicted 0",
        PendingHpLedger.PredictedHp(pending, Boss, 10_000, 100_000) == 0);
}

// ---- 3. the expiry boundary
{
    var pending = new List<PendingHPChange>
    {
        new(Boss, 1_000, false, 0, 1),
        new(Boss, 2_000, false, 1, 2),
    };
    PendingHpLedger.Prune(pending, PendingHpLedger.MaxAgeMs);
    Check("entry exactly MaxAgeMs old is dropped, one 1 ms younger stays",
        pending.Count == 1 && pending[0].value == 2_000);
}

// ---- 4. heals add, clamped to max; other objects are ignored
{
    var pending = new List<PendingHPChange>
    {
        new(Boss, 5_000, true, 0, 1),
        new(Other, 90_000, false, 0, 2),
    };
    Check("heal adds and clamps to max HP",
        PendingHpLedger.PredictedHp(pending, Boss, 98_000, 100_000) == 100_000);
    Check("another object's damage does not touch this one",
        PendingHpLedger.PredictedHp(pending, Boss, 50_000, 100_000) == 55_000);
}

// ---- 5. many large in-flight hits do not overflow the sum
{
    var pending = new List<PendingHPChange>();
    for (var i = 0; i < 30_000; i++)
        pending.Add(new PendingHPChange(Boss, 100_000, false, 0, (uint)i));
    Check("30,000 hits of 100k sum without overflow (predicted 0, not a wrapped value)",
        PendingHpLedger.PredictedHp(pending, Boss, 1_000_000, 10_000_000) == 0);
}

// ---- C9-C11 (source text): no HP decoded from a network packet is written into SimpleTargetState ----
{
    var root = FindRepoRoot();
    var src = Path.Combine(root, "src", "GluttonyCombo", "GluttonyCombo", "Data");
    var watching = StripLineComments(File.ReadAllText(Path.Combine(src, "ActionWatching.cs")));
    var state = StripLineComments(File.ReadAllText(Path.Combine(src, "SimpleTargetState.cs")));

    Check("C9: ActionWatching.cs never calls UpdateNaturalRegenTick (no packet-decoded HP write)",
        !watching.Contains("UpdateNaturalRegenTick("));
    Check("C10: SimpleTargetState.cs no longer defines UpdateNaturalRegenTick",
        !state.Contains("UpdateNaturalRegenTick"));

    const string removeBySequence = "PendingHPChanges.RemoveAll(x => x.globalSequence == globalSequence)";
    var occurrences = CountOccurrences(watching, removeBySequence);
    Check("C11: pending entries are still cleared by global sequence in exactly two places " +
          "(the effect-resolved branch and the 1.5 s timeout)",
        occurrences == 2, $"{occurrences} occurrences of the RemoveAll");
    var resolved = watching.IndexOf("Effect Resolved", StringComparison.Ordinal);
    var nextBranch = resolved < 0 ? -1 : watching.IndexOf("if (opCodeName", resolved, StringComparison.Ordinal);
    Check("C11: the effect-resolved branch still clears one pending entry by global sequence",
        resolved >= 0 && nextBranch > resolved && watching[resolved..nextBranch].Contains(removeBySequence));
}

Console.WriteLine(failures == 0 ? "OK" : $"{failures} FAILED");
return failures == 0 ? 0 : 1;

static string FindRepoRoot()
{
    for (var d = new DirectoryInfo(AppContext.BaseDirectory); d != null; d = d.Parent!)
    {
        if (File.Exists(Path.Combine(d.FullName, "src", "GluttonyCombo", "GluttonyCombo.slnx")))
            return d.FullName;
    }

    throw new DirectoryNotFoundException(
        "lalalazy repo root (src/GluttonyCombo/GluttonyCombo.slnx) not found above " + AppContext.BaseDirectory);
}

/// <summary>Line comments become spaces, so a match never lands on commented-out code.</summary>
static string StripLineComments(string s)
{
    var o = s.ToCharArray();
    for (var i = 0; i < s.Length; i++)
    {
        if (s[i] == '/' && i + 1 < s.Length && s[i + 1] == '/')
        {
            while (i < s.Length && s[i] != '\n')
            {
                o[i] = ' ';
                i++;
            }
        }
    }

    return new string(o);
}

static int CountOccurrences(string s, string needle)
{
    var count = 0;
    for (var i = s.IndexOf(needle, StringComparison.Ordinal);
         i >= 0;
         i = s.IndexOf(needle, i + needle.Length, StringComparison.Ordinal))
        count++;
    return count;
}
