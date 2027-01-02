namespace Win32Asks;

/// <summary>How far a calendar goes at an arrow and the wheel: by what its program set, and by how many months it shows side by side where it set nothing.</summary>
internal static partial class Dates
{
    public static void AskStepping()
    {
        using Form form = new() { Text = "Stepping", StartPosition = FormStartPosition.Manual, Location = new Point(200, 200), ClientSize = new Size(900, 420), TopMost = true };
        form.Show();
        form.Activate();
        foreach (int months in new[] { 1, 2, 3 })
        {
            foreach (int step in new[] { 0, 1, 2, 3, 12, 50 })
            {
                MonthCalendar shown = Shown(form, $"{months} shown, steps of {step}", 7, months, Today);
                shown.ScrollChange = step;
                const uint SetStep = 0x1014, GetStep = 0x1013;
                From(shown, Late, Late, "on", () => Press(shown, shown.Width - 16, 16));
                Step("on again", () => Press(shown, shown.Width - 16, 16));
                Step("back", () => Press(shown, 16, 16));
                Typing.MoveOver(shown.Handle, 100, 80);
                From(shown, Late, Late, "the wheel down", () => Typing.Turn(-120));
                Step("the wheel up", () => Typing.Turn(120));
                From(shown, Late, Late, "a page down", () => Typing.Key(PageDown));
                From(shown, Late, Late, "out to its year", () => Press(shown, shown.Width / 2 / months, 16));
                Step("and on there", () => Press(shown, shown.Width - 16, 16));
                Program.Tell($"{months} shown, steps of {step} told", $"{Native.SendMessageW(shown.Handle, GetStep, 0, 0)} {Native.SendMessageW(shown.Handle, SetStep, 5, 0)} {Native.SendMessageW(shown.Handle, GetStep, 0, 0)} {Native.SendMessageW(shown.Handle, SetStep, 0, 0)}");
            }
        }
    }
}
