// RaidwideRegenPressHarness (2026-12-01): the movement guard of the WHM/AST raidwide regen locks.
//
// The live defect (2026-12-01, Mistwake WHM): the guard was `!pending && IsMoving()`, so once the
// lock's first press latched `pending` the guard was skipped and the lock re-queued the ~2 s
// Medica III cast on every moving tick until the 4 s latch expiry - 10 Medica III starts in ~6 s,
// 8 of them cancelled 0.1-0.4 s in. The gate now ignores the latch: a moving player never gets a
// press, latched or not; a standing player always did and still does.
//
// C1/C4/C5/C6 are RED against the old pending-aware code and GREEN after; C2/C3 are TRUTH cases,
// true before and after (characterization).

using System.Text.RegularExpressions;
using GluttonyCombo.AutoRotation;

namespace GluttonyCombo.RaidwideRegenPressHarness;

internal static class Program
{
    private static int _pass;
    private static int _fail;

    private static int Main()
    {
        Console.WriteLine("-- GluttonyCombo raidwide regen press gate harness --");

        // C1: the committed case - pending + moving + orbwalk off. The defect itself: the old
        // pending-aware guard let this through and re-pressed every tick until the 4 s expiry.
        Check("C1 pending + moving + orbwalk off -> no press (the re-press defect)",
            RaidwideRegenPressGate.MayPress(moving: true, orbwalkAllowed: false, pending: true) is false,
            "a latched lock must stand down while moving, like an unlatched one");

        // C2: the uncommitted case (characterization, green before and after).
        Check("C2 not pending + moving + orbwalk off -> no press",
            RaidwideRegenPressGate.MayPress(moving: true, orbwalkAllowed: false, pending: false) is false,
            "the pre-fix uncommitted behaviour is kept");

        // C3: standing -> press, latch state irrelevant (the timed fire must still happen).
        Check("C3 standing + pending -> press",
            RaidwideRegenPressGate.MayPress(moving: false, orbwalkAllowed: false, pending: true) is true,
            "the timed fire still happens when the player stands still");
        Check("C3b standing + not pending -> press",
            RaidwideRegenPressGate.MayPress(moving: false, orbwalkAllowed: false, pending: false) is true,
            "the uncommitted standing press is unchanged");

        // C4: orbwalk integration - a moving player whose orbwalker owns the movement may press.
        Check("C4 not pending + moving + orbwalk allowed -> press",
            RaidwideRegenPressGate.MayPress(moving: true, orbwalkAllowed: true, pending: false) is true,
            "the orbwalker-owns-movement case must keep pressing");

        // C5: a 40-tick sequence (50 ms ticks): standing 0-9, moving 10-29, standing 30-39;
        // the latch sets at tick 5. Exactly ticks 0-9 and 30-39 may press, zero on 10-29. The
        // old pending-aware guard allowed all 40 (pending true from tick 5 covers the move).
        var allowed = new List<int>();
        bool pending = false;
        for (int tick = 0; tick < 40; tick++)
        {
            if (tick == 5)
                pending = true;
            bool moving = tick is >= 10 and < 30;
            if (RaidwideRegenPressGate.MayPress(moving, orbwalkAllowed: false, pending))
                allowed.Add(tick);
        }

        var expected = Enumerable.Range(0, 10).Concat(Enumerable.Range(30, 10)).ToList();
        Check("C5 40-tick walk sequence presses only on the standing ticks (0-9, 30-39)",
            allowed.SequenceEqual(expected),
            $"allowed ticks: [{string.Join(",", allowed)}]");

        // C6: source text - both locks route the guard through the gate and the old inline
        // pending-aware guard is gone (read the shipped source, like CancelledCastHarness).
        var root = FindRepoRoot();
        var controller = Read(Path.Combine(root, "src", "GluttonyCombo", "GluttonyCombo", "AutoRotation",
            "AutoRotationController.cs"));
        foreach (var (job, method) in new[] { ("WHM", "WhmRaidwideRegenLock"), ("AST", "AstRaidwideRegenLock") })
        {
            var body = MethodBody(controller, method)
                       ?? Fail($"could not extract {method} from AutoRotationController.cs");
            Check($"C6 {job}: {method} consults RaidwideRegenPressGate.MayPress",
                body.Contains("RaidwideRegenPressGate.MayPress("),
                "the movement decision must go through the gate");
            Check($"C6 {job}: {method} has no inline pending-aware movement guard",
                !body.Contains("RegenPending && IsMoving()"),
                "the old guard must be replaced, not kept");
        }

        Console.WriteLine($"{_pass} passed, {_fail} failed");
        if (_fail == 0)
            Console.WriteLine("OK");
        return _fail == 0 ? 0 : 1;
    }

    private static void Check(string name, bool ok, string detail)
    {
        Console.WriteLine($"{(ok ? "PASS" : "FAIL")} {name}");
        if (!ok)
        {
            _fail++;
            Console.WriteLine($"     {detail}");
        }
        else
            _pass++;
    }

    private static string Fail(string message)
    {
        _fail++;
        Console.WriteLine($"FAIL {message}");
        return "";
    }

    private static string Read(string path)
    {
        if (!File.Exists(path))
            throw new FileNotFoundException("source file not found: " + path);
        return StripLineComments(File.ReadAllText(path));
    }

    /// <summary>Line comments become spaces (offsets preserved enough for brace matching).</summary>
    private static string StripLineComments(string s)
    {
        var o = new char[s.Length];
        for (var i = 0; i < s.Length; i++)
        {
            if (s[i] == '/' && i + 1 < s.Length && s[i + 1] == '/')
            {
                while (i < s.Length && s[i] != '\n') { o[i] = ' '; i++; }
                if (i < s.Length) o[i] = '\n';
                continue;
            }

            o[i] = s[i];
        }

        return new string(o);
    }

    /// <summary>The body of `... Name(...)` in <paramref name="source"/>, or null.</summary>
    private static string? MethodBody(string source, string name)
    {
        var m = Regex.Match(source, $@"\b\w[\w<>,\s\[\]?]*\s{name}\s*\(");
        if (!m.Success)
            return null;

        var openParen = source.IndexOf('(', m.Index);
        var closeParen = Match(source, openParen, '(', ')');
        if (closeParen < 0)
            return null;

        var j = closeParen + 1;
        while (j < source.Length && char.IsWhiteSpace(source[j])) j++;
        if (j >= source.Length || source[j] != '{')
            return null;

        var end = Match(source, j, '{', '}');
        return end < 0 ? null : source[(j + 1)..end];
    }

    private static int Match(string s, int open, char o, char c)
    {
        var depth = 0;
        for (var i = open; i < s.Length; i++)
        {
            if (s[i] == o) depth++;
            else if (s[i] == c && --depth == 0) return i;
        }

        return -1;
    }

    private static string FindRepoRoot()
    {
        for (var d = new DirectoryInfo(AppContext.BaseDirectory); d != null; d = d.Parent!)
        {
            if (File.Exists(Path.Combine(d.FullName, "src", "GluttonyCombo", "GluttonyCombo.slnx")))
                return d.FullName;
        }

        throw new DirectoryNotFoundException(
            "lalalazy repo root (src/GluttonyCombo/GluttonyCombo.slnx) not found above " + AppContext.BaseDirectory);
    }
}
