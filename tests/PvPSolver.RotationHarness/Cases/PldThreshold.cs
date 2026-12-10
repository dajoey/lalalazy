using System.Text.RegularExpressions;

namespace PvPSolver.RotationHarness.Cases;

/// <summary>
///     Change 10, PLD-THRESHOLD (PLD-1), updated for the 7.57 upstream sync. T2: Guardian is
///     deduplicated into GeneralAbility, where both the free and Hallowed Ground paths apply
///     their configured HP thresholds to the chosen ally. AttackAbility must not retain the
///     older duplicate calls, one of which bypassed GuardianThreshold entirely.
///     2026-12-10 (upstream RotationSolverReborn 0194c52a0): the two bools became one GuardianUsage enum, and the
///     Hallowed Ground requirement moved into GuardianPvP's StatusNeed, so the free branch skips it and the
///     Hallowed branch keeps it.
/// </summary>
internal static class PldThreshold
{
    public static void Run()
    {
        Console.WriteLine("-- change 10 PLD-THRESHOLD (T2) --");

        var attack = SourceFiles.OverrideMethod("PLD_Default.PVP.cs", "AttackAbility");
        Harness.Case("PLD AttackAbility has no duplicate Guardian calls",
            !attack.Body.Contains("GuardianPvP.CanUse("));
        Harness.Case("PLD AttackAbility has no duplicate Hallowed Ground branch",
            !attack.Body.Contains("StatusID.HallowedGround_1302"));

        var general = SourceFiles.OverrideMethod("PLD_Default.PVP.cs", "GeneralAbility");
        var conds = CsSource.IfConditions(general.Body).Where(c => c.Contains("GuardianPvP.CanUse(")).ToList();
        Harness.Case("GeneralAbility has exactly the free and Hallowed Guardian uses", conds.Count == 2, $"{conds.Count} found");
        Harness.Case("GeneralAbility free Guardian carries GuardianThreshold",
            conds.Any(c => c.Contains("<= GuardianThreshold")));
        Harness.Case("GeneralAbility Hallowed Guardian carries HallowedGuardianThreshold",
            conds.Any(c => c.Contains("<= HallowedGuardianThreshold")));
        // Upstream 0194c52a0: GuardianFree/HallowedGuardianFree became one GuardianUsage enum. The Hallowed Ground
        // requirement moved out of the rotation into GuardianPvP's StatusNeed, so the free branch must skip it and
        // the Hallowed branch must not.
        string freeCond = conds.FirstOrDefault(c => c.Contains("<= GuardianThreshold")) ?? string.Empty;
        string hallowedCond = conds.FirstOrDefault(c => c.Contains("<= HallowedGuardianThreshold")) ?? string.Empty;
        Harness.Case("GeneralAbility free Guardian skips the status need, the Hallowed Guardian keeps it",
            freeCond.Contains("skipStatusNeed: true") && !hallowedCond.Contains("skipStatusNeed"));
        Harness.Case("GeneralAbility branches on the GuardianUsage enum (free use, only with Hallowed Ground)",
            general.Body.Contains("if (GuardianUse == GuardianUsage.GuardianFree)")
            && general.Body.Contains("if (GuardianUse == GuardianUsage.HallowedGuardianFree)"));

        string pldRaw = File.ReadAllText(SourceFiles.Rotation("PLD_Default.PVP.cs").Path);
        Harness.Case("PLD Guardian config is one enum option (default: only with Hallowed Ground) with a threshold per using mode",
            Regex.IsMatch(pldRaw, @"\[RotationConfig\(CombatType\.PvP, Name = ""Guardian Usage"", Segmented = true\)\]\s*public GuardianUsage GuardianUse \{ get; set; \} = GuardianUsage\.HallowedGuardianFree;")
            && Regex.IsMatch(pldRaw, @"Parent = nameof\(GuardianUse\), ParentValue = GuardianUsage\.GuardianFree\)")
            && Regex.IsMatch(pldRaw, @"Parent = nameof\(GuardianUse\), ParentValue = GuardianUsage\.HallowedGuardianFree\)")
            && !pldRaw.Contains("public bool GuardianFree") && !pldRaw.Contains("public bool HallowedGuardianFree"));

        string paladinPath = Path.Combine(Program.SrcRoot, "PvPSolver", "Basic", "Rotations", "Basic", "PaladinRotation.cs");
        var modifyGuardian = CsSource.Methods(CsSource.Sanitize(File.ReadAllText(paladinPath)), "PaladinRotation.cs",
                new Regex(@"\bstatic\s+partial\s+void\s+(?<name>\w+)\s*\(", RegexOptions.Compiled))
            .FirstOrDefault(m => m.Name == "ModifyGuardianPvP");
        Harness.Case("PaladinRotation.ModifyGuardianPvP keeps the Hallowed Ground status need the Hallowed Ground mode relies on",
            modifyGuardian != null && modifyGuardian.Body.Contains("StatusNeed") && modifyGuardian.Body.Contains("StatusID.HallowedGround_1302"),
            modifyGuardian == null ? "ModifyGuardianPvP not found" : string.Empty);
        Harness.Case("GeneralAbility thresholds read the ally Guardian chose after CanUse",
            conds.Count == 2 && conds.All(c =>
            {
                var canUse = c.IndexOf("GuardianPvP.CanUse(", StringComparison.Ordinal);
                var target = c.IndexOf("GuardianPvP.Target.Target.GetHealthRatio()", StringComparison.Ordinal);
                return canUse >= 0 && target > canUse;
            }));

        // Canary: the old duplicate AttackAbility call must fail the new no-Guardian assertion.
        const string oldAttack = "GuardianPvP.CanUse(out action, targetOverride: TargetType.LowHP)";
        Harness.Canary("old duplicate AttackAbility call passes the no-Guardian check",
            !oldAttack.Contains("GuardianPvP.CanUse("));
    }
}
