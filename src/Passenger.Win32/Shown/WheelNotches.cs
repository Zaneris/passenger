namespace Passenger.Win32;

/// <summary>What a wheel or a trackpad turns one way, in Windows' whole notches: programs divide by 120 in whole numbers, so one told of less would never scroll.</summary>
internal sealed class WheelNotches
{
    /// <summary>What a notch is to a program, WHEEL_DELTA.</summary>
    public const int Notch = 120;

    /// <summary>The turn that isn't told yet, in notches; what was told ahead is below zero.</summary>
    private double held;
    private bool isUp;

    /// <summary>A turn in parts of a notch: a trackpad's, or a wheel's of fine steps. They are added up and the notch is told halfway through, so a short turn is seen; what was
    /// left goes as the direction changes.</summary>
    /// <returns>What the program is told; 0 for nothing yet.</returns>
    public int Add(double notches)
    {
        const double Halfway = 0.5;
        if (notches == 0)
        {
            return 0;
        }
        Turn(notches > 0);
        held += notches;
        int up = Math.Sign(notches), whole = up * (int)Math.Floor((held * up) + Halfway);
        held -= whole;
        return whole * Notch;
    }

    /// <summary>A turn of a wheel whose every step is a notch, told in the lines the system scrolls for it: less than one as it is turned slowly and many as it is quick.</summary>
    public int AddLines(double lines)
    {
        const int LinesOfNotch = 3;
        if (lines == 0)
        {
            return 0;
        }
        Turn(lines > 0);
        held = 0;
        return Math.Sign(lines) * Math.Max(1, (int)Math.Round(Math.Abs(lines) / LinesOfNotch, MidpointRounding.AwayFromZero)) * Notch;
    }

    private void Turn(bool up)
    {
        if (up != isUp)
        {
            (isUp, held) = (up, 0);
        }
    }
}
