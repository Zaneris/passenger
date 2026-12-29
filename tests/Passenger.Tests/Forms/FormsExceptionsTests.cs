using Passenger.Core;

namespace Passenger.Tests.Forms;

/// <summary>An exception an app's own handler throws, by where Windows called the handler from: where it does that in the app's own mode, the exception goes on to whoever caught it around the call or
/// around Application.Run; where its kernel does, the app ends there, whoever would catch it. Asked of Windows itself on a runner, by the same rows; with ThreadException, Windows
/// Forms catches each before any of that.</summary>
[Collection(Beside.Name)]
public sealed class FormsExceptionsTests
{
    private const string Told = "told mine, open True, ended, 0", Unhandled = "unhandled mine, ends";

    /// <summary>What an app says and ends with by an exception that comes back, with no catch and with one around Application.Run, and by one that doesn't.</summary>
    private static readonly string[] ComesBack = [Unhandled, "caught mine, 5", Told], EndsThere = [Unhandled, Unhandled, Told];

    private static readonly (string Place, string[] Says)[] Rows =
    [
        ("click", ComesBack), ("timer", ComesBack), ("shown", ComesBack), ("closing", ComesBack), ("posted", ComesBack), ("title", ComesBack), ("typed", ComesBack), ("set", ComesBack), ("enabled", ComesBack),
        ("load", EndsThere), ("handle", EndsThere), ("child", EndsThere), ("paint", EndsThere), ("resize", EndsThere), ("focus", EndsThere), ("hidden", EndsThere), ("gone", EndsThere), ("closebox", EndsThere),
        // Caught by who called what called the handler.
        ("sent", ["by the sender mine, open True, ended, 0", "by the sender mine, open True, ended, 0", "told mine, sent, open True, ended, 0"]),
        ("box", ["by the box's caller mine, open True, ended, 0", "by the box's caller mine, open True, ended, 0", "told mine, box ended, open True, ended, 0"]),
        ("dialogclick", ["by the dialog's caller mine, open True, ended, 0", "by the dialog's caller mine, open True, ended, 0", "told mine, dialog ended, open True, ended, 0"]),
        ("dialogload", [Unhandled, Unhandled, "told mine, open True, dialog ended, ended, 0"]),
        ("windows", ["by the caller mine, open True, ended, 0", "by the caller mine, open True, ended, 0", "by the caller mine, open True, ended, 0"]),
        ("sorted", ["by the caller mine, open True, ended, 0", "by the caller mine, open True, ended, 0", "told mine, done, open True, ended, 0"]),
    ];

