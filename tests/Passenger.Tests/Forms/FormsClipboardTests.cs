using System.Diagnostics;
using Passenger.App.Godot;
using Passenger.Core;

namespace Passenger.Tests.Forms;

/// <summary>Rich text, HTML and an app's own formats on the clipboard of a Windows Forms app off Windows: by the names other programs know them by, on a clipboard in the
/// test's memory, and from one running app to another on an X server of the test's own; never the person's clipboard.</summary>
[AboutMacOS]
[Collection(Beside.Name)]
public sealed class FormsClipboardTests
{
    /// <summary>The app's format no other program gets, which its author is told.</summary>
    internal const string ForItselfAlone = "FormsApp rows";

    internal const string OwnSaid = "clips own 01020300 order 12 Añez sound False";

    private static string Rich => OperatingSystem.IsMacOS() ? "public.rtf" : "text/rtf";

    private static string Html => OperatingSystem.IsMacOS() ? "public.html" : "text/html";

    [Fact]
    public async Task Rich_text_and_html_go_to_other_programs_and_come_from_them()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Windows has its own clipboard");
        await using FormsAppRun app = (await FormsAppRun.StartAsync(seen: false))!;
        UnseenHands hands = (UnseenHands)app.Hands;
        await app.SaysAsync("there");
        await Flow.StepAsync("a rich text box's copy is rich text there, and still the app's own", async () =>
        {
            await CopiedAsync(app, "rich");
            string there = await hands.OfDeskAsync($"clip-format {Rich}");
            Assert.StartsWith(@"{\rtf1", there, StringComparison.Ordinal);
            Assert.DoesNotContain('\0', there);
            Assert.StartsWith("clips text 'a bold word' rich with bold", await SaidAsync(app), StringComparison.Ordinal);
        });
        await Flow.StepAsync("it is pasted without its looks where an app asks for the text", async () =>
        {
            await CopiedAsync(app, "rich");
            Assert.Equal("clips pasted '[a bold word]' plain", await SaidAsync(app, "rich-pasted-plain"));
        });
        await Flow.StepAsync("a grid's rows are a page's table there, with none of the lines Windows says its place by", async () =>
        {
            await CopiedAsync(app, "grid");
            string there = await hands.OfDeskAsync($"clip-format {Html}");
            // Windows Forms writes a letter beyond ASCII by its number there.
            Assert.Contains("Gr&#246;&#223;e", there, StringComparison.Ordinal);
            Assert.Contains("<TABLE", there, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("charset", there, StringComparison.Ordinal);
            Assert.DoesNotContain("StartHTML", there, StringComparison.Ordinal);
        });
        await Flow.StepAsync("another program's page is pasted as the part it copied", async () =>
        {
            await hands.OfDeskAsync($"clip-put-format {Html} <b>Maß</b> 🚀");
            Assert.Equal("clips text 'beside it' rich none html '<b>Maß</b> 🚀'", await SaidAsync(app));
        });
        await Flow.StepAsync("another program's rich text is pasted", async () =>
        {
            await hands.OfDeskAsync($@"clip-put-format {Rich} {{\rtf1\ansi a \b word\b0 }}");
            Assert.StartsWith("clips text 'beside it' rich with bold", await SaidAsync(app), StringComparison.Ordinal);
        });
        await Flow.StepAsync("an object no other program could take is pasted in the app that copied it", async () =>
        {
            await CopiedAsync(app, "rows");
            Assert.Equal("clips rows 3 text '' in one byte a letter ''", await SaidAsync(app, "rows-said"));
        });
        await Flow.StepAsync("until another program puts something there", async () =>
        {
            await hands.OfDeskAsync("clip-put from elsewhere");
            Assert.Equal("clips rows none text 'from elsewhere' in one byte a letter 'from elsewhere'", await SaidAsync(app, "rows-said"));
        });
        await Flow.StepAsync("a text in letters of one byte alone is a text for others, and in those letters alone for the app", async () =>
        {
            await CopiedAsync(app, "narrow");
            Assert.Equal("Grüße", await hands.OfDeskAsync("clip"));
            Assert.Equal("clips rows none text '' in one byte a letter 'Grüße'", await SaidAsync(app, "rows-said"));
        });
        await app.AskAsync("close");
        Assert.Contains(await app.ErrorsAsync(), line => line.Contains(ForItselfAlone, StringComparison.Ordinal));
        Assert.Equal(0, await app.EndsAsync(ForItselfAlone));
    }

    [Fact]
    public async Task An_apps_own_formats_go_to_another_running_app()
    {
        Assert.SkipUnless(OperatingSystem.IsLinux(), "An X server of the test's own is Linux's; a Mac has one clipboard, the person's");
        FormsAppRun? first = await FormsAppRun.StartAsync(seen: true);
        Assert.SkipWhen(first is null, "Xvfb is not installed, so no X server draws to memory here");
        await using FormsAppRun one = first;
        await using FormsAppRun two = (await FormsAppRun.StartAsync(seen: true))!;
        await one.SaysAsync("there");
        await two.SaysAsync("there");
        await CopiedAsync(one, "own");
        await UntilSaidAsync(two, "own-said", OwnSaid);
        await CopiedAsync(two, "sound");
        await UntilSaidAsync(one, "own-said", "clips own  order none  sound True");
        await CopiedAsync(one, "rich");
        await UntilSaidAsync(two, "said", "clips text 'a bold word' rich with bold");
        await CopiedAsync(two, "grid");
        await UntilSaidAsync(one, "said", "Größe");
        // What one has for itself alone is its own until the other puts something there.
        await CopiedAsync(one, "rows");
        await UntilSaidAsync(two, "rows-said", "rows none text ''");
        Assert.Contains("rows 3", await SaidAsync(one, "rows-said"), StringComparison.Ordinal);
        await CopiedAsync(two, "rich");
        await UntilSaidAsync(one, "rows-said", "rows none text 'a bold word'");
        foreach (FormsAppRun each in new[] { one, two })
        {
            await each.AskAsync("close");
            Assert.Equal(0, await each.EndsAsync(ForItselfAlone));
        }
    }

