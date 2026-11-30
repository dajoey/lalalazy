using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Windowing;
using LalaUiKit;
using LazyHunt.Core;

namespace LazyHunt;

/// <summary>
///     The plugin's only window, on the suite chrome (same shell as the other lalalazy plugins): drawn top bar with
///     brand chip, status pill and close box; page header; stat cards; the Sonar list beside the settings card; footer
///     with the live state and the Start/Stop button.
/// </summary>
internal sealed class HuntWindow : Window
{
    private const float ControlHeight = 36f;
    private const float DefaultWidth = 960f;
    private const float DefaultHeight = 780f;
    private const float MinimumHeight = 480f;

    private static readonly string[] ExpansionNames =
        { "", "A Realm Reborn", "Heavensward", "Stormblood", "Shadowbringers", "Endwalker", "Dawntrail" };

    private readonly Plugin _p;

    private readonly record struct LiveStatus(UiState State, string Action, string? Reason);

    public HuntWindow(Plugin p) : base("LazyHunt##main")
    {
        _p = p;
        Flags = ImGuiWindowFlags.NoTitleBar | ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse;
        Size = new Vector2(DefaultWidth, DefaultHeight);
        SizeCondition = ImGuiCond.FirstUseEver;
        SizeConstraints = new WindowSizeConstraints
        {
            MinimumSize = new Vector2(440, MinimumHeight),
            MaximumSize = new Vector2(float.MaxValue, float.MaxValue),
        };
    }

