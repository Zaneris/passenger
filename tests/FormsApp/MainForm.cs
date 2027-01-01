using Microsoft.VisualBasic.FileIO;
using VisualBasic = Microsoft.VisualBasic.FileIO.FileSystem;

namespace FormsApp;

/// <summary>A form with a menu, buttons and a surface of its own, which says what comes to each.</summary>
internal sealed class MainForm : Form
{
    private readonly Button button = new() { Name = "button", Text = "Press me", Bounds = new Rectangle(20, 40, 120, 30) };
    private readonly Button other = new() { Name = "other", Text = "Another", Bounds = new Rectangle(160, 40, 120, 30) };
    private readonly Surface surface = new() { Name = "surface", Bounds = new Rectangle(20, 90, 260, 120), BorderStyle = BorderStyle.FixedSingle, Anchor = AnchorStyles.Left | AnchorStyles.Top | AnchorStyles.Right | AnchorStyles.Bottom };
    private readonly MenuStrip menu = new() { Name = "menu" };
    private readonly System.Windows.Forms.Timer timer = new() { Interval = 20 };
    private readonly AutoResetEvent free = new(false);
    private int ticks;
    private NotifyIcon? tray, secondTray;

    public MainForm()
    {
        (Text, StartPosition, Location, ClientSize, MinimumSize) = ("Forms app", FormStartPosition.Manual, new Point(200, 150), new Size(300, 230), new Size(250, 200));
        Icon = SystemIcons.Information;
        ToolStripMenuItem file = new("&File");
        file.DropDownItems.Add("&Open", null, (_, _) => Program.Say("menu open")).MouseEnter += (_, _) => Program.Say("menu over open");
        file.DropDownItems.Add("&Close", null, (_, _) => Close());
        file.DropDownOpened += (_, _) => Program.Say($"menu down {Told(file.DropDown.Bounds)} item {Told(file.DropDown.RectangleToScreen(file.DropDownItems[0].Bounds))}");
        file.DropDownClosed += (_, _) => Program.Say("menu up");
        menu.Items.Add(file);
        MainMenuStrip = menu;
        Controls.AddRange([button, other, surface, menu]);
        foreach (Control each in Controls)
        {
            each.MouseEnter += (_, _) => Program.Say($"{each.Name} enter");
            each.MouseLeave += (_, _) => Program.Say($"{each.Name} leave");
            each.GotFocus += (_, _) => Program.Say($"{each.Name} focus");
        }
        button.Click += (_, _) => Program.Say("button click");
        other.Click += (_, _) => Program.Say("other click");
        timer.Tick += (_, _) => ticks++;
        timer.Start();
    }

