using Lalalazy.Hub;
using LazyHunt.Core;

namespace LazyHunt;

/// <summary>Quick controls for the lalalazy hub window (src/Shared/LalaHub).</summary>
internal static class HubAdapter
{
    private static readonly string[] Modes = { "Follow Sonar", "Choose here" };

    public static void Declare(HubEndpoint ep, Plugin plugin)
    {
        var svc = plugin.Service;
        ep.Toggle("running", "Hunt A ranks", () => svc.Running, v =>
            {
                if (!v)
                {
                    svc.Stop();
                    return SetOutcome.Success;
                }
                var why = svc.Start();
                return why == null ? SetOutcome.Success : SetOutcome.Refuse(why);
            },
            group: "General", tip: "Travels to A ranks Sonar reports and fights them with Gluttony Combo. Stopping releases Gluttony and stops travel.",
            master: true);
        ep.Choice("mode", "Which A ranks", Modes, () => (int)plugin.Config.Mode, v =>
            {
                plugin.Config.Mode = v == 1 ? FilterMode.ChooseHere : FilterMode.FollowSonar;
                plugin.SaveConfig();
            },
            group: "General", tip: "Follow Sonar: Sonar's own A-rank report settings decide. Choose here: the expansion checkboxes in the LazyHunt window decide.");
    }
}
