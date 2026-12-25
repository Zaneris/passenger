namespace Passenger.Win32;

/// <summary>The window tool tips come up in. It takes the tips a program gives it, as Windows Forms ends the program's own step with an exception where one is not
/// taken, and keeps the times it is given; it shows none yet.</summary>
internal sealed class ToolTips(Window window) : SystemControl(window)
{
    /// <summary>Its messages (TTM_).</summary>
    private const uint First = Wm.User, Last = Wm.User + 0x64, SetDelay = Wm.User + 3, GetDelay = Wm.User + 21, AddTool = Wm.User + 50;

    /// <summary>Which of its times (TTDT_): all by the first of them, until the next tip, how long one stays, and until the first; and what each is in milliseconds.</summary>
    private const int All = 0, Next = 1, Stays = 2, Comes = 3;

    private readonly int[] times = [500, 100, 5000, 500];

    protected override bool TakesKeys => false;

    protected override nint? Answer(uint message, nint w, nint l)
    {
        switch (message)
        {
            case AddTool:
                return 1;
            case GetDelay when w is >= All and <= Comes:
                return times[w == All ? Comes : (int)w];
            case SetDelay when w is >= All and <= Comes:
                Time((int)w, (short)l);
                return 0;
            case >= First and <= Last:
                return 0;
            default:
                return null;
        }
    }

    /// <summary>A time given; the first of them gives the others, in the measure Windows has them in to one another.</summary>
    private void Time(int which, int given)
    {
        const int Tenfold = 10, Fifth = 5;
        if (which != All)
        {
            times[which] = given;
            return;
        }
        (times[Next], times[Stays], times[Comes]) = (given / Fifth, given * Tenfold, given);
    }

    protected override void Draw(DeviceContext context) => context.Fill(Client, SystemColors.Of(SystemColor.InfoBackground));
}
