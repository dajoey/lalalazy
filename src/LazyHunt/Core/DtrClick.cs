namespace LazyHunt.Core;

public enum DtrAction
{
    None,
    Arm,
    Start,
    Stop,
}

/// <summary>
///     Server-info bar click: one click stops a running hunt; starting takes a second click within
///     <see cref="ArmSeconds" />, so a stray click on the bar never sends the character across worlds.
/// </summary>
public sealed class DtrClick
{
    public const double ArmSeconds = 4;

    private double _armedUntil = double.NegativeInfinity;

    public bool IsArmed(double now) => now <= _armedUntil;

    public DtrAction Click(bool running, double now)
    {
        if (running)
        {
            _armedUntil = double.NegativeInfinity;
            return DtrAction.Stop;
        }
        if (IsArmed(now))
        {
            _armedUntil = double.NegativeInfinity;
            return DtrAction.Start;
        }
        _armedUntil = now + ArmSeconds;
        return DtrAction.Arm;
    }
}
