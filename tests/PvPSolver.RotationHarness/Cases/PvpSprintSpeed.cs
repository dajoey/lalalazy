using System.Text.RegularExpressions;

namespace PvPSolver.RotationHarness.Cases;

/// <summary>
///     2026-12-10 upstream port (RotationSolverReborn 0194c52a0). T2: with "Allow Sprint when there is no target" on,
///     the Speed status is raised in PvP while moving with nothing targeted, so SpeedAbility (and the Sprint it
///     offers) runs in combat too; before this the flag only rose out of combat in a duty.
/// </summary>
internal static class PvpSprintSpeed
{
    public static void Run()
    {
        Console.WriteLine("-- 2026-12-10 PvP sprint without target (T2) --");
        string path = Path.Combine(Program.SrcRoot, "PvPSolver", "Updaters", "StateUpdater.cs");
        var method = CsSource.Methods(CsSource.Sanitize(File.ReadAllText(path)), "StateUpdater.cs",
                new Regex(@"\bprivate\s+static\s+bool\s+(?<name>ShouldAddSpeed)\s*\(", RegexOptions.Compiled))
            .FirstOrDefault();
        string body = method?.Body ?? string.Empty;
        var conds = CsSource.IfConditions(body);
        Harness.Case("StateUpdater.ShouldAddSpeed raises Speed in PvP while moving with no target when the setting is on",
            conds.Any(c => c.Contains("DataCenter.IsPvP && DataCenter.IsMoving && Service.Config.PvpAllowSprintWithoutTarget && Svc.Targets.Target == null")),
            $"{conds.Count} if conditions");
        Harness.Case("StateUpdater.ShouldAddSpeed keeps the out-of-combat duty rule",
            conds.Any(c => c.Contains("DataCenter.NotInCombatDelay && DataCenter.IsInDuty && Service.Config.AutoSpeedOutOfCombat")));

        // Canary: the pre-port body (no PvP rule) must fail the new assertion.
        const string oldBody = "{ if (DataCenter.IsMoving && DataCenter.NotInCombatDelay && DataCenter.IsInDuty && Service.Config.AutoSpeedOutOfCombat) { return true; } return false; }";
        Harness.Canary("the pre-port ShouldAddSpeed body passes the PvP sprint check",
            CsSource.IfConditions(oldBody).Any(c => c.Contains("PvpAllowSprintWithoutTarget && Svc.Targets.Target == null")));
    }
}