    [Fact]
    public async Task An_exception_of_an_apps_handler_ends_where_it_does_on_Windows()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows() && !TestRun.OnRunner, "its windows would open on the person's desktop");
        string folder = PathNames.Canonical(TestFolders.Create("forms-throws-")), app = Path.Combine(folder, "App");
        string version = await FormsPackage.PackAsync(folder);
        Directory.CreateDirectory(app);
        File.WriteAllText(Path.Combine(app, "App.csproj"), FormsPackage.Project(version, FormsPackage.Framework, string.Empty, string.Empty));
        File.WriteAllText(Path.Combine(app, "Program.cs"), Program);
        ChildResult built = await ChildProcesses.RunAsync(ChildProcesses.DotnetCommand(["build", app, "-nologo"], folder), cancel: TestContext.Current.CancellationToken);
        Assert.True(built.Succeeded, built.Output + built.Error);
        List<string> expected = [], said = [];
        foreach ((string place, string[] says) in Rows)
        {
            foreach ((int at, string mode) in ((string[])["throw", "throw-around", "tell"]).Index())
            {
                expected.Add($"{place} {mode}: {says[at]}");
                System.Diagnostics.ProcessStartInfo start = ChildProcesses.Command(Path.Combine(app, "bin", "Debug", FormsPackage.Framework, OperatingSystem.IsWindows() ? "App.exe" : "App"), [place, mode], app);
                FormsAppRun.AtHome(start, Path.Combine(folder, "home"));
                if (!OperatingSystem.IsWindows())
                {
                    FormsAppRun.Unseen(start, $"nobody-{Guid.NewGuid():N}"[..20]);
                }
                ChildResult ended = await ChildProcesses.RunAsync(start, limit: TimeSpan.FromSeconds(20).Scaled(), cancel: TestContext.Current.CancellationToken);
                said.Add($"{place} {mode}: {string.Join(", ", ended.Output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))}, {(ended.ExitCode is 0 or 5 ? $"{ended.ExitCode}" : "ends")}");
            }
        }
        Assert.True(expected.SequenceEqual(said), $"What Windows does, and what was done where they differ:\n{string.Join('\n', expected.Zip(said).Where(each => each.First != each.Second).Select(each => $"{each.First}\n  {each.Second}"))}");
    }

    private const string Program = """
        using System.Runtime.InteropServices;

        internal static class Program
        {
            [DllImport("user32.dll", EntryPoint = "PostMessageW")]
            private static extern bool PostMessage(nint window, uint message, nint first, nint second);

            [DllImport("user32.dll", EntryPoint = "SendMessageW")]
            private static extern nint SendMessage(nint window, uint message, nint first, nint second);

            [DllImport("user32.dll", EntryPoint = "FindWindowW", CharSet = CharSet.Unicode)]
            private static extern nint FindWindow(string? type, string title);

            private delegate bool Each(nint window, nint given);

            [DllImport("user32.dll")]
            private static extern bool EnumWindows(Each each, nint given);

            private sealed class Sorts : System.Collections.IComparer
            {
                public int Compare(object? one, object? other)
                {
                    Thrown();
                    return 0;
                }
            }

            private sealed class Own(string place) : Form
            {
                private const int Asked = 0x8000 + 1;

                protected override void WndProc(ref Message m)
                {
                    if ((m.Msg == Asked && place is ("posted" or "sent")) || (place == "title" && m.Msg == 0xC && Visible))
                    {
                        Thrown();
                    }
                    base.WndProc(ref m);
                }
            }

            private static bool isThrown;

            private static void Thrown()
            {
                if (!isThrown)
                {
                    isThrown = true;
                    throw new InvalidOperationException("mine");
                }
            }

            [STAThread]
            private static int Main(string[] args)
            {
                (string place, string mode) = (args[0], args[1]);
                if (mode == "tell")
                {
                    Application.ThreadException += (_, thrown) => Console.WriteLine($"told {thrown.Exception.Message}");
                }
                else
                {
                    Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
                }
                AppDomain.CurrentDomain.UnhandledException += (_, thrown) => Console.WriteLine($"unhandled {((Exception)thrown.ExceptionObject).Message}");
                Own form = new(place) { Text = "throws" };
                Button button = new();
                form.Controls.Add(button);
                TextBox text = new() { Top = 40 }, other = new() { Top = 80 };
                ListView list = new() { Top = 120, View = View.List };
                list.Items.AddRange([new("b"), new("a")]);
                form.Controls.AddRange([text, other, list]);
                Form inner = new() { Text = "inner" };
                Button innerButton = new();
                inner.Controls.Add(innerButton);
                System.Windows.Forms.Timer closes = new() { Interval = 200 };
                inner.Shown += (_, _) => { if (place == "dialogclick") { PostMessage(innerButton.Handle, 0xF5, 0, 0); } closes.Start(); };
                closes.Tick += (_, _) => { closes.Stop(); inner.Close(); };
                innerButton.Click += (_, _) => Thrown();
                System.Windows.Forms.Timer timer = new() { Interval = 100 }, ends = new() { Interval = 700 };
                ends.Tick += (_, _) => { ends.Stop(); Console.WriteLine($"open {form.Visible}"); if (place is not ("closing" or "closebox")) { form.Close(); } else { Application.Exit(); } };
                button.Click += (_, _) => Thrown();
                timer.Tick += (_, _) => { timer.Stop(); if (place == "timer") { Thrown(); } if (place == "closing") { form.Close(); } if (place == "resize") { form.Width += 50; } if (place == "box") { PostMessage(FindWindow(null, "box"), 0x10, 0, 0); Thrown(); } };
                switch (place)
                {
                    case "load": form.Load += (_, _) => Thrown(); break;
                    case "handle": form.HandleCreated += (_, _) => Thrown(); break;
                    case "shown": form.Shown += (_, _) => Thrown(); break;
                    case "focus": other.GotFocus += (_, _) => Thrown(); break;
                    case "typed" or "set": text.TextChanged += (_, _) => Thrown(); break;
                    case "dialogload": inner.Load += (_, _) => Thrown(); break;
                    case "gone": text.HandleDestroyed += (_, _) => Thrown(); break;
                    case "enabled": text.EnabledChanged += (_, _) => Thrown(); break;
                    case "hidden": text.VisibleChanged += (_, _) => Thrown(); break;
                    case "paint": form.Paint += (_, _) => Thrown(); break;
                    case "closing" or "closebox": form.FormClosing += (_, _) => Thrown(); break;
                    case "resize": form.Resize += (_, _) => { if (form.Visible && timer.Interval == 101) { Thrown(); } }; break;
                }
                form.Shown += (_, _) =>
                {
                    ends.Start();
                    timer.Interval = 101;
                    timer.Start();
                    if (place == "click") { PostMessage(button.Handle, 0xF5, 0, 0); }
                    if (place == "posted") { PostMessage(form.Handle, 0x8001, 0, 0); }
                    if (place == "closebox") { PostMessage(form.Handle, 0x112, 0xF060, 0); }
                    if (place == "title") { form.BeginInvoke(() => form.Text = "another"); }
                    if (place == "focus") { form.BeginInvoke(() => other.Focus()); }
                    if (place == "typed") { PostMessage(text.Handle, 0x102, 'a', 0); }
                    if (place == "set") { form.BeginInvoke(() => text.Text = "set"); }
                    if (place is "dialogclick" or "dialogload") { form.BeginInvoke(() => { try { inner.ShowDialog(form); Console.WriteLine("dialog ended"); } catch (InvalidOperationException e) { Console.WriteLine($"by the dialog's caller {e.Message}"); } }); }
                    if (place == "box") { form.BeginInvoke(() => { try { MessageBox.Show(form, "box", "box"); Console.WriteLine("box ended"); } catch (InvalidOperationException e) { Console.WriteLine($"by the box's caller {e.Message}"); } }); }
                    if (place == "windows") { form.BeginInvoke(() => { try { EnumWindows((_, _) => { Thrown(); return true; }, 0); Console.WriteLine("done"); } catch (InvalidOperationException e) { Console.WriteLine($"by the caller {e.Message}"); } }); }
                    if (place == "sorted") { form.BeginInvoke(() => { try { list.ListViewItemSorter = new Sorts(); Console.WriteLine("done"); } catch (InvalidOperationException e) { Console.WriteLine($"by the caller {e.Message}"); } }); }
                    if (place == "gone") { form.BeginInvoke(() => text.Dispose()); }
                    if (place == "child") { form.BeginInvoke(() => { Button more = new(); more.HandleCreated += (_, _) => Thrown(); form.Controls.Add(more); }); }
                    if (place == "enabled") { form.BeginInvoke(() => text.Enabled = false); }
                    if (place == "hidden") { form.BeginInvoke(() => text.Visible = false); }
                    if (place == "sent") { form.BeginInvoke(() => { try { SendMessage(form.Handle, 0x8001, 0, 0); Console.WriteLine("sent"); } catch (InvalidOperationException e) { Console.WriteLine($"by the sender {e.Message}"); } }); }
                };
                if (place is "load" or "shown")
                {
                    // The handler below isn't reached where one before it threw.
                    ends.Start();
                }
                if (mode == "throw-around")
                {
                    try
                    {
                        Application.Run(form);
                    }
                    catch (InvalidOperationException e)
                    {
                        Console.WriteLine($"caught {e.Message}");
                        return 5;
                    }
                }
                else
                {
                    Application.Run(form);
                }
                Console.WriteLine("ended");
                return 0;
            }
        }
        """;
}
