namespace PvPSolver.RotationHarness.Cases;

/// <summary>
///     Upstream RotationSolverReborn 299c6d0dea..eac3a8889f port ("Fixes for lower level action usage and action
///     charges" + "Charge hotfix"): the charge model in ActionCooldownInfo accounts for a player whose synced level
///     grants fewer charges than the action has at level 100. The fork carries the same file, so the engine follows
///     upstream hunk for hunk. T2 (source shape, replayable via PVPROT_SRC): the four hunks are present and the
///     superseded checks are gone. No T1 tier: every member reads the game's ActionManager, so there is no pure core
///     to run without a game.
/// </summary>
internal static class ChargeModelCases
{
    public static void Run()
    {
        Console.WriteLine("-- engine charge model follows upstream eac3a8889f (T2 source) --");
        SourceShape();
    }

    private static string Read(params string[] rel)
    {
        var path = Path.Combine([Program.SrcRoot, "PvPSolver", .. rel]);
        return File.Exists(path) ? File.ReadAllText(path) : "";
    }

    private static void SourceShape()
    {
        var src = Read("Basic", "Actions", "ActionCooldownInfo.cs");

        var full = src.Contains("private ushort FullCharges => Math.Max(ActionManager.GetMaxCharges(_action.Info.AdjustedID, 100), (ushort)1);");
        Harness.Case("ActionCooldownInfo: FullCharges reads the level-100 charge count (source)", full);

        var branch = src.Contains("if (fullCharges > 1 && MaxCharges == 1)")
                     && src.Contains("detail->Elapsed < detail->Total / fullCharges ? (ushort)0 : (ushort)1");
        Harness.Case("ActionCooldownInfo: CurrentCharges derives a single charge from the recast detail when the synced level grants one of several (source)", branch);

        var earlyReturn = src.Contains("if (oneCharge <= 0f || CurrentCharges >= MaxCharges)");
        var oldEarlyReturn = src.Contains("if (oneCharge <= 0f || !IsCoolingDown)");
        Harness.Case("ActionCooldownInfo: RecastTimeRemainOneChargeRaw zeroes on a full charge set, not on the detail flag (source)",
            earlyReturn && !oldEarlyReturn, $"new={earlyReturn} old={oldEarlyReturn}");

        var subtract = src.Contains("var unavailable = (FullCharges - MaxCharges) * RecastTimeOneChargeRaw;");
        var compare = src.Contains("if (RecastTimeRemain - unavailable > DataCenter.DefaultGCDRemain + (DataCenter.DefaultGCDTotal * gcdCountForAbility))");
        var oldCompare = src.Contains("if (RecastTimeRemain > DataCenter.DefaultGCDRemain + (DataCenter.DefaultGCDTotal * gcdCountForAbility))");
        Harness.Case("ActionCooldownInfo: CooldownCheck compares the usable part of the recast timer against the GCD window (source)",
            subtract && compare && !oldCompare, $"subtract={subtract} compare={compare} old={oldCompare}");

        Harness.Case("ActionCooldownInfo: the fork's namespace and private RecastTimeRemainOneChargeRaw are kept (source)",
            src.Contains("namespace RotationSolver.Basic.Actions;") && src.Contains("private float RecastTimeRemainOneChargeRaw"));

        Harness.Canary("ChargeModel canary: the pre-port early return is still present", oldEarlyReturn);
    }
}
