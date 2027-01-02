using System.Runtime.InteropServices;

namespace FormsApp;

/// <summary>What the app does with how its windows stand: how small and large they may be, their icon, one that isn't to be sized, one owned by another, and one of a second thread's.</summary>
internal static class Stands
{
    private static Form? held;

    /// <summary>Where the form stood by its own word, neither small nor large, since it was asked last: what an app that remembers its place would keep.</summary>
    private static readonly List<string> Went = [];

    [DllImport("user32.dll")]
    private static extern nint GetForegroundWindow();

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetWindowText(nint window, [Out] char[] into, int most);

    public static void Do(Form form, string[] asked)
    {
        switch (asked[1])
        {
            case "say":
                Program.Say($"stands {form.WindowState} {Told(Inside(form))} of {Told(Screen.FromControl(form).WorkingArea)} in {Told(Screen.FromControl(form).Bounds)}");
                break;
            case "follow":
                form.LocationChanged += (_, _) => Goes(form);
                form.SizeChanged += (_, _) => Goes(form);
                Program.Say("stands followed");
                break;
            case "went":
                Program.Say($"stands went: {string.Join(' ', Went.Distinct())}");
                Went.Clear();
                break;
            case "keeps":
                // What an app that is closed keeps as its place.
                Program.Say($"stands kept at {Told(form.WindowState == FormWindowState.Normal ? form.Bounds : form.RestoreBounds)}");
                break;
            case "limits":
                // Windows counts a window's limits with its frame; what is told here is what is in it.
                Size frame = form.Size - form.ClientSize;
                (form.MinimumSize, form.MaximumSize) = (new Size(260, 210) + frame, new Size(440, 350) + frame);
                Program.Say("stands limited 260,210 to 440,350");
                break;
            case "free":
                (form.MinimumSize, form.MaximumSize) = (new Size(250, 200), Size.Empty);
                Program.Say("stands free");
                break;
            case "icon":
                using (Bitmap picture = new(32, 32))
                {
                    using (Graphics on = Graphics.FromImage(picture))
                    {
                        on.Clear(Color.FromArgb(10, 200, 30));
                    }
                    form.Icon = Icon.FromHandle(picture.GetHicon());
                }
                Program.Say("stands with its icon");
                break;
            case "fixed":
                held = new() { Text = "Fixed", FormBorderStyle = FormBorderStyle.FixedSingle, MaximizeBox = false, MinimizeBox = false, StartPosition = FormStartPosition.Manual, Location = new Point(620, 160), ClientSize = new Size(260, 120) };
                held.Shown += (_, _) => Program.Say($"stands fixed {Told(Inside(held))}");
                held.Show();
                break;
            case "box-off" or "box-on":
                held!.ControlBox = asked[1] == "box-on";
                Program.Say($"stands with a control box {held.ControlBox}");
                break;
            case "owned":
                held = new() { Text = "Owned", FormBorderStyle = FormBorderStyle.SizableToolWindow, StartPosition = FormStartPosition.Manual, Location = new Point(620, 160), ClientSize = new Size(260, 120) };
                held.Shown += (_, _) => Program.Say($"stands owned {Told(Inside(held))}");
                held.Show(form);
                break;
            case "hide":
                held!.Hide();
                Program.Say("stands hidden");
                break;
            case "let-go":
                held?.Close();
                Program.Say("stands let go");
                break;
            case "front":
                char[] title = new char[80];
                Program.Say($"stands in front: {new string(title, 0, GetWindowText(GetForegroundWindow(), title, title.Length))}");
                break;
            case "aside":
                Thread second = new(() =>
                {
                    Application.Run(new Asking { Text = "Aside", Name = "aside", StartPosition = FormStartPosition.Manual, Location = new Point(620, 420) });
                    Program.Say("aside ends");
                });
                second.SetApartmentState(ApartmentState.STA);
                second.Start();
                break;
            default:
                Program.Say($"no such stand: {asked[1]}");
                break;
        }
    }

    private static void Goes(Form form)
    {
        if (form.WindowState == FormWindowState.Normal)
        {
            Went.Add(Told(Inside(form)));
        }
    }

    private static Rectangle Inside(Form form) => form.RectangleToScreen(form.ClientRectangle);

    private static string Told(Rectangle area) => $"{area.X},{area.Y},{area.Width},{area.Height}";
}
