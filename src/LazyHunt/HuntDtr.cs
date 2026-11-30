using Dalamud.Game.Gui.Dtr;
using Dalamud.Game.Text.SeStringHandling;
using Dalamud.Game.Text.SeStringHandling.Payloads;
using LazyHunt.Core;

namespace LazyHunt;

/// <summary>
///     The "LazyHunt" server info bar entry: on/off switch. A click stops a running hunt; starting takes
///     a second click within a few seconds (<see cref="DtrClick" />).
/// </summary>
internal sealed class HuntDtr : IDisposable
{
    public const string EntryTitle = "LazyHunt";

    private readonly HuntService _svc;
    private readonly IDtrBarEntry? _entry;
    private readonly DtrClick _click = new();
    private bool _failed;
    private string _shownText = "";

    public HuntDtr(HuntService svc)
    {
        _svc = svc;
        try
        {
            _entry = Plugin.DtrBar.Get(EntryTitle);
        }
        catch (ArgumentException ex)
        {
            Plugin.Log.Warning($"[LazyHunt] Server info bar entry is still held by a previous load; skipped until the next clean load. ({ex.Message})");
            _entry = null;
        }
        if (_entry != null)
        {
            _entry.OnClick += OnClick;
            _entry.Tooltip = new SeString(
                new TextPayload("Click to stop the hunt.\n"),
                new TextPayload("When stopped, click once to arm, then again to start.\n"),
                new TextPayload("Disable this entry in /xlsettings -> Server Info Bar"));
        }
    }

    private static double Now => Environment.TickCount64 / 1000.0;

    public void Update()
    {
        if (_entry == null || _failed)
            return;
        try
        {
            var text = _svc.Running ? "Hunt: On" : _click.IsArmed(Now) ? "Hunt: click to start" : "Hunt: Off";
            if (text == _shownText)
                return;
            _shownText = text;
            _entry.Text = new SeString(new TextPayload(text));
            _entry.Shown = true;
        }
        catch (Exception ex)
        {
            _failed = true;
            Plugin.Log.Error(ex, "[LazyHunt] Server info bar update failed; the entry stays as it is until reload.");
        }
    }

    private void OnClick(DtrInteractionEvent args)
    {
        switch (_click.Click(_svc.Running, Now))
        {
            case DtrAction.Stop:
                _svc.Stop("Stopped from the server info bar.");
                break;
            case DtrAction.Start:
                var why = _svc.Start();
                if (why != null)
                    Plugin.Chat.PrintError($"[LazyHunt] Not started: {why}");
                break;
        }
    }

    public void Dispose()
    {
        if (_entry == null)
            return;
        _entry.OnClick -= OnClick;
        _entry.Remove();
    }
}
