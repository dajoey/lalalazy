using Dalamud.Game.Gui.Dtr;
using Dalamud.Game.Text.SeStringHandling;
using Dalamud.Game.Text.SeStringHandling.Payloads;
using LazyHunt.Core;

namespace LazyHunt;

/// <summary>
///     The "LazyHunt" server info bar entry: on/off switch. A click stops a running hunt; starting takes
///     a second click within a few seconds (<see cref="DtrClick" />).
///     Registration runs on the framework thread inside <see cref="Update" /> (never in the constructor,
///     which runs off-thread under LoadSync=false) so bar hosts like Umbra never see the entry before
///     OnClick, Tooltip and Text are attached, and so a live update lets Umbra clear any stale node first.
/// </summary>
internal sealed class HuntDtr : IDisposable
{
    public const string EntryTitle = "LazyHunt";

    private readonly object _gate = new();
    private readonly HuntService _svc;
    private readonly DtrClick _click = new();
    private readonly DtrRegistration _registration = new();
    private IDtrBarEntry? _entry;
    private bool _failed;
    private bool _disposed;
    private string _shownText = "";

    public HuntDtr(HuntService svc)
    {
        _svc = svc;
    }

    private static double Now => Environment.TickCount64 / 1000.0;

    public void Update()
    {
        lock (_gate)
        {
            if (_disposed || _failed)
                return;
            try
            {
                if (_entry == null)
                {
                    if (_registration.Attempted || !_registration.ShouldRegister(Now, HasExistingEntry()))
                        return;
                    _registration.MarkAttempted();
                    try
                    {
                        _entry = Plugin.DtrBar.Get(EntryTitle);
                    }
                    catch (ArgumentException ex)
                    {
                        Plugin.Log.Warning($"[LazyHunt] Server info bar entry is still held by a previous load; skipped until the next clean load. ({ex.Message})");
                        _entry = null;
                        return;
                    }
                    // Wire click handler, tooltip, text and visibility atomically in the same framework tick.
                    _entry.OnClick = OnClick;
                    _entry.Tooltip = new SeString(
                        new TextPayload("Click to stop the hunt.\n"),
                        new TextPayload("When stopped, click once to arm, then again to start.\n"),
                        new TextPayload("Disable this entry in /xlsettings -> Server Info Bar"));
                    WriteTextLocked(force: true);
                    return;
                }

                WriteTextLocked(force: false);
            }
            catch (Exception ex)
            {
                _failed = true;
                Plugin.Log.Error(ex, "[LazyHunt] Server info bar update failed; the entry stays as it is until reload.");
            }
        }
    }

    private static bool HasExistingEntry()
    {
        foreach (var e in Plugin.DtrBar.Entries)
        {
            if (string.Equals(e.Title, EntryTitle, StringComparison.Ordinal))
                return true;
        }
        return false;
    }

    private void WriteTextLocked(bool force)
    {
        var text = DtrRegistration.FormatText(_svc.Running, _click.IsArmed(Now));
        if (!force && text == _shownText)
            return;
        _shownText = text;
        _entry!.Text = new SeString(new TextPayload(text));
        _entry.Shown = true;
    }

    private void OnClick(DtrInteractionEvent args)
    {
        DtrAction action;
        lock (_gate)
        {
            if (_disposed)
                return;
            action = _click.Click(_svc.Running, Now);
        }
        switch (action)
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
        lock (_gate)
        {
            if (_disposed || _failed || _entry == null)
                return;
            try
            {
                WriteTextLocked(force: false);
            }
            catch (Exception ex)
            {
                _failed = true;
                Plugin.Log.Error(ex, "[LazyHunt] Server info bar update failed; the entry stays as it is until reload.");
            }
        }
    }

    public void Dispose()
    {
        IDtrBarEntry? entry;
        lock (_gate)
        {
            _disposed = true;
            entry = _entry;
            _entry = null;
        }
        if (entry == null)
            return;
        entry.OnClick = null;
        entry.Shown = false;
        entry.Remove();
    }
}