    private static string Told(Rectangle area) => $"{area.X},{area.Y},{area.Width},{area.Height}";

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        Where();
        Thread reads = new(Read) { IsBackground = true };
        reads.Start();
    }

    private void Where()
    {
        Program.Say($"form at {Told(RectangleToScreen(ClientRectangle))} {WindowState}");
        foreach (Control each in Controls)
        {
            Program.Say($"{each.Name} at {Told(each.Parent!.RectangleToScreen(each.Bounds))}");
        }
        Program.Say("there");
    }

    private void Read()
    {
        while (Console.In.ReadLine() is { } line)
        {
            if (line == "free")
            {
                free.Set();
                continue;
            }
            Func<Task> does = () => DoAsync(line.Split(' '));
            BeginInvoke(does);
        }
        BeginInvoke(Close);
    }

    /// <summary>Does what a line asks; what is thrown would else be lost with the task.</summary>
    private async Task DoAsync(string[] asked)
    {
        try
        {
            await Do(asked);
        }
        catch (Exception e)
        {
            Program.Say($"{asked[0]} failed: {e}");
        }
    }

    private static async Task ManyPagesAsync(string folder)
    {
        const int Many = 12, Steps = 4;
        for (int step = 0; step < Steps; step++)
        {
            File.WriteAllText(Path.Combine(folder, $"step{step}.html"), step == Steps - 1 ? "<title>last</title>" : $"<title>{step}</title><script>location.href='step{step + 1}.html'</script>");
        }
        Form many = new() { Text = "Many", ClientSize = new Size(620, 320) };
        FlowLayoutPanel all = new() { Dock = DockStyle.Fill };
        many.Controls.Add(all);
        many.Show();
        int there = 0;
        for (int i = 0; i < Many; i++)
        {
            WebBrowser one = new() { Size = new Size(90, 90) };
            one.DocumentCompleted += (_, _) =>
            {
                _ = one.CanGoBack;
                if (one.DocumentTitle == "last" && ++there == Many)
                {
                    Program.Say("all there");
                    many.Close();
                }
            };
            all.Controls.Add(one);
            one.Navigate(Path.Combine(folder, "step0.html"));
            await Task.Delay(8);
        }
    }

    private Bare? bare;

    private async Task Do(string[] asked)
    {
        switch (asked[0])
        {
            case "where":
                Where();
                break;
            case "paint":
                Refresh();
                foreach (Control each in Controls)
                {
                    each.Refresh();
                }
                Program.Say("painted");
                break;
            case "size":
                ClientSize = new Size(int.Parse(asked[1]), int.Parse(asked[2]));
                Program.Say($"sized {ClientSize.Width},{ClientSize.Height}");
                break;
            case "state":
                WindowState = Enum.Parse<FormWindowState>(asked[1]);
                break;
            case "title":
                Text = asked[1];
                break;
            case "later":
                // later stays|goes: a form a timer opens, the one before it still there or gone by then
                const int While = 2000;
                System.Windows.Forms.Timer opens = new() { Interval = While };
                opens.Tick += (_, _) =>
                {
                    opens.Dispose();
                    new Asking { Text = "Later" }.Show();
                };
                opens.Start();
                Visible = asked[1] == "stays";
                break;
            case "placed":
                // placed X Y: a form whose client area is said to stand where the app has it
                Form placed = new() { Text = "Placed", StartPosition = FormStartPosition.Manual, Location = new Point(int.Parse(asked[1]), int.Parse(asked[2])), ClientSize = new Size(260, 140) };
                placed.Shown += (_, _) => Program.Say($"placed at {Told(placed.RectangleToScreen(placed.ClientRectangle))}");
                placed.Show();
                break;
            case "large":
                Large.Do(asked);
                break;
            case "through":
                SeenThrough.Do(asked[1]);
                break;
            case "quiet":
                new Quiet { Text = "Quiet" }.Show();
                break;
            case "beside" or "over":
                // Over the first button and beside the second, for the person to go back from.
                Form beside = new() { Text = "Beside", StartPosition = FormStartPosition.Manual, Bounds = new Rectangle(button.PointToScreen(Point.Empty) - new Size(20, 60), new Size(button.Width + 20, 140)) };
                beside.Shown += (_, _) => Program.Say("beside shown");
                beside.MouseDown += (_, _) => Program.Say("beside pressed");
                if (asked[0] == "over")
                {
                    beside.Show(this);
                }
                else
                {
                    // Owned by none; one shown for null is the active form's.
                    beside.Show();
                }
                break;
            case "dialog":
                Program.Say($"dialog said {new Asking().ShowDialog(this)}");
                break;
            case "mouse":
                Program.Say($"mouse at {Cursor.Position.X},{Cursor.Position.Y}");
                break;
            case "box":
                Program.Say($"box said {MessageBox.Show(this, "Keep what you changed?", "Keep", MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question)}");
                break;
            case "boxes":
                // As a program at work is, while the person types on.
                Program.Say("at work");
                Thread.Sleep(int.Parse(asked[1]));
                Program.Say($"first said {MessageBox.Show(this, "Delete it?", "First", MessageBoxButtons.YesNo)}");
                Program.Say($"second said {MessageBox.Show(this, "For good?", "Second", MessageBoxButtons.YesNo)}");
                break;
            case "dialogs":
                Program.Say($"dialogs said {new Asking().ShowDialog(this)}");
                Program.Say($"dialogs said {new Asking { Name = "next" }.ShowDialog(this)}");
                break;
            case "color":
                // color full|small: 200, 100, 50 to begin with.
                using (ColorDialog color = new() { Color = Color.FromArgb(200, 100, 50), FullOpen = asked[1] == "full", CustomColors = [0x112233] })
                {
                    DialogResult said = color.ShowDialog(this);
                    Program.Say($"color said {said} {color.Color.R},{color.Color.G},{color.Color.B} and keeps {color.CustomColors[0]:X6}");
                }
                break;
            case "font":
                // font LEAST MOST: Arial 12, and what is applied while the dialog is up.
                using (FontDialog font = new() { Font = new Font("Arial", 12), ShowApply = true, ShowColor = true, MinSize = int.Parse(asked[1]), MaxSize = int.Parse(asked[2]) })
                {
                    font.Apply += (_, _) => Program.Say($"font applied {font.Font.Name} {font.Font.SizeInPoints} {font.Font.Style} {font.Color.ToArgb():X8}");
                    DialogResult said = font.ShowDialog(this);
                    Program.Say($"font said {said} {font.Font.Name} {Math.Round(font.Font.SizeInPoints)} {font.Font.Style} {font.Color.ToArgb():X8}");
                }
                break;
            case "print" or "printer" or "print-dialog" or "page-setup" or "preview" or "slip":
                Printing.Do(this, asked);
                break;
            case "open":
                using (OpenFileDialog open = new() { Title = "Pick", InitialDirectory = asked[1], Filter = "Text|*.txt;*.md|All|*.*", FilterIndex = 2, Multiselect = true })
                {
                    int times = 0;
                    open.FileOk += (_, answer) => answer.Cancel = times++ == 0;
                    Program.Say($"open said {open.ShowDialog(this)} {string.Join('|', open.FileNames)} of {open.FilterIndex} at the {times}. time");
                }
                break;
            case "save-as":
                // save-as FOLDER EXTENSION|- KIND asks|never
                using (SaveFileDialog save = new() { InitialDirectory = asked[1], DefaultExt = asked[2] == "-" ? null : asked[2], Filter = "Tables|*.csv;*.tsv|All|*.*", FilterIndex = int.Parse(asked[3]), OverwritePrompt = asked[4] == "asks" })
                {
                    int times = 0;
                    save.FileOk += (_, _) => times++;
                    Program.Say($"save-as said {save.ShowDialog(this)} {Path.GetFileName(save.FileName)} at the {times}. time");
                }
                break;
            case "save":
                using (SaveFileDialog save = new() { InitialDirectory = asked[1], FileName = asked[2], DefaultExt = "txt" })
                {
                    Program.Say($"save said {save.ShowDialog(this)} {save.FileName}");
                    Program.Say($"saved as {Path.GetFileName(save.FileName)} in {Path.GetDirectoryName(save.FileName)}");
                }
                break;
            case "tray":
                // An app that lives by its icon: a double click shows its window, its menu ends it.
                ContextMenuStrip menu = new() { Name = "tray menu" };
                menu.Items.Add("Tell", null, (_, _) => Program.Say("tray told"));
                menu.Items.Add(new ToolStripSeparator());
                ToolStripMenuItem more = new("&More") { DropDownItems = { new ToolStripMenuItem("Loud") { CheckOnClick = true, Checked = true }, new ToolStripMenuItem("Never") { Enabled = false } } };
                more.DropDownItemClicked += (_, chosen) => Program.Say($"tray {chosen.ClickedItem} chosen");
                menu.Items.Add(more);
                ToolStripMenuItem late = new("late");
                menu.Items.Add(late);
                menu.Opening += (_, _) => late.Text = "As it opens";
                // A list of what was opened last, filled as a person goes to it.
                ToolStripMenuItem recent = new("Recent") { DropDownItems = { new ToolStripMenuItem("Nothing yet") } };
                recent.DropDownOpening += (_, _) =>
                {
                    recent.DropDownItems.Clear();
                    recent.DropDownItems.Add("letter.txt", null, (_, _) => Program.Say("tray letter opened"));
                };
                menu.Items.Add(recent);
                menu.Opened += (_, _) => Program.Say($"tray menu at {Told(menu.Bounds)}");
                menu.Closed += (_, closed) => Program.Say($"tray menu closed, {closed.CloseReason}");
                NotifyIcon icon = tray = new() { Icon = SystemIcons.Information, Text = "Watching", ContextMenuStrip = menu, Visible = true };
                icon.MouseClick += (_, at) => Program.Say($"tray {at.Button} click");
                icon.DoubleClick += (_, _) =>
                {
                    Program.Say("tray double click");
                    Show();
                };
                icon.BalloonTipShown += (_, _) => Program.Say("tray note shown");
                icon.BalloonTipClicked += (_, _) => Program.Say("tray note clicked");
                icon.BalloonTipClosed += (_, _) => Program.Say("tray note closed");
                Program.Say("tray asked");
                break;
            case "tray-note":
                // tray-note KIND TITLE WORDS...: told by that icon.
                tray!.ShowBalloonTip(1000, asked[2], string.Join(' ', asked[3..]), Enum.Parse<ToolTipIcon>(asked[1]));
                break;
            case "tray-second":
                ContextMenuStrip otherMenu = new();
                otherMenu.Items.Add("Exit", null, (_, _) => Program.Say("tray second exit"));
                secondTray = new NotifyIcon() { Icon = SystemIcons.Error, Text = "Second", ContextMenuStrip = otherMenu, Visible = true };
                Program.Say("tray second there");
                break;
            case "tray-second-gone":
                secondTray!.Dispose();
                Program.Say("tray second gone");
                break;
            case "tray-gone":
                tray!.Visible = false;
                Program.Say("tray gone");
                break;
            case "note":
                using (NotifyIcon says = new() { Icon = SystemIcons.Warning, Text = "Says", Visible = true })
                {
                    says.BalloonTipClicked += (_, _) => Program.Say("note clicked");
                    says.ShowBalloonTip(1000, "Low", "Little is left", ToolTipIcon.Warning);
                    await Task.Delay(300);
                }
                Program.Say("note ends");
                break;
            case "notes":
                Notes notes = new();
                notes.Show(this);
                break;
            case "drops":
                // drops [FILE [X Y [LETTERS]]]: with a file to drag besides its words, at a place, its words so long.
                Drops drops = new(asked.ElementAtOrDefault(1), asked.Length > 3 ? new Point(int.Parse(asked[2]), int.Parse(asked[3])) : null, asked.Length > 4 ? int.Parse(asked[4]) : 0);
                drops.Show(this);
                break;
            case "menu-keys":
                new MenuKeys().Show(this);
                break;
            case "web":
                WebShown.Made("stays", string.Join(' ', asked[1..])).Show(this);
                break;
            case "web-go":
                WebShown.Last!.Navigate(asked[1]);
                break;
            case "web-tries":
                WebShown.Tries().Show();
                break;
            case "web-heard":
                WebShown.Heard().Show();
                break;
            case "web-do":
                WebShown.Does(asked[1..]);
                break;
            case "web-back":
                Program.Say($"went back {WebShown.Last!.GoBack()}");
                break;
            case "days":
                Days days = new();
                days.Show(this);
                break;
            case "moves":
                Moves.Made().Show(this);
                break;
            case "moves-hidden":
                Moves.Hides();
                break;
            case "copy-picture":
                using (Bitmap picture = new(3, 2))
                {
                    picture.SetPixel(2, 1, Color.FromArgb(10, 200, 30));
                    Clipboard.SetImage(picture);
                }
                Program.Say("copied");
                break;
            case "copy-files":
                Clipboard.SetFileDropList([.. asked[1..]]);
                Program.Say("copied");
                break;
            case "copy-lines":
                Clipboard.SetText("one\r\ntwo");
                Program.Say("copied");
                break;
            case "stands":
                Stands.Do(this, asked);
                break;
            case "clips":
                Clips.Do(asked);
                break;
            case "clipped-lines":
                Program.Say($"clipped lines {Clipboard.GetText().Replace("\r", "\\r").Replace("\n", "\\n")}");
                break;
            case "clipped":
                using (Image? there = Clipboard.GetImage())
                {
                    string files = string.Join(' ', Clipboard.GetFileDropList().Cast<string>());
                    Program.Say($"clipped text '{Clipboard.GetText()}' picture {(there is Bitmap seen ? $"{seen.Width}x{seen.Height} {seen.GetPixel(seen.Width - 1, seen.Height - 1).ToArgb():X8}" : "none")} files {files}");
                }
                break;
            case "texts":
                Texts texts = new();
                texts.Show(this);
                break;
            case "readers":
                new Spoken().Show(this);
                break;
            case "long-details":
                LongDetails.Show(this);
                break;
            case "readers-grow":
                OwnedForms.OfType<Spoken>().Single().Grow();
                break;
            case "readers-cut":
                OwnedForms.OfType<Spoken>().Single().Cut();
                break;
            case "readers-more" or "readers-fewer":
                OwnedForms.OfType<Spoken>().Single().Lengthen(isMore: asked[0] == "readers-more");
                break;
            case "choices":
                Choices choices = new();
                choices.Show(this);
                break;
            case "told":
                Program.Say($"told {Many.Told}");
                break;
            case "many":
                new Many().Show(this);
                break;
            case "tables":
                Tables tables = new();
                tables.Show(this);
                break;
            case "busy":
                Program.Say("busy");
                free.WaitOne();
                break;
            case "hide":
                Hide();
                Program.Say("hidden");
                break;
            case "hide-changing":
                // As a program in the background goes on with its window.
                Hide();
                (Width, Text) = (Width + 10, Text + "!");
                (Width, Text) = (Width - 10, Text[..^1]);
                Program.Say("hidden");
                break;
            case "icon":
                using (MemoryStream saved = new())
                {
                    SystemIcons.Application.Save(saved);
                    saved.Position = 0;
                    using Icon read = new(saved);
                    Program.Say($"icon of {read.Width} by {read.Height}");
                }
                break;
            case "sh":
                // sh KIND FROM FROM TO, as a program that calls the shell itself.
                Program.Operation operation = new() { Kind = uint.Parse(asked[1]), From = asked[2] + '\0' + asked[3] + "\0\0", To = asked[4] + "\0\0" };
                Program.Say($"sh said {(Program.SHFileOperation(ref operation) == 0 ? "done" : "not done")}{(operation.Aborted ? ", some left" : "")}");
                break;
            case "trash":
                VisualBasic.DeleteFile(asked[1], UIOption.OnlyErrorDialogs, RecycleOption.SendToRecycleBin);
                Program.Say("trashed");
                break;
            case "copies":
                foreach ((string what, Action does) in new (string, Action)[]
                {
                    ("without a question", () => VisualBasic.CopyFile(asked[1] + "\\new.txt", asked[1] + "\\old.txt", UIOption.OnlyErrorDialogs)),
                    ("asked, and no", () => VisualBasic.CopyFile(asked[1] + "\\other.txt", asked[1] + "\\old.txt", UIOption.AllDialogs, UICancelOption.DoNothing)),
                    ("a folder, all replaced", () => VisualBasic.CopyDirectory(asked[1] + "\\from", asked[1] + "\\to", UIOption.AllDialogs)),
                    ("deleted, and no", () => VisualBasic.DeleteFile(asked[1] + "\\other.txt", UIOption.AllDialogs, RecycleOption.DeletePermanently)),
                    ("moved", () => VisualBasic.MoveDirectory(asked[1] + "\\from", asked[1] + "\\Made\\there", UIOption.OnlyErrorDialogs)),
                })
                {
                    try
                    {
                        does();
                        Program.Say($"{what}: done");
                    }
                    catch (OperationCanceledException)
                    {
                        Program.Say($"{what}: left");
                    }
                }
                break;
            case "folder":
                using (FolderBrowserDialog folder = new() { Description = "Where", UseDescriptionForTitle = true, InitialDirectory = asked[1] })
                {
                    Program.Say($"folder said {folder.ShowDialog(this)} {folder.SelectedPath}");
                }
                break;
            case "thread":
                Thread second = new(() =>
                {
                    Application.Run(new Asking { Text = "Second", Name = "second" });
                    Program.Say("second ends");
                });
                second.SetApartmentState(ApartmentState.STA);
                second.Start();
                break;
            case "await":
                int thread = Environment.CurrentManagedThreadId;
                await Task.Delay(50);
                Program.Say($"awaited on its thread {thread == Environment.CurrentManagedThreadId}");
                break;
            case "ticks":
                Program.Say($"ticks {ticks}");
                break;
            case "picture":
                using (Bitmap drawn = new(ClientSize.Width, ClientSize.Height))
                {
                    DrawToBitmap(drawn, ClientRectangle);
                    drawn.Save(asked[1]);
                }
                Program.Say($"pictured at {Told(Bounds)}");
                break;
            case "hotkey":
                // hotkey ID WITH KEY
                Program.Say($"hotkey {asked[1]} {ByHand.RegisterHotKey(Handle, int.Parse(asked[1]), uint.Parse(asked[2]), (uint)Enum.Parse<Keys>(asked[3]))}");
                break;
            case "screen":
                // screen PATH [LEFT TOP]
                using (Bitmap taken = new(Screen.PrimaryScreen!.Bounds.Width, Screen.PrimaryScreen.Bounds.Height))
                {
                    using (Graphics onto = Graphics.FromImage(taken))
                    {
                        onto.CopyFromScreen(asked.Length > 3 ? new Point(int.Parse(asked[2]), int.Parse(asked[3])) : Point.Empty, Point.Empty, taken.Size);
                    }
                    taken.Save(asked[1]);
                    Program.Say($"screen taken {taken.Width},{taken.Height}");
                }
                break;
            case "bare":
                // bare Sizable|None, or the state it is to have
                if (Enum.TryParse(asked[1], out FormWindowState state))
                {
                    bare!.Stand(state);
                    break;
                }
                bare = new Bare(isSized: asked[1] == "Sizable");
                bare.Show();
                break;
            case "flash":
                Program.Say($"flash {asked[1]} {ByHand.Flash(Handle, asked[1] == "on")}");
                break;
            case "held":
                Program.Say($"held {ByHand.IsHeld(Enum.Parse<Keys>(asked[1]))}");
                break;
            case "hotkey-off":
                Program.Say($"hotkey-off {asked[1]} {ByHand.UnregisterHotKey(Handle, int.Parse(asked[1]))}");
                break;
            case "close":
                Close();
                break;
            case "keeps":
                // keeps TIMES: so often the form says no as it is to close.
                closes.Keeps = int.Parse(asked[1]);
                Program.Say("keeps");
                break;
            case "asks-to-close":
                // Asks the person as it is to close, by a box that stands until they answer.
                FormClosing += (_, e) => e.Cancel = MessageBox.Show(this, "Leave what isn't saved?", "Leave", MessageBoxButtons.YesNo) == DialogResult.No;
                Program.Say("asks to close");
                break;
            case "fails-to-close":
                // Can't save as it is to close.
                FormClosing += (_, _) => throw new IOException("no room is left");
                Program.Say("fails to close");
                break;
            case "web-many":
                // web-many FOLDER: page after page control comes, while those before are on their way from page to page.
                await ManyPagesAsync(asked[1]);
                break;
            case "after":
                Program.After = () =>
                {
                    Thread.Sleep(700);
                    Program.Say("after the loop");
                };
                Program.Say("something after");
                break;
            case "slow":
                Program.SlowBeside(() => BeginInvoke(() =>
                {
                    // In front of it, by which the main form is told of the end before it.
                    Activate();
                    Program.Say("a slow form beside");
                }));
                break;
            case "both-slow":
                // Whichever is told of the end first, the other's loop goes on meanwhile.
                FormClosed += (_, _) => Thread.Sleep(Program.SlowTime);
                Program.Wakes();
                Program.SlowBeside(() => BeginInvoke(() => Program.Say("both slow")), holds: true);
                break;
            case "next":
                Program.After = Program.Next;
                Program.Say("another form after");
                break;
            case "loads":
                Program.After = Program.Loads;
                Program.LoopBeside();
                Program.Say("loads after");
                break;
            case "wakes-late":
                Program.After = Program.WakesLate;
                Program.Say("wakes late after");
                break;
            case "leaves":
                Program.After = () => new Thread(() => Thread.Sleep(Timeout.Infinite)).Start();
                Program.Say("leaves a thread");
                break;
            case "hides":
                closes.Hides = true;
                Program.Say("hides");
                break;
            case "own-quit":
                // A shortcut of the app's own on the key a Mac quits by.
                ToolStripMenuItem own = new("Own", null, (_, _) => Program.Say("own quit")) { ShortcutKeys = Keys.Control | Keys.Q };
                MainMenuStrip!.Items.Add(own);
                Program.Say("own quit there");
                break;
        }
    }

    protected override void WndProc(ref Message m)
    {
        const int Hotkey = 0x312;
        base.WndProc(ref m);
        if (m.Msg == Hotkey)
        {
            Program.Say($"pressed {m.WParam}");
        }
    }

    protected override void OnActivated(EventArgs e)
    {
        base.OnActivated(e);
        Program.Say("form activated");
    }

    protected override void OnDeactivate(EventArgs e)
    {
        base.OnDeactivate(e);
        Program.Say("form deactivated");
    }

    protected override void OnResizeBegin(EventArgs e)
    {
        base.OnResizeBegin(e);
        Program.Say("form resize begins");
    }

    protected override void OnResizeEnd(EventArgs e)
    {
        base.OnResizeEnd(e);
        Program.Say($"form resize ends at {ClientSize.Width},{ClientSize.Height}");
    }

    protected override void OnClientSizeChanged(EventArgs e)
    {
        base.OnClientSizeChanged(e);
        Program.Say($"form size {ClientSize.Width},{ClientSize.Height} {WindowState}");
    }

    /// <summary>What the form does as it is to close: keeps itself open so many times, or hides, as an app does that lives by its icon.</summary>
    private (int Keeps, bool Hides) closes;

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        base.OnFormClosing(e);
        Program.Say($"form closing {e.CloseReason}");
        if (closes.Hides && e.CloseReason == CloseReason.UserClosing)
        {
            e.Cancel = true;
            Hide();
            Program.Say("form hidden");
        }
        else if (closes.Keeps > 0)
        {
            e.Cancel = true;
            closes.Keeps--;
            Program.Say("form stays");
        }
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        base.OnFormClosed(e);
        Program.Say($"form closed {e.CloseReason}");
    }
}
