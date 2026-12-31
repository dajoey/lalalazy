namespace LazyHunt.Core;

/// <summary>
///     Decides when the server info bar entry may be acquired on the framework thread.
///     After a plugin reload, waiting until any previous entry leaves Dalamud's list and then letting
///     a short clear window pass guarantees bar hosts like Umbra (24 ms poll, click handlers wired only
///     once on entry add) drop any stale non-interactive node before the new entry is registered.
/// </summary>
public sealed class DtrRegistration
{
    public const double ClearDelaySeconds = 0.25;
    public const int MinClearTicks = 3;
    public const double MaxPurgeWaitSeconds = 3.5;

    private bool _attempted;
    private double _startedAt = double.NaN;
    private double _absentSince = double.NaN;
    private int _absentTicks;

    public bool Attempted => _attempted;

    public bool ShouldRegister(double now, bool titleStillPresent)
    {
        if (_attempted)
            return false;
        if (double.IsNaN(_startedAt))
            _startedAt = now;

        if (titleStillPresent)
        {
            _absentSince = double.NaN;
            _absentTicks = 0;
            return now - _startedAt >= MaxPurgeWaitSeconds;
        }

        if (double.IsNaN(_absentSince))
            _absentSince = now;
        _absentTicks++;
        return _absentTicks >= MinClearTicks && now - _absentSince >= ClearDelaySeconds;
    }

    public void MarkAttempted() => _attempted = true;

    public static string FormatText(bool running, bool armed) =>
        running ? "Hunt: On" : armed ? "Hunt: click to start" : "Hunt: Off";
}