    /// <summary>A program of GTK's, as GNOME's are: what is on the clipboard by a name, or some of it put there until its input ends.</summary>
    private const string OfGtk = """
        import gi, sys, threading
        gi.require_version("Gdk", "4.0")
        gi.require_version("Gtk", "4.0")
        from gi.repository import Gdk, Gio, GLib, Gtk
        if not Gtk.init_check():
            sys.exit(3)
        clipboard, loop = Gdk.Display.get_default().get_clipboard(), GLib.MainLoop()

        def came(there, result):
            try:
                stream, _ = there.read_finish(result)
                # It comes as the loop goes round, so it is not waited for here.
                Gio.MemoryOutputStream.new_resizable().splice_async(
                    stream, Gio.OutputStreamSpliceFlags.CLOSE_SOURCE | Gio.OutputStreamSpliceFlags.CLOSE_TARGET, GLib.PRIORITY_DEFAULT, None, whole)
            except GLib.Error as error:
                sys.stdout.write(f"none: {error.message}")
                loop.quit()

        def whole(into, result):
            into.splice_finish(result)
            sys.stdout.buffer.write(into.steal_as_bytes().get_data())
            loop.quit()

        def put(name, text):
            return Gdk.ContentProvider.new_for_bytes(name, GLib.Bytes.new(text.encode()))

        if sys.argv[1] == "check":
            sys.exit(0)
        if sys.argv[1] == "read":
            clipboard.read_async([sys.argv[2]], GLib.PRIORITY_DEFAULT, None, came)
        else:
            clipboard.set_content(Gdk.ContentProvider.new_union([put(sys.argv[2], sys.argv[3]), put("text/plain;charset=utf-8", "beside it")]))
            threading.Thread(target=lambda: (sys.stdin.read(), GLib.idle_add(loop.quit)), daemon=True).start()
        loop.run()
        """;

    [Fact]
    public async Task Programs_of_another_toolkit_take_rich_text_and_html_from_an_app_and_give_it_theirs()
    {
        Assert.SkipUnless(OperatingSystem.IsLinux() && Programs.OnPath("python3") is not null, "GTK's Python library is Linux's");
        FormsAppRun? started = await FormsAppRun.StartAsync(seen: true);
        Assert.SkipWhen(started is null, "Xvfb is not installed, so no X server draws to memory here");
        await using FormsAppRun app = started;
        string display = (await VirtualDisplays.OpenAsync(TestContext.Current.CancellationToken))!;
        await app.SaysAsync("there");
        Assert.SkipWhen((await ChildProcesses.RunAsync(Gtk("check"), limit: Restore.Limit, cancel: TestContext.Current.CancellationToken)).ExitCode != 0, "This machine has no GTK 4 for Python");
        await CopiedAsync(app, "rich");
        await UntilReadAsync("text/rtf", @"{\rtf1");
        await CopiedAsync(app, "grid");
        await UntilReadAsync("text/html", "Gr&#246;&#223;e");
        await PastedAsync("text/html", "<b>Maß</b>", "html '<b>Maß</b>'");
        await PastedAsync("text/rtf", @"{\rtf1\ansi a \b word\b0 }", "rich with bold");
        await app.AskAsync("close");
        Assert.Equal(0, await app.EndsAsync());

        ProcessStartInfo Gtk(params string[] arguments)
        {
            ProcessStartInfo start = ChildProcesses.Command("python3", ["-I", "-c", OfGtk, .. arguments]);
            (start.Environment["DISPLAY"], start.Environment["GDK_BACKEND"]) = (display, "x11");
            start.Environment.Remove("WAYLAND_DISPLAY");
            return start;
        }

        async Task UntilReadAsync(string name, string part)
        {
            string read = string.Empty;
            await Waiting.UntilAsync(async () => (read = (await ChildProcesses.RunAsync(Gtk("read", name), limit: Restore.Limit, cancel: TestContext.Current.CancellationToken)).Output).Contains(part, StringComparison.Ordinal), TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);
            Assert.Contains(part, read, StringComparison.Ordinal);
        }

        async Task PastedAsync(string name, string given, string part)
        {
            ProcessStartInfo start = Gtk("put", name, given);
            (start.RedirectStandardInput, start.RedirectStandardOutput, start.RedirectStandardError) = (true, true, true);
            using Process gives = await ChildProcesses.StartAsync(start);
            await UntilSaidAsync(app, "said", part);
            // It gives what it has for as long as it runs, and ends with its input.
            gives.StandardInput.Close();
            Assert.True(await Waiting.UntilAsync(() => !DotnetProcesses.Runs(gives.Id), TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken), "GTK's program did not end with its input");
        }
    }

    internal static async Task CopiedAsync(FormsAppRun app, string what)
    {
        await app.AskAsync($"clips {what}");
        await app.SaysAsync("copied");
    }

    private static async Task<string> SaidAsync(FormsAppRun app, string what = "said")
    {
        await app.AskAsync($"clips {what}");
        return await app.SaysAsync("clips ");
    }

    /// <summary>What one app put there is the X server's a moment after the app has gone on.</summary>
    internal static async Task UntilSaidAsync(FormsAppRun app, string what, string part)
    {
        string said = string.Empty;
        await Waiting.UntilAsync(async () => (said = await SaidAsync(app, what)).Contains(part, StringComparison.Ordinal), TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);
        Assert.Contains(part, said, StringComparison.Ordinal);
    }
}
