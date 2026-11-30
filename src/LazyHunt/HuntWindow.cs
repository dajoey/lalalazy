using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Windowing;
using LalaUiKit;
using LazyHunt.Core;

namespace LazyHunt;

internal sealed class HuntWindow : Window
{
    private static readonly string[] ExpansionNames =
        { "", "A Realm Reborn", "Heavensward", "Stormblood", "Shadowbringers", "Endwalker", "Dawntrail" };

    private readonly Plugin _p;

    public HuntWindow(Plugin p) : base("LazyHunt##main")
    {
        _p = p;
        Size = new Vector2(680, 600);
        SizeCondition = ImGuiCond.FirstUseEver;
        SizeConstraints = new WindowSizeConstraints
        {
            MinimumSize = new Vector2(440, 320),
            MaximumSize = new Vector2(float.MaxValue, float.MaxValue),
        };
    }

    public override void Draw()
    {
        var svc = _p.Service;
        var cfg = _p.Config;
        Theme.PushFrame();
        try
        {
            DrawStatus(svc);
            ImGui.Dummy(new Vector2(0, Theme.Unit));
            ImGui.Separator();
            DrawFilter(cfg);
            ImGui.Dummy(new Vector2(0, Theme.Unit));
            ImGui.Separator();
            DrawMarks(svc);
        }
        finally
        {
            Theme.PopFrame();
        }
    }

    private static UiState StateOf(HuntService svc) =>
        svc.Blocker != null ? UiState.Missing
        : svc.Paused ? UiState.Blocked
        : svc.Running ? UiState.Running
        : UiState.Idle;

    private void DrawStatus(HuntService svc)
    {
        var state = StateOf(svc);
        Widgets.StatusPill(state, "Hunt", svc.Running ? svc.Current?.Name : null);
        ImGui.SameLine();
        if (svc.Running)
        {
            if (Widgets.StopButton("Stop"))
                svc.Stop();
        }
        else
        {
            if (svc.Blocker != null)
                ImGui.BeginDisabled();
            if (ImGui.Button("Start hunting"))
                svc.Start(); // a refusal shows in the status line below
            if (svc.Blocker != null)
                ImGui.EndDisabled();
        }

        if (svc.Blocker != null)
            Widgets.Banner(UiState.Missing, svc.Blocker);
        Widgets.Secondary(svc.RequirementsLine());
        Widgets.SecondaryWrapped(svc.Status);
    }

    private void DrawFilter(Configuration cfg)
    {
        Widgets.Title("Which A ranks");
        var changed = false;
        if (ImGui.RadioButton("Follow Sonar's settings", cfg.Mode == FilterMode.FollowSonar))
        {
            cfg.Mode = FilterMode.FollowSonar;
            changed = true;
        }
        ImGui.SameLine();
        if (ImGui.RadioButton("Choose here", cfg.Mode == FilterMode.ChooseHere))
        {
            cfg.Mode = FilterMode.ChooseHere;
            changed = true;
        }

        if (cfg.Mode == FilterMode.FollowSonar)
        {
            Widgets.Caption("Hunts the A ranks Sonar's own report settings show (Sonar: /sonarconfig, Hunts).");
        }
        else
        {
            for (var i = 1; i < ExpansionNames.Length && i < cfg.Expansions.Length; i++)
            {
                if (i != 1 && i != 4)
                    ImGui.SameLine();
                changed |= Widgets.Checkbox(ExpansionNames[i], ref cfg.Expansions[i]);
            }
            if (ImGui.RadioButton("This world only", cfg.Scope == HuntScope.ThisWorld))
            {
                cfg.Scope = HuntScope.ThisWorld;
                changed = true;
            }
            ImGui.SameLine();
            if (ImGui.RadioButton("Whole data center", cfg.Scope == HuntScope.DataCenter))
            {
                cfg.Scope = HuntScope.DataCenter;
                changed = true;
            }
            Widgets.Caption("Only A ranks Sonar has received can be hunted; Sonar's own settings decide what it receives.");
        }

        var hp = cfg.MinHpToTravel;
        ImGui.SetNextItemWidth(220);
        if (ImGui.SliderFloat("Skip marks in other zones below this HP", ref hp, 0f, 90f, "%.0f%%"))
        {
            cfg.MinHpToTravel = hp;
            changed = true;
        }

        if (changed)
            _p.SaveConfig();
    }

    private static void DrawMarks(HuntService svc)
    {
        Widgets.Title("A ranks Sonar knows");
        var rows = svc.Rows;
        if (rows.Count == 0)
        {
            Widgets.Caption(svc.Sonar.Problem ?? "Sonar has no A-rank reports right now.");
            return;
        }

        const ImGuiTableFlags flags = ImGuiTableFlags.RowBg | ImGuiTableFlags.BordersInnerH | ImGuiTableFlags.Resizable
                                      | ImGuiTableFlags.ScrollY | ImGuiTableFlags.SizingStretchProp;
        if (!ImGui.BeginTable("marks", 6, flags, new Vector2(0, ImGui.GetContentRegionAvail().Y)))
            return;
        ImGui.TableSetupScrollFreeze(0, 1);
        ImGui.TableSetupColumn("Mark", ImGuiTableColumnFlags.WidthStretch, 2.2f);
        ImGui.TableSetupColumn("World", ImGuiTableColumnFlags.WidthStretch, 1.2f);
        ImGui.TableSetupColumn("Zone", ImGuiTableColumnFlags.WidthStretch, 2f);
        ImGui.TableSetupColumn("Inst", ImGuiTableColumnFlags.WidthStretch, 0.5f);
        ImGui.TableSetupColumn("HP", ImGuiTableColumnFlags.WidthStretch, 0.6f);
        ImGui.TableSetupColumn("Status", ImGuiTableColumnFlags.WidthStretch, 1.5f);
        ImGui.TableHeadersRow();

        var current = svc.Current?.Key;
        foreach (var r in rows)
        {
            var m = r.Mark;
            ImGui.TableNextRow();
            ImGui.TableNextColumn();
            ImGui.TextUnformatted(m.Name);
            ImGui.TableNextColumn();
            ImGui.TextUnformatted(svc.Data.WorldName(m.WorldId));
            ImGui.TableNextColumn();
            ImGui.TextUnformatted(svc.Data.ZoneName(m.TerritoryId));
            ImGui.TableNextColumn();
            ImGui.TextUnformatted(m.Instance == 0 ? "" : m.Instance.ToString());
            ImGui.TableNextColumn();
            ImGui.TextUnformatted(m.Alive ? $"{m.HpPercent:0}%" : "0%");
            ImGui.TableNextColumn();
            var label = m.Key == current ? "Hunting" : MarkPicker.Describe(r.Verdict);
            var tone = m.Key == current || r.Verdict == MarkVerdict.Next ? UiState.Running
                : r.Verdict == MarkVerdict.Candidate ? UiState.Ready
                : UiState.Idle;
            Widgets.StateText(label, tone);
        }
        ImGui.EndTable();
    }
}
