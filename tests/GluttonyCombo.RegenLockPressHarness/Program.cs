// RegenLockPressHarness: verifies that WHM/AST raidwide regen locks set
// AutoRotationController.RegenLockPressing around their own UseAction(regen) call
// and that ActionReplacer.GetAdjustedActionDetour bypasses combo replacement when set.

using System.Text.RegularExpressions;

namespace GluttonyCombo.RegenLockPressHarness;

internal static class Program
{
    private static int _pass;
    private static int _fail;

    private static int Main()
    {
        Console.WriteLine("-- GluttonyCombo regen-lock press harness --");

        var root = FindRepoRoot();
        var src = Path.Combine(root, "src", "GluttonyCombo", "GluttonyCombo");
        var controller = Read(Path.Combine(src, "AutoRotation", "AutoRotationController.cs"));
        var replacer = Read(Path.Combine(src, "Core", "ActionReplacer.cs"));

        // C1: AutoRotationController.cs declares `internal static bool RegenLockPressing;` exactly once.
        var declCount = Regex.Matches(controller, @"\binternal\s+static\s+bool\s+RegenLockPressing\s*;").Count;
        var exactDeclCount = CountOccurrences(controller, "internal static bool RegenLockPressing;");
        Check(
            "C1: AutoRotationController.cs declares `internal static bool RegenLockPressing;` exactly once",
            declCount == 1 && exactDeclCount == 1,
            $"declCount={declCount}, exactDeclCount={exactDeclCount}");

        // C2: `RegenLockPressing = true;` appears exactly twice in AutoRotationController.cs,
        // each inside `try {` and followed within 6 lines by `UseAction(`, paired with
        // `finally { RegenLockPressing = false; }`, one in WhmRaidwideRegenLock, one in AstRaidwideRegenLock.
        var wholeFileTrueCount = CountOccurrences(controller, "RegenLockPressing = true;");
        var whmOk = CheckLockTryFinally(controller, "WhmRaidwideRegenLock", out var whmDetail);
        var astOk = CheckLockTryFinally(controller, "AstRaidwideRegenLock", out var astDetail);
        Check(
            "C2: AutoRotationController.cs wraps both WHM and AST lock UseAction calls in try { RegenLockPressing = true; ... } finally { RegenLockPressing = false; }",
            wholeFileTrueCount == 2 && whmOk && astOk,
            $"wholeFileTrueCount={wholeFileTrueCount}; WHM=({whmDetail}); AST=({astDetail})");

        // C3: ActionReplacer.cs contains `if (AutoRotationController.RegenLockPressing) return actionID;`
        // inside GetAdjustedActionDetour, before the first Service.ActionReplacer or combo lookup.
        var detour = MethodBody(replacer, "GetAdjustedActionDetour");
        var c3Ok = false;
        var c3Detail = "GetAdjustedActionDetour not found";
        if (detour is not null)
        {
            const string guard = "if (AutoRotationController.RegenLockPressing) return actionID;";
            var guardIdx = detour.IndexOf(guard, StringComparison.Ordinal);
            string[] lookups =
            [
                "Service.ActionReplacer",
                "FilteredCombos",
                "EzThrottler",
                "LastActionInvokeFor",
                "GetAdjustedAction(",
                "MandragoraHoldForButton",
            ];
            var firstLookupIdx = int.MaxValue;
            var firstLookupToken = "";
            foreach (var token in lookups)
            {
                var idx = detour.IndexOf(token, StringComparison.Ordinal);
                if (idx >= 0 && idx < firstLookupIdx)
                {
                    firstLookupIdx = idx;
                    firstLookupToken = token;
                }
            }

            c3Ok = guardIdx >= 0 && firstLookupIdx < int.MaxValue && guardIdx < firstLookupIdx;
            c3Detail = $"guardIdx={guardIdx}, firstLookup={firstLookupToken}@{firstLookupIdx}";
        }

        Check(
            "C3: ActionReplacer.GetAdjustedActionDetour short-circuits on AutoRotationController.RegenLockPressing before any combo lookup",
            c3Ok,
            c3Detail);

        Console.WriteLine(_fail == 0
            ? $"OK ({_pass} checks)"
            : $"FAILED ({_fail} of {_pass + _fail})");
        return _fail == 0 ? 0 : 1;
    }

    private static bool CheckLockTryFinally(string source, string methodName, out string detail)
    {
        var body = MethodBody(source, methodName);
        if (body is null)
        {
            detail = "method not found";
            return false;
        }

        var countInMethod = CountOccurrences(body, "RegenLockPressing = true;");
        if (countInMethod != 1)
        {
            detail = $"RegenLockPressing = true; count={countInMethod}";
            return false;
        }

        var setIdx = body.IndexOf("RegenLockPressing = true;", StringComparison.Ordinal);
        foreach (Match m in Regex.Matches(body, @"\btry\s*\{"))
        {
            var tryOpen = body.IndexOf('{', m.Index);
            var tryClose = Match(body, tryOpen, '{', '}');
            if (tryClose < 0)
                continue;

            if (setIdx <= tryOpen || setIdx >= tryClose)
                continue;

            var afterSet = body[setIdx..tryClose];
            var useActionIdx = afterSet.IndexOf("UseAction(", StringComparison.Ordinal);
            if (useActionIdx < 0)
            {
                detail = "UseAction( not found inside try block after RegenLockPressing = true;";
                return false;
            }

            var linesBetween = CountNewlines(afterSet[..useActionIdx]);
            if (linesBetween > 6)
            {
                detail = $"UseAction( is {linesBetween} lines after RegenLockPressing = true; (limit 6)";
                return false;
            }

            var tail = body[(tryClose + 1)..];
            var finallyMatch = Regex.Match(tail, @"^\s*finally\s*\{\s*RegenLockPressing\s*=\s*false;\s*\}");
            if (!finallyMatch.Success)
            {
                detail = "try block not paired with finally { RegenLockPressing = false; }";
                return false;
            }

            detail = $"ok (UseAction +{linesBetween} lines)";
            return true;
        }

        detail = "RegenLockPressing = true; not inside try { ... }";
        return false;
    }

    private static int CountOccurrences(string text, string needle)
    {
        var count = 0;
        var pos = 0;
        while ((pos = text.IndexOf(needle, pos, StringComparison.Ordinal)) >= 0)
        {
            count++;
            pos += needle.Length;
        }

        return count;
    }

    private static int CountNewlines(string text)
    {
        var n = 0;
        foreach (var ch in text)
        {
            if (ch == '\n') n++;
        }

        return n;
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
        var m = Regex.Match(source, $@"\b\w[\w<>,\s\[\]?*]*\s{name}\s*\(");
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

        throw new DirectoryNotFoundException("lalalazy repo root (src/GluttonyCombo/GluttonyCombo.slnx) not found above " + AppContext.BaseDirectory);
    }

    private static void Check(string desc, bool ok, string detail = "")
    {
        if (ok)
        {
            _pass++;
            Console.WriteLine($"PASS {desc}");
        }
        else
        {
            _fail++;
            Console.WriteLine($"FAIL {desc} [{detail}]");
        }
    }
}