    public override void PreDraw()
    {
        // First-use height follows the screen so the footer stays on it at 1280x720; a saved size always wins.
        var screenHeight = ImGui.GetMainViewport().Size.Y;
        if (screenHeight > 0)
            Size = new Vector2(DefaultWidth, Math.Clamp(screenHeight - 80, MinimumHeight, DefaultHeight));
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, Vector2.Zero);
    }

    public override void PostDraw() => ImGui.PopStyleVar();

    private static float Gutter(float width) => width >= 760 ? 24 : width >= 560 ? 16 : 12;

    public override void Draw()
    {
        var config = _p.Config;
        var svc = _p.Service;
        var changed = false;
        var status = CurrentStatus(svc);
        var winPos = ImGui.GetWindowPos();
        var winSize = ImGui.GetWindowSize();
        var gutter = Gutter(winSize.X);
        var compact = winSize.Y < 720;

        Theme.PushFrame();
        try
        {
            var y = DrawTopBar(winPos, winSize.X, gutter, compact, status.State);
            var footer = MeasureFooter(svc, status, winSize.X, gutter);
            if (!compact)
                y += DrawPageHeader(winPos + new Vector2(0, y), winSize.X, gutter, svc);

            ImGui.SetCursorScreenPos(winPos + new Vector2(0, y));
            var bodySize = new Vector2(winSize.X, MathF.Max(80, winSize.Y - footer.Height - y));
            ImGui.PushStyleVar(ImGuiStyleVar.ChildBorderSize, 1f);
            ImGui.PushStyleVar(ImGuiStyleVar.ChildRounding, 0f);
            ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, new Vector2(gutter, 16f));
            ImGui.PushStyleVar(ImGuiStyleVar.ScrollbarSize, 10f);
            ImGui.PushStyleVar(ImGuiStyleVar.ScrollbarRounding, 8f);
            ImGui.PushStyleColor(ImGuiCol.Border, 0u);
            ImGui.PushStyleColor(ImGuiCol.ChildBg, 0u);
            ImGui.PushStyleColor(ImGuiCol.ScrollbarBg, 0u);
            ImGui.PushStyleColor(ImGuiCol.ScrollbarGrab, Theme.SurfaceBorder);
            ImGui.BeginChild("##lazyHuntBody", bodySize, true);
            try
            {
                if (compact)
                {
                    var origin = ImGui.GetCursorScreenPos();
                    var width = HuntChrome.Avail();
                    var headerHeight = DrawHeaderBlock(origin, width, winSize.X, svc);
                    ImGui.SetCursorScreenPos(origin);
                    ImGui.Dummy(new Vector2(width, headerHeight + 16 - Theme.ItemSpacing.Y));
                }
                changed |= DrawBody(config, svc);
                DrawScrollFade();
            }
            finally
            {
                ImGui.EndChild();
                ImGui.PopStyleColor(4);
                ImGui.PopStyleVar(5);
            }

            DrawFooter(winPos + new Vector2(0, winSize.Y - footer.Height), winSize.X, gutter, svc, footer);
        }
        finally
        {
            Theme.PopFrame();
            if (changed)
                _p.SaveConfig();
        }
    }

    /// <summary>A short fade at the bottom of the body while more content is scrolled out of view.</summary>
    private static void DrawScrollFade()
    {
        if (ImGui.GetScrollMaxY() <= 0 || ImGui.GetScrollY() >= ImGui.GetScrollMaxY() - 1)
            return;
        var draw = ImGui.GetWindowDrawList();
        var min = ImGui.GetWindowPos();
        var size = ImGui.GetWindowSize();
        var bottom = ImGui.GetColorU32(ImGuiCol.WindowBg) | 0xFF000000u;
        var top = bottom & 0x00FFFFFFu;
        var left = min + new Vector2(0, size.Y - 28);
        draw.AddRectFilledMultiColor(left, min + size - new Vector2(10, 0), top, top, bottom, bottom);
    }

    private static int Candidates(HuntService svc) =>
        svc.Rows.Count(r => r.Verdict is MarkVerdict.Next or MarkVerdict.Candidate);

    private static LiveStatus CurrentStatus(HuntService svc)
    {
        if (svc.Blocker != null)
            return new LiveStatus(UiState.Missing, "A required plugin is not ready", svc.Blocker);
        if (svc.Paused)
            return new LiveStatus(UiState.Blocked, "Paused", "In a duty or cutscene; the hunt resumes afterwards.");
        if (svc.Running)
            return new LiveStatus(UiState.Running, svc.Current != null ? $"Hunting {svc.Current.Name}" : "Looking for an A rank", svc.Status);
        var n = Candidates(svc);
        if (svc.Status.StartsWith("Stopped", StringComparison.Ordinal) || svc.Status.StartsWith("Not started", StringComparison.Ordinal))
            return new LiveStatus(n > 0 ? UiState.Ready : UiState.Idle, "Not hunting", svc.Status);
        return n > 0
            ? new LiveStatus(UiState.Ready, "Not hunting", $"{n} A {(n == 1 ? "rank" : "ranks")} to hunt. Start hunting to go after {(n == 1 ? "it" : "them")}.")
            : new LiveStatus(UiState.Idle, "Not hunting", svc.Status);
    }

    private float DrawTopBar(Vector2 winPos, float width, float gutter, bool compact, UiState state)
    {
        var draw = ImGui.GetWindowDrawList();
        var pad = compact ? 8f : 14f;
        var brandHeight = compact ? 36f : 40f;
        var brandSize = new Vector2(HuntChrome.BrandWidth(), brandHeight);
        var pillSize = new Vector2(HuntChrome.StatusPillWidth(), ControlHeight);
        var closeSize = ControlHeight;
        var inner = width - (2 * gutter);
        var stacked = brandSize.X + pillSize.X + closeSize + 16 > inner;
        var height = stacked ? pad + brandHeight + 8 + ControlHeight + pad : pad + brandHeight + pad;

        draw.AddRectFilled(winPos, winPos + new Vector2(width, height), Theme.Pack(Theme.ShellBar));
        draw.AddLine(winPos + new Vector2(0, height), winPos + new Vector2(width, height), Theme.Pack(Theme.SurfaceBorder));
        var rowCenter = pad + (brandHeight / 2f);
        HuntChrome.Brand(draw, winPos + new Vector2(gutter, pad), brandSize);
        var closePos = winPos + new Vector2(width - gutter - closeSize, rowCenter - (closeSize / 2f));
        var pillPos = stacked
            ? winPos + new Vector2(gutter, pad + brandHeight + 8)
            : winPos + new Vector2(closePos.X - 8 - pillSize.X - winPos.X, rowCenter - (ControlHeight / 2f));
        HuntChrome.StatusPill(draw, pillPos, pillSize, state);
        if (HuntChrome.CloseButton(draw, closePos, closeSize))
            IsOpen = false;
        return height + 1;
    }

    /// <summary>The fixed page header: 20 px above and 8 px below, with no rule.</summary>
    private static float DrawPageHeader(Vector2 bandOrigin, float width, float gutter, HuntService svc)
    {
        var contentHeight = DrawHeaderBlock(bandOrigin + new Vector2(gutter, 20), width - (2 * gutter), width, svc);
        return 20 + contentHeight + 8;
    }

    /// <summary>Tile, title, description and the count. Returns the block height.</summary>
    private static float DrawHeaderBlock(Vector2 origin, float width, float windowWidth, HuntService svc)
    {
        var draw = ImGui.GetWindowDrawList();
        const float tile = 44;
        var wide = windowWidth >= 760;
        var n = Candidates(svc);
        var count = $"{n} of {svc.Rows.Count} A ranks to hunt";
        const string title = "A-rank hunting";
        const string description = "Goes after the A ranks Sonar reports: Lifestream changes world, Mapping The Realm travels, Gluttony Combo fights.";
        const float scale = 1.35f;

        draw.AddRectFilled(origin, origin + new Vector2(tile), Theme.Pack(Theme.Accent with { W = 0.14f }), 2 * Theme.Unit);
        HuntChrome.Diamond(draw, origin + new Vector2(tile / 2f), 10, Theme.Pack(Theme.Accent));

        var textX = origin.X + 60;
        var countWidth = wide ? MathF.Min(HuntChrome.TextWidth(count, Theme.SecondaryScale), 0.4f * windowWidth) : 0;
        var textWidth = MathF.Max(40, width - 60 - (wide ? countWidth + 16 : 0));
        var shownTitle = HuntChrome.ClampLines(title, textWidth, scale, wide ? 1 : 2);
        var titleBlock = HuntChrome.WrappedHeight(shownTitle, textWidth, scale);
        var shownDescription = HuntChrome.ClampLines(description, textWidth, Theme.SecondaryScale, wide ? 1 : 3);
        var descriptionHeight = HuntChrome.WrappedHeight(shownDescription, textWidth, Theme.SecondaryScale);

        var y = origin.Y;
        HuntChrome.DrawWrapped(draw, new Vector2(textX, y), shownTitle, textWidth, Theme.TextPrimary, scale);
        y += titleBlock + 4;
        HuntChrome.DrawWrapped(draw, new Vector2(textX, y), shownDescription, textWidth, Theme.TextSecondary, Theme.SecondaryScale);
        y += descriptionHeight;

        if (wide)
        {
            var shownCount = HuntChrome.FitText(count, countWidth, Theme.SecondaryScale);
            HuntChrome.DrawTextRight(draw, origin.X + width,
                origin.Y + ((HuntChrome.LineHeight(scale) - HuntChrome.LineHeight(Theme.SecondaryScale)) / 2f), shownCount, Theme.TextSecondary, Theme.SecondaryScale);
        }
        else
        {
            y += 4;
            HuntChrome.DrawText(draw, new Vector2(textX, y), HuntChrome.FitText(count, textWidth, Theme.SecondaryScale),
                Theme.TextSecondary, Theme.SecondaryScale);
            y += HuntChrome.LineHeight(Theme.SecondaryScale);
        }
        return MathF.Max(tile, y - origin.Y);
    }

    private static bool DrawBody(Configuration config, HuntService svc)
    {
        var changed = false;
        var current = svc.Current;
        var n = Candidates(svc);
        HuntChrome.StatCards(
            new HuntStat("Target", current?.Name ?? "None", null, null,
                current != null
                    ? $"{svc.Data.WorldName(current.WorldId)}, {svc.Data.ZoneName(current.TerritoryId)}{(current.Instance != 0 ? $" {current.Instance}" : "")}, {current.HpPercent:0}%"
                    : "Picks the closest live mark"),
            new HuntStat("To hunt", n.ToString(), null, null, $"of {svc.Rows.Count} on Sonar's list"),
            new HuntStat("Plugins", svc.Blocker == null ? "Ready" : "Missing", null, null,
                svc.Blocker ?? "All four required plugins answer", svc.Blocker != null));

        HuntChrome.Columns("body",
            () => HuntChrome.Card(() => DrawMarksCard(svc), fill: true),
            () => HuntChrome.Card(() => DrawSettingsCard(config, svc, ref changed), fill: true),
            760);
        return changed;
    }

    private static void DrawMarksCard(HuntService svc)
    {
        HuntChrome.SectionTitle("A ranks on Sonar's list");
        var rows = svc.Rows;
        if (rows.Count == 0)
        {
            HuntChrome.Para(svc.Sonar.Problem ?? "Sonar has no A-rank reports right now.", Theme.SecondaryScale, Theme.TextSecondary);
            return;
        }

        const ImGuiTableFlags flags = ImGuiTableFlags.RowBg | ImGuiTableFlags.BordersInnerH | ImGuiTableFlags.Resizable
                                      | ImGuiTableFlags.Hideable | ImGuiTableFlags.SizingStretchProp | ImGuiTableFlags.PadOuterX
                                      | ImGuiTableFlags.ScrollY;
        ImGui.PushStyleColor(ImGuiCol.TableRowBg, 0u);
        ImGui.PushStyleColor(ImGuiCol.TableRowBgAlt, Theme.Surface with { W = 0.6f });
        ImGui.PushStyleColor(ImGuiCol.TableHeaderBg, Theme.ShellBar);
        ImGui.PushStyleColor(ImGuiCol.TableBorderLight, Theme.SurfaceBorder);
        ImGui.PushStyleVar(ImGuiStyleVar.CellPadding, new Vector2(8f, ImGui.GetStyle().CellPadding.Y));
        try
        {
            // The list scrolls inside its card at a fixed natural height (14 rows plus the header) instead of
            // stretching to its sibling's height; the height is the same in the two-column and the stacked
            // layout and shrinks with a short list. The frozen header row stays put while the rows scroll.
            var outerHeight = MathF.Min(rows.Count, 14) * 28f + 34f;
            if (!ImGui.BeginTable("##lazy_hunt_marks", 6, flags, new Vector2(HuntChrome.Avail(), outerHeight)))
                return;
            ImGui.TableSetupColumn("Mark", ImGuiTableColumnFlags.WidthStretch, 2.0f);
            ImGui.TableSetupColumn("World", ImGuiTableColumnFlags.WidthStretch, 1.1f);
            ImGui.TableSetupColumn("Zone", ImGuiTableColumnFlags.WidthStretch, 2.7f);
            ImGui.TableSetupColumn("Inst", ImGuiTableColumnFlags.WidthStretch, 0.45f);
            ImGui.TableSetupColumn("HP", ImGuiTableColumnFlags.WidthStretch, 0.6f);
            ImGui.TableSetupColumn("Status", ImGuiTableColumnFlags.WidthStretch, 1.7f);
            ImGui.TableSetupScrollFreeze(0, 1);
            ImGui.TableHeadersRow();

            var current = svc.Current?.Key;
            foreach (var r in rows)
            {
                var m = r.Mark;
                var hunting = m.Key == current;
                var live = hunting || r.Verdict is MarkVerdict.Next or MarkVerdict.Candidate;
                var text = live ? Theme.TextPrimary : Theme.TextSecondary;
                ImGui.TableNextRow(ImGuiTableRowFlags.None, 28);
                Cell(m.Name, text);
                Cell(svc.Data.WorldName(m.WorldId), text);
                Cell(svc.Data.ZoneName(m.TerritoryId), text);
                Cell(m.Instance == 0 ? "" : m.Instance.ToString(), text);
                Cell(m.Alive ? $"{m.HpPercent:0}%" : "0%", text);
                var label = hunting ? "Hunting" : MarkPicker.Describe(r.Verdict);
                var tone = hunting || r.Verdict == MarkVerdict.Next ? Theme.StateGreen
                    : r.Verdict == MarkVerdict.Candidate ? Theme.TextPrimary
                    : Theme.TextSecondary;
                Cell(label, tone);
            }
            ImGui.EndTable();
        }
        finally
        {
            ImGui.PopStyleVar();
            ImGui.PopStyleColor(4);
        }
    }

    private static void Cell(string text, Vector4 color)
    {
        ImGui.TableNextColumn();
        ImGui.AlignTextToFramePadding();
        // One line per cell: a value longer than its column elides with an ellipsis instead of clipping
        // against the column rule; the hover tooltip keeps the full text reachable.
        var shown = HuntChrome.FitText(text, ImGui.GetContentRegionAvail().X);
        ImGui.PushStyleColor(ImGuiCol.Text, color);
        ImGui.TextUnformatted(shown);
        ImGui.PopStyleColor();
        if (ImGui.IsItemHovered() && shown != text)
            ImGui.SetTooltip(text);
    }

    private static void DrawSettingsCard(Configuration config, HuntService svc, ref bool changed)
    {
        HuntChrome.SectionTitle("Which A ranks");
        var follow = config.Mode == FilterMode.FollowSonar;
        if (HuntChrome.Toggle("Follow Sonar's settings", ref follow,
                "On: the A ranks Sonar's own report settings show (Sonar: /sonarconfig, Hunts). Off: choose the expansions here."))
        {
            config.Mode = follow ? FilterMode.FollowSonar : FilterMode.ChooseHere;
            changed = true;
        }

        if (!follow)
        {
            HuntChrome.Hairline();
            HuntChrome.Gap(12);
            for (var i = 1; i < ExpansionNames.Length && i < config.Expansions.Length; i++)
            {
                var on = config.Expansions[i];
                if (HuntChrome.Toggle(ExpansionNames[i], ref on, null))
                {
                    config.Expansions[i] = on;
                    changed = true;
                }
            }
            HuntChrome.Hairline();
            HuntChrome.Gap(12);
            var wholeDc = config.Scope == HuntScope.DataCenter;
            if (HuntChrome.Toggle("Whole data center", ref wholeDc,
                    "On: every world on the data center (Lifestream world visit). Off: this world only."))
            {
                config.Scope = wholeDc ? HuntScope.DataCenter : HuntScope.ThisWorld;
                changed = true;
            }
            HuntChrome.Para("Only A ranks Sonar has received can be hunted.", Theme.SecondaryScale, Theme.TextSecondary);
        }

        HuntChrome.Gap(12);
        HuntChrome.Hairline();
        HuntChrome.Gap(12);
        ImGui.TextUnformatted("Skip marks in other zones below");
        HuntChrome.Gap(8);
        var hp = config.MinHpToTravel;
        var lineHeight = HuntChrome.LineHeight();
        ImGui.SetNextItemWidth(HuntChrome.Avail());
        ImGui.PushStyleVar(ImGuiStyleVar.FramePadding, new Vector2(16, (ControlHeight - lineHeight) / 2f));
        ImGui.PushStyleVar(ImGuiStyleVar.FrameRounding, 2 * Theme.Unit);
        ImGui.PushStyleVar(ImGuiStyleVar.FrameBorderSize, 1f);
        ImGui.PushStyleVar(ImGuiStyleVar.GrabMinSize, 14f);
        ImGui.PushStyleColor(ImGuiCol.FrameBg, Theme.ShellBar);
        ImGui.PushStyleColor(ImGuiCol.FrameBgHovered, Theme.ShellBar);
        ImGui.PushStyleColor(ImGuiCol.FrameBgActive, Theme.ShellBar);
        ImGui.PushStyleColor(ImGuiCol.Border, Theme.SurfaceBorder);
        ImGui.PushStyleColor(ImGuiCol.SliderGrab, Theme.Accent);
        ImGui.PushStyleColor(ImGuiCol.SliderGrabActive, Theme.AccentActive);
        if (ImGui.SliderFloat("##lazy_hunt_minhp", ref hp, 0f, 90f, "%.0f%% HP", ImGuiSliderFlags.AlwaysClamp))
        {
            config.MinHpToTravel = hp;
            changed = true;
        }
        ImGui.PopStyleColor(6);
        ImGui.PopStyleVar(4);
        HuntChrome.Gap(8);
        HuntChrome.Para("Same zone always counts. Ctrl+click the slider to type a value.", Theme.SecondaryScale, Theme.TextSecondary);

        HuntChrome.Gap(12);
        HuntChrome.Hairline();
        HuntChrome.Gap(12);
        var home = config.GoHomeWhenIdle;
        if (HuntChrome.Toggle("Go home when nothing is left", ref home,
                "A minute after the last mark with nothing else to hunt, Lifestream takes the character home to the house (via the home world). Only after the hunt went somewhere."))
        {
            config.GoHomeWhenIdle = home;
            changed = true;
        }

        HuntChrome.Hairline();
        HuntChrome.Gap(12);
        HuntChrome.Para(svc.RequirementsLine(), Theme.SecondaryScale, svc.Blocker == null ? Theme.TextSecondary : Theme.StateAmber);
    }

    private readonly record struct FooterLayout(
        float Height, bool Narrow, string Primary, string Secondary, string FullSecondary, string ActionLabel,
        float ActionWidth, float TextWidth, float PrimaryHeight, float SecondaryHeight, UiState State, bool Running);

    private static FooterLayout MeasureFooter(HuntService svc, LiveStatus status, float width, float gutter)
    {
        var narrow = width < 620;
        var actionLabel = svc.Running ? "Stop" : "Start hunting";
        var actionWidth = narrow ? width - (2 * gutter) : HuntChrome.ActionWidth(96, "Stop", "Start hunting");
        var textRight = narrow ? width - gutter : width - gutter - actionWidth - 16;
        var textWidth = MathF.Max(40, textRight - (gutter + 16));
        var primary = $"{Copy.Word(status.State)} · {status.Action}";
        var full = status.Reason ?? svc.Status;
        var shown = HuntChrome.ClampLines(full, textWidth, Theme.SecondaryScale, narrow ? 2 : 1);
        var primaryHeight = HuntChrome.LineHeight();
        var secondaryHeight = HuntChrome.WrappedHeight(shown, textWidth, Theme.SecondaryScale);
        var block = primaryHeight + 4 + secondaryHeight;
        var height = narrow ? 12 + block + 12 + ControlHeight + 12 : 12 + MathF.Max(block, ControlHeight) + 12;
        return new FooterLayout(height, narrow, HuntChrome.FitText(primary, textWidth), shown, full,
            actionLabel, actionWidth, textWidth, primaryHeight, secondaryHeight, status.State, svc.Running);
    }

    private static void DrawFooter(Vector2 origin, float width, float gutter, HuntService svc, FooterLayout layout)
    {
        var draw = ImGui.GetWindowDrawList();
        var block = layout.PrimaryHeight + 4 + layout.SecondaryHeight;
        var bandHeight = layout.Narrow ? layout.Height - 12 - ControlHeight - 12 : layout.Height;
        var textTop = origin.Y + (layout.Narrow ? 12 : (bandHeight - block) / 2f);
        var left = origin.X + gutter;
        draw.PushClipRect(origin, origin + new Vector2(width, layout.Height), false);
        draw.AddRectFilled(origin, origin + new Vector2(width, layout.Height), Theme.Pack(Theme.ShellBar));
        draw.AddLine(origin + new Vector2(0, 0.5f), origin + new Vector2(width, 0.5f), Theme.Pack(Theme.SurfaceBorder));
        draw.PopClipRect();

        var dotColor = Theme.Pack(HuntChrome.StateColor(layout.State));
        draw.AddCircleFilled(new Vector2(left + 4, textTop + (layout.PrimaryHeight / 2f)), Theme.DotRadius + 1, dotColor);
        HuntChrome.DrawText(draw, new Vector2(left + 16, textTop), layout.Primary, Theme.TextPrimary);
        HuntChrome.DrawWrapped(draw, new Vector2(left + 16, textTop + layout.PrimaryHeight + 4), layout.Secondary,
            layout.TextWidth, Theme.TextSecondary, Theme.SecondaryScale);

        var textMin = new Vector2(left + 16, textTop);
        var textMax = textMin + new Vector2(layout.TextWidth, block);
        if (ImGui.IsWindowHovered() && ImGui.IsMouseHoveringRect(textMin, textMax) && layout.FullSecondary.Length > 0)
            ImGui.SetTooltip(layout.FullSecondary);

        var actionPos = layout.Narrow
            ? new Vector2(left, origin.Y + layout.Height - 12 - ControlHeight)
            : new Vector2(origin.X + width - gutter - layout.ActionWidth, origin.Y + ((layout.Height - ControlHeight) / 2f));
        var actionSize = new Vector2(layout.ActionWidth, ControlHeight);
        var pressed = layout.Running
            ? HuntChrome.StopButton(draw, "footer_action", layout.ActionLabel, actionPos, actionSize)
            : HuntChrome.ActionButton(draw, "footer_action", layout.ActionLabel, actionPos, actionSize);
        if (pressed)
        {
            if (layout.Running)
                svc.Stop();
            else
                svc.Start(); // a refusal shows in the footer's second line
        }
        ImGui.SetCursorScreenPos(origin);
        ImGui.Dummy(new Vector2(width, layout.Height));
    }
}
