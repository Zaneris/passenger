using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Passenger.App.Containers;
using Passenger.App.Settings;
using Passenger.App.ToolWindows;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Text;

namespace Passenger.Tests;

/// <summary>A source's lines pumped into a merged log under its name (a container's in the Containers window): every line
/// shown, its last too where it ends with no line break, and a line that never breaks shown in pieces as it comes; plain
/// output copied once on its way in and once into the console's text; a flood past what the console keeps cut to its end;
/// and a program's colours and styles drawn as it set them, every other control sequence showing nothing, a secret masked
/// where a colour code splits it; a masked stream made one string a read for its mask, and shown alike however its reads
/// split it; and a line the IDE says through the sink shown in the person's language, an agent reading it in English.</summary>
[SameOnEverySystem]
public sealed class ConsoleSinkTests
{
    private const string Prefix = "web | ";

    /// <summary>A console shows a program's output whole and in order however it comes, a line with no break, one of
    /// ten megabytes, a flood past what it keeps, its colours and styles and nothing of other control sequences, as one
    /// flow, each step the check one test made in an instance of its own.</summary>
    [AvaloniaFact]
    public void A_console_shows_a_programs_output_whole_and_in_order_with_its_looks()
    {
        Flow.StepApart<ConsoleSinkTests>("a merged logs source has its last line shown where it ends with no line break", t => t.A_merged_logs_source_has_its_last_line_shown_where_it_ends_with_no_line_break());
        Flow.StepApart<ConsoleSinkTests>("a merged logs line of ten megabytes with no break is shown in pieces before its source ends", t => t.A_merged_logs_line_of_ten_megabytes_with_no_break_is_shown_in_pieces_before_its_source_ends());
        Flow.StepApart<ConsoleSinkTests>("a flood past what the console keeps shows the end of it whole and in order", t => t.A_flood_past_what_the_console_keeps_shows_the_end_of_it_whole_and_in_order());
        Flow.StepApart<ConsoleSinkTests>("a programs colours and styles are its texts looks and every other control sequence shows nothing", t => t.A_programs_colours_and_styles_are_its_texts_looks_and_every_other_control_sequence_shows_nothing());
        Flow.StepApart<ConsoleSinkTests>("a merged logs source keeps its own colours its name plain", t => t.A_merged_logs_source_keeps_its_own_colours_its_name_plain());
        Flow.StepApart<ConsoleSinkTests>("a line the other stream writes into shows whole after it and a prompt with no line break as written", t => t.A_line_the_other_stream_writes_into_shows_whole_after_it_and_a_prompt_with_no_line_break_as_written());
        Flow.StepApart<ConsoleSinkTests>("a line the sink says shows in the persons language between a programs and reads in english for an agent", t => t.A_line_the_sink_says_shows_in_the_persons_language_between_a_programs_and_reads_in_english_for_an_agent());
        Flow.StepApart<ConsoleSinkTests>("a debugged programs log its console has too shows once and one its debugger alone is given shows", t => t.A_debugged_programs_log_its_console_has_too_shows_once_and_one_its_debugger_alone_is_given_shows());
        Flow.StepApart<ConsoleSinkTests>("a console taking a line at a time draws no ground and costs the same however much it holds", t => t.A_console_taking_a_line_at_a_time_draws_no_ground_and_costs_the_same_however_much_it_holds());
        Flow.StepApart<ConsoleSinkTests>("a console stops with its last line at the bottom and scrolls nowhere while its output fits", t => t.A_console_stops_with_its_last_line_at_the_bottom_and_scrolls_nowhere_while_its_output_fits());
        Flow.StepApart<ConsoleSinkTests>("a console scrolled up stays where it is read and follows its end again once scrolled back or typed into", t => t.A_console_scrolled_up_stays_where_it_is_read_until_scrolled_back_or_typed_into());
        Flow.StepApart<ConsoleSinkTests>("the buffer chosen in Settings is every console's", t => t.The_buffer_chosen_is_every_consoles_made_before_or_after());
    }

    /// <summary>A debugged program's log, given to its console and to its debugger, shows once whichever comes first; an
    /// entry the console never gets shows as the debugger's.</summary>
    private void A_debugged_programs_log_its_console_has_too_shows_once_and_one_its_debugger_alone_is_given_shows()
    {
        OutputView console = new(toolbar: false);
        Avalonia.Controls.Window window = new() { Width = 1000, Height = 300, Content = console };
        window.Show();
        try
        {
            console.Sink.FollowLog();
            console.Sink.ProgramLogged("Shop.Orders: Information: Order 1 taken\n");
            console.Sink.Write("\u001b[32minfo\u001b[39m: Shop.Orders[2]\n      Order 1 taken\n");
            console.Sink.Write("info: Shop.Orders[2]\n      Order 2 taken\n");
            console.Sink.ProgramLogged("Shop.Orders: Information: Order 2 taken\n");
            console.Sink.ProgramLogged("Shop.Stock: Debug: 3 left\n");
            console.Sink.ProgramLogged("no entry of a log's\n");
            Ui.Settle();
            Assert.Equal("info: Shop.Orders[2]\n      Order 1 taken\ninfo: Shop.Orders[2]\n      Order 2 taken\nno entry of a log's\nShop.Stock: Debug: 3 left\n", console.Document.Snapshot.ToString());

            console.Clear();
            console.Sink.Write("info: Shop.Orders[2]\n      Order 3 taken\n");
            console.Clear();
            console.Sink.ProgramLogged("Shop.Orders: Information: Order 3 taken\n");
            Assert.False(console.Sink.HasWritten, "A cleared console says a program wrote to it for a copy it left out, so a Debug window with nothing in it stays");
            console.Sink.ProgramLogged("Shop.Till: Information: Closed\n");
            Assert.True(console.Sink.HasWritten, "An entry held for the console's own is no word of the program's, so the Debug window goes as the program ends and the entry shows where nobody looks");
            Ui.Settle();
            Assert.Equal("Shop.Till: Information: Closed\n", console.Document.Snapshot.ToString());
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>A console scrolled up keeps the line at its top there as more comes, as its oldest lines go too; one with a match
    /// selected at its end stays; scrolled back to its end, or typed into, it follows it again.</summary>
    private void A_console_scrolled_up_stays_where_it_is_read_until_scrolled_back_or_typed_into()
    {
        OutputView console = new(toolbar: false) { Limit = 3072 };
        Avalonia.Controls.Window window = new() { Width = 700, Height = 300, Content = console };
        window.Show();
        try
        {
            Written(1, 300);
            Assert.True(console.Follows, "A console just written to doesn't follow its end");
            Turned(10);
            string read = Top();
            Written(301, 40);
            Assert.True(!console.Follows && Top() == read, $"The console scrolled up to \"{read}\" shows \"{Top()}\" at its top once more came");
            // Its oldest lines go meanwhile, those above what is read.
            int before = console.Document.Snapshot.LineCount;
            Written(341, 60);
            Assert.True(console.Document.Snapshot.LineCount < before + 60, "The console let none of its oldest lines go, so the test shows nothing");
            Assert.Equal(read, Top());

            Turned(-500);
            Assert.True(console.Follows, "Scrolled back to its end, the console doesn't follow it");
            Written(401, 5);
            Assert.True(console.Editor.StandsAtEnd && Last() == "line 405", $"The console scrolled back to its end shows it at {Last()}");

            // A match found on the last lines holds them too.
            int found = console.Document.Snapshot.ToString().IndexOf("line 405", StringComparison.Ordinal);
            console.Editor.Selections = SelectionSet.Single(new Selection(found, found + 8));
            Written(406, 40);
            Assert.False(console.Editor.StandsAtEnd, "A match selected at the console's end went out of sight as more came");

            console.Input = new ConsoleInput(_ => { }, () => { });
            console.Editor.Focus();
            window.KeyTextInput("y");
            Ui.Settle();
            Assert.True(console.Follows && console.Editor.StandsAtEnd, "A key typed into the console left it where it was scrolled to");
        }
        finally
        {
            window.Close();
        }

        void Written(int from, int count)
        {
            console.Append(string.Concat(Enumerable.Range(from, count).Select(i => $"line {i}\n")));
            Ui.Settle();
        }

        void Turned(double by)
        {
            window.MouseWheel(new Avalonia.Point(200, 150), new Avalonia.Vector(0, by));
            Ui.Settle();
        }

        string Top()
        {
            TextSnapshot text = console.Document.Snapshot;
            return text.GetLineText(Enumerable.Range(0, text.LineCount).First(line => console.Editor.PointOf(text.GetLineStart(line)).Y >= 0));
        }

        string Last() => console.Document.Snapshot.GetLineText(console.Document.Snapshot.LineCount - 2);
    }

    /// <summary>The buffer chosen in Settings is put in force for every console, one made before, wherever it stands, and one made
    /// after alike.</summary>
    private void The_buffer_chosen_is_every_consoles_made_before_or_after()
    {
        OutputView before = new();
        MergedLog log = new("find");
        try
        {
            OutputView.UseLimit(64);
            Assert.Equal((64 * 1024, 64 * 1024, 64 * 1024), (before.Limit, log.Console.Limit, new OutputView(toolbar: false).Limit));
        }
        finally
        {
            OutputView.UseLimit(OutputView.DefaultLimitKb);
        }
    }

    /// <summary>Output that fits its console doesn't scroll, however far the wheel turns; longer output stops with its last line
    /// at the bottom, in a view made taller too, and is followed there as more comes (#3564).</summary>
    private void A_console_stops_with_its_last_line_at_the_bottom_and_scrolls_nowhere_while_its_output_fits()
    {
        OutputView console = new();
        Avalonia.Controls.Window window = new() { Width = 700, Height = 300, Content = console };
        window.Show();
        try
        {
            console.Append(string.Concat(Enumerable.Range(1, 5).Select(i => $"line {i}\n")));
            Turned(-50);
            Assert.True(console.Editor.ScrollOffset.Y == 0, $"The wheel scrolled five lines that fit {console.Editor.ScrollOffset.Y} down");

            console.Append(string.Concat(Enumerable.Range(6, 95).Select(i => $"line {i}\n")));
            AtFoot("as its output came");
            Turned(20);
            Assert.True(console.Editor.ScrollOffset.Y < Foot() - console.Editor.LineHeight, "The wheel did not scroll the console up");
            Turned(-500);
            AtFoot("once the wheel turned past its end");
            window.Height = 420;
            AtFoot("once its window was made taller");
        }
        finally
        {
            window.Close();
        }

        void Turned(double by)
        {
            Ui.Settle();
            window.MouseWheel(new Avalonia.Point(200, 150), new Avalonia.Vector(0, by));
            Ui.Settle();
        }

        double Foot() => (console.Editor.RowsShown * console.Editor.LineHeight) - console.Editor.Bounds.Height;

        void AtFoot(string when)
        {
            Ui.Settle();
            Assert.True(Math.Abs(console.Editor.ScrollOffset.Y - Foot()) < 1, $"The console's last line stands {Foot() - console.Editor.ScrollOffset.Y} from the bottom {when}");
        }
    }

    /// <summary>A console taking a program's line at a time, as dotnet watch's reports come, never draws its ground again,
    /// which has the compositor draw every row on screen again where a line adds one, and costs the window's thread what it
    /// does whether it holds a hundred lines or as many as it keeps: past its limit it lets its oldest lines go now and then
    /// rather than at every batch, whose cut at the top moved every row on screen and drew each again.</summary>
    private void A_console_taking_a_line_at_a_time_draws_no_ground_and_costs_the_same_however_much_it_holds()
    {
        OutputView console = new(toolbar: false);
        Avalonia.Controls.Window window = new() { Width = 1000, Height = 300, Content = console };
        window.Show();
        try
        {
            (double Rows, long Bytes) few = Batches(console, 100);
            (double Rows, long Bytes) full = Batches(console, 20_000);
            TestContext.Current.TestOutputHelper?.WriteLine($"A batch of a line: {few.Rows:F1} rows drawn and {few.Bytes / 1024.0:F1} KB on the window's thread holding a hundred lines, "
                + $"{full.Rows:F1} rows and {full.Bytes / 1024.0:F1} KB holding all it keeps");
            Assert.True(full.Rows <= few.Rows + 0.5, $"A batch drew {full.Rows:F1} rows a time in a console at its limit, against {few.Rows:F1} in one of a hundred lines: its every row on screen moved");
            // A cut at every batch cost some 15 KB more a batch; a console at its limit costs about 2 KB more without one.
            Assert.True(full.Bytes - few.Bytes < 6 * 1024,
                $"A batch allocated {full.Bytes / 1024.0:F1} KB on the window's thread in a console at its limit, against {few.Bytes / 1024.0:F1} KB in one of a hundred lines");
        }
        finally
        {
            window.Close();
        }

        // Twenty batches of a line after the console was given so many, a batch first to let it settle: the rows each drew and its bytes.
        static (double Rows, long Bytes) Batches(OutputView console, int lines)
        {
            console.Clear();
            console.Sink.Write(string.Concat(Enumerable.Range(0, lines).Select(line => $"line {line} the program wrote before, as a log's line is\n")));
            console.Sink.Write("settled\n");
            Ui.Settle();
            CodeEditor editor = console.Editor;
            (long rows, long grounds, long bytes) = (editor.RowsDrawn, editor.GroundsDrawn, 0);
            for (int batch = 0; batch < 20; batch++)
            {
                console.Sink.Write($"dotnet watch : File updated: ./logs/app.log {batch}\n");
                long before = GC.GetAllocatedBytesForCurrentThread();
                console.Flush();
                Ui.Settle();
                bytes += GC.GetAllocatedBytesForCurrentThread() - before;
            }
            Assert.True(editor.GroundsDrawn == grounds, $"Twenty batches of a line drew the console's ground {editor.GroundsDrawn - grounds} times, each having the compositor draw every row on screen");
            return ((editor.RowsDrawn - rows) / 20.0, bytes / 20);
        }
    }

    /// <summary>A secret in a program's output is masked wherever its reads or a colour code split it, the colours
    /// around it kept, as one flow, each step in an instance of its own.</summary>
    [AvaloniaFact]
    public void A_secret_in_a_programs_output_is_masked_however_its_reads_or_colours_split_it()
    {
        Flow.StepApart<ConsoleSinkTests>("a secret a colour code splits is masked and the colours around it kept", t => t.A_secret_a_colour_code_splits_is_masked_and_the_colours_around_it_kept());
        Flow.StepApart<ConsoleSinkTests>("a masked stream split anywhere between reads shows what it shows read whole", t => t.A_masked_stream_split_anywhere_between_reads_shows_what_it_shows_read_whole());
    }

    private void A_merged_logs_source_has_its_last_line_shown_where_it_ends_with_no_line_break()
    {
        OutputView console = new(toolbar: false);
        Ui.Await(Waiting.Apart(() => console.Sink.PumpAsync(new StringReader("a\r\nb"), ConsoleStream.Output, prefix: Prefix)), "the source's lines pumped");
        Ui.WaitFor(() => Shown(console) == $"{Prefix}a\n{Prefix}b\n", () => $"the merged log shows [{Shown(console)}], not both lines under the source's name");
    }

    private void A_merged_logs_line_of_ten_megabytes_with_no_break_is_shown_in_pieces_before_its_source_ends()
    {
        OutputView console = new(toolbar: false);
        Unbroken reader = new(10 * 1024 * 1024);
        Task pumped = Waiting.Apart(() => console.Sink.PumpAsync(reader, ConsoleStream.Output, prefix: Prefix));
        try
        {
            Ui.WaitFor(() => reader.AllRead && Shown(console) is { } shown && shown.Contains($"\n{Prefix}{new string('x', 1000)}", StringComparison.Ordinal) && shown.EndsWith('\n'),
                () => $"the merged log shows {Shown(console).Length} characters of the line, its source not yet ended");
            Assert.False(pumped.IsCompleted, "The source ended before its line was shown");
            string[] lines = Shown(console).Split('\n', StringSplitOptions.RemoveEmptyEntries);
            Assert.True(lines.All(l => l.Length <= Prefix.Length + (16 * 1024)), $"A piece of the line holds {lines.Max(l => l.Length)} characters");
        }
        finally
        {
            reader.End();
            Ui.Await(pumped, "the source's end pumped");
        }
    }

    /// <summary>A flood of more than twice what the console keeps, written while it takes no batch, as a program writing
    /// without pause outruns the window: what waits is cut to the newest as it comes, and the console shows the end of
    /// what was written whole and in order, wherever the cuts fell.</summary>
    private void A_flood_past_what_the_console_keeps_shows_the_end_of_it_whole_and_in_order()
    {
        OutputView console = new(toolbar: false) { Limit = 20_000 };
        System.Text.StringBuilder written = new();
        for (int i = 0; i < 1_000; i++)
        {
            string line = $"line {i:D4} {new string((char)('a' + (i % 26)), 60 + (i % 97))}\n";
            written.Append(line);
            console.Sink.Write(line);
        }
        string shown = Shown(console);
        Assert.True(shown.Length is > 10_000 and <= 20_000, $"The console kept {shown.Length:N0} characters of a flood of {written.Length:N0}, keeping 20,000");
        Assert.True(written.ToString().EndsWith(shown, StringComparison.Ordinal), $"The console's text is not the end of what was written: it begins \"{shown[..Math.Min(40, shown.Length)]}\"");
    }

    /// <summary>A program's colours and styles in each form SGR gives them, written across separate writes, are the looks
    /// of its text: the theme's sixteen terminal colours by their tokens, the 256 and 24-bit ones as colours, bold, italic,
    /// underline, inverse and faint, standard error's own colour where it sets none; while a cursor move, a screen's
    /// clearing, a title, a link, a DCS string and the bell show nothing, and an OSC a line break comes into, never ended,
    /// is given up at it, the next line shown.</summary>
    private void A_programs_colours_and_styles_are_its_texts_looks_and_every_other_control_sequence_shows_nothing()
    {
        OutputView console = new(toolbar: false);
        console.Sink.Write("plain \u001b[31mred\u001b[0m \u001b[1;3;4;94mbright\u001b[22;23;24m blue\u001b[39m \u001b[38;5;196mcube\u001b[0m ");
        console.Sink.Write("\u001b[38;2;10;200;30mrgb\u001b[0m \u001b[7minverse\u001b[0m \u001b[2mfaint\u001b[0m\n");
        console.Sink.Write("\u001b[2J\u001b[H\u001b[5Amoved\u001b]0;a title\u0007 titled \u001b]8;;https://example.com\u0007linked\u001b]8;;\u0007 \u001bPqdata\u001b\\done\u0007\n");
        console.Sink.Write("before \u001b]0;never ended\nafter\n");
        console.Sink.Write("\u001b[33myellow\u001b[0m error\n", ConsoleStream.Error);
        string shown = Shown(console);
        Assert.Equal("plain red bright blue cube rgb inverse faint\nmoved titled linked done\nbefore \nafter\nyellow error\n", shown);

        Assert.Null(ConsoleColoursTests.LookAt(console, "plain"));
        Assert.Equal(new TextLook(LookColour.Of(TokenKeys.Terminal_Ansi1), default, LookStyle.None), ConsoleColoursTests.LookAt(console, "red"));
        Assert.Equal(new TextLook(LookColour.Of(TokenKeys.Terminal_Ansi12), default, LookStyle.Bold | LookStyle.Italic | LookStyle.Underline), ConsoleColoursTests.LookAt(console, "bright"));
        Assert.Equal(new TextLook(LookColour.Of(TokenKeys.Terminal_Ansi12), default, LookStyle.None), ConsoleColoursTests.LookAt(console, " blue"));
        Assert.Equal(new TextLook(LookColour.Of(0xFF0000), default, LookStyle.None), ConsoleColoursTests.LookAt(console, "cube"));
        Assert.Equal(new TextLook(LookColour.Of(0x0AC81E), default, LookStyle.None), ConsoleColoursTests.LookAt(console, "rgb"));
        Assert.Equal(new TextLook(LookColour.Of(TokenKeys.Editor_Background), LookColour.Of(TokenKeys.Editor_Text), LookStyle.None), ConsoleColoursTests.LookAt(console, "inverse"));
        Assert.Equal(Passenger.Terminal.TerminalColours.Faint, ConsoleColoursTests.LookAt(console, "faint")!.Value.Opacity);
        Assert.Equal(new TextLook(LookColour.Of(TokenKeys.Terminal_Ansi3), default, LookStyle.None), ConsoleColoursTests.LookAt(console, "yellow"));
        TextSnapshot text = console.Document.Snapshot;
        IReadOnlyList<SyntaxSpan> spans = console.Editor.Highlighter!.GetSpans(text, 0, text.Length);
        Assert.Contains(spans, s => s.Kind == TokenKind.ErrorOutput && text.GetText(s.Start, s.Length) == " error\n");
        Assert.DoesNotContain(spans, s => s.End > shown.IndexOf("moved", StringComparison.Ordinal) && s.Start < shown.IndexOf("yellow", StringComparison.Ordinal));
    }

    /// <summary>What a stream shows masked (a container's command's), read through its colour codes first: a secret a code
    /// splits is masked as one written whole would be, and the colours around it are kept where they were.</summary>
    private void A_secret_a_colour_code_splits_is_masked_and_the_colours_around_it_kept()
    {
        OutputView console = new(toolbar: false);
        Func<string, string> masking = ContainerSecrets.Masking(known: ["s3cr3t-value"]);
        StringReader written = new("\u001b[32mok\u001b[0m key s3cr\u001b[1m3t-value\u001b[0m \u001b[34mafter\u001b[0m\n\u001b[35mmore\u001b[0m DB_PASSWORD=hun\u001b[31mter2\u001b[0m\n");
        Ui.Await(Waiting.Apart(() => console.Sink.PumpAsync(written, ConsoleStream.Output, shown: masking)), "the stream pumped");
        string shown = Shown(console);
        Assert.Equal($"ok key {ContainerSecrets.Masked} after\nmore DB_PASSWORD={ContainerSecrets.Masked}\n", shown);
        Assert.Equal(TokenKeys.Terminal_Ansi2, ConsoleColoursTests.LookAt(console, "ok")?.Fore.Token);
        Assert.Equal(TokenKeys.Terminal_Ansi4, ConsoleColoursTests.LookAt(console, "after")?.Fore.Token);
        Assert.Equal(TokenKeys.Terminal_Ansi5, ConsoleColoursTests.LookAt(console, "more")?.Fore.Token);
        Assert.Null(ConsoleColoursTests.LookAt(console, " key"));
    }

    /// <summary>A masked stream shows the same however its reads split it: colours, a secret, a "\r\n", a line a '\r'
    /// rewrites, a line past the longest a pump holds whole and a last line with no break, cut anywhere between reads.</summary>
    private void A_masked_stream_split_anywhere_between_reads_shows_what_it_shows_read_whole()
    {
        Func<string, string> masking = ContainerSecrets.Masking(known: ["s3cr3t-value"]);
        string text = "\u001b[32mok\u001b[0m key s3cr3t-value\r\nDB_PASSWORD=hunter2 and on\nstep 1 of 2\rstep 2 of 2\n"
            + new string('y', 20_000) + "\n\u001b[34mblue\u001b[0m s3cr3t-value\nlast with no break DB_PASSWORD=hunter2";
        string whole = PumpedMasked(text, [8 * 1024], masking);
        Assert.Contains($"key {ContainerSecrets.Masked}\n", whole, StringComparison.Ordinal);
        Assert.DoesNotContain("hunter2", whole, StringComparison.Ordinal);
        Random random = new(1989);
        for (int round = 0; round < 40; round++)
        {
            int[] pieces = [.. Enumerable.Range(0, 40).Select(_ => random.Next(1, 2_000))];
            string split = PumpedMasked(text, pieces, masking);
            Assert.True(split == whole, $"Read in pieces of {string.Join(", ", pieces)}, the masked stream showed\n{split}\nwhere read whole it showed\n{whole}");
        }
    }

    /// <summary>What a console shows of a masked stream read in pieces of the lengths given, in turn.</summary>
    private static string PumpedMasked(string text, int[] pieces, Func<string, string> masking)
    {
        OutputView console = new(toolbar: false);
        Assert.True(console.Sink.PumpAsync(new Pieces(text, pieces), ConsoleStream.Output, shown: masking).IsCompleted, "A pump of reads given at once waited");
        return Shown(console);
    }

    /// <summary>A merged log's source keeps its colours from line to line as it set them, its name before each line
    /// plain, and another source's lines take none of them.</summary>
    private void A_merged_logs_source_keeps_its_own_colours_its_name_plain()
    {
        OutputView console = new(toolbar: false);
        Ui.Await(Waiting.Apart(() => console.Sink.PumpAsync(new StringReader("\u001b[31mred line\nstill red"), ConsoleStream.Output, prefix: Prefix)), "the first source pumped");
        Ui.Await(Waiting.Apart(() => console.Sink.PumpAsync(new StringReader("db line\n"), ConsoleStream.Output, prefix: "db | ")), "the second source pumped");
        Assert.Equal($"{Prefix}red line\n{Prefix}still red\ndb | db line\n", Shown(console));
        Assert.Equal(TokenKeys.Terminal_Ansi1, ConsoleColoursTests.LookAt(console, "red line")?.Fore.Token);
        Assert.Equal(TokenKeys.Terminal_Ansi1, ConsoleColoursTests.LookAt(console, "still red")?.Fore.Token);
        TextSnapshot text = console.Document.Snapshot;
        IReadOnlyList<SyntaxSpan> spans = console.Editor.Highlighter!.GetSpans(text, 0, text.Length);
        int second = text.ToString().IndexOf($"\n{Prefix}", StringComparison.Ordinal) + 1;
        foreach (int name in (int[])[0, second])
        {
            Assert.DoesNotContain(spans, s => s.Start < name + Prefix.Length && s.End > name);
        }
        Assert.Null(ConsoleColoursTests.LookAt(console, "db | db line"));
    }

    /// <summary>A line one stream begins shows whole though the other stream writes whole lines between its two writes,
    /// those lines before it; a prompt with no line break shows as written once a moment passes with no end to it; and the
    /// IDE's own words come after a line still unended, on a line of their own, each stream's text in its order and its
    /// colour (#2048).</summary>
    private void A_line_the_other_stream_writes_into_shows_whole_after_it_and_a_prompt_with_no_line_break_as_written()
    {
        OutputView console = new(toolbar: false);
        console.Sink.Write("dotnet watch : ", ConsoleStream.Error);
        console.Sink.Write("the program's own line\n");
        console.Sink.Write("Waiting for changes\n", ConsoleStream.Error);
        console.Sink.Write("output begun, ");
        console.Sink.Write("an error between\n", ConsoleStream.Error);
        console.Sink.Write("output ended\nName? ");
        const string Lines = "the program's own line\ndotnet watch : Waiting for changes\nan error between\noutput begun, output ended\n";
        Assert.Equal(Lines, Shown(console));
        Ui.WaitFor(() => Shown(console) == $"{Lines}Name? ", () => $"the prompt to show as written, where the console shows [{Shown(console)}]");

        console.Sink.Write("half a line", ConsoleStream.Error);
        console.Append("\nProcess finished.\n");
        string shown = Shown(console);
        Assert.Equal($"{Lines}Name? half a line\nProcess finished.\n", shown);
        // As a program held by an update between a line's two writes, the update's words said between them.
        console.Sink.Write("A line of ");
        console.Append("Hot Reload: C# changes applied\n");
        console.Sink.Write("two writes\n");
        Assert.True(Shown(console) == $"{shown}A line of \nHot Reload: C# changes applied\ntwo writes\n",
            $"The IDE's words said while a program's line was unfinished joined it, where they begin a line of their own: [{Shown(console)[shown.Length..]}]");
        TextSnapshot text = console.Document.Snapshot;
        string errors = string.Concat(console.Editor.Highlighter!.GetSpans(text, 0, text.Length).Where(s => s.Kind == TokenKind.ErrorOutput).Select(s => text.GetText(s.Start, s.Length)));
        Assert.True(errors == "dotnet watch : Waiting for changes\nan error between\nhalf a line",
            $"Standard error's text drawn in the error colour is [{errors}], not its lines alone, whole");
    }

    private void A_line_the_sink_says_shows_in_the_persons_language_between_a_programs_and_reads_in_english_for_an_agent()
    {
        OutputView console = new(toolbar: false);
        UiLanguage.Put(UiLanguage.Of(UiLanguage.PseudoTag, LanguageSetting.Carried)!);
        try
        {
            console.Sink.Write("a program's line\n");
            console.Sink.Say(ContainerWords.NoBuildChanged);
            console.Sink.Write("its next\n");
            string shown = ContainerWords.NoBuildChanged.Shown;
            Assert.Equal($"a program's line\n{shown}\nits next\n", Shown(console));
            Assert.True(console.ForAgents().ToString() == "a program's line\nNo service's build changed: nothing restarted\nits next\n",
                $"An agent read the line a container run said otherwise than in English: [{console.ForAgents()}]");
        }
        finally
        {
            UiLanguage.Put(UiLanguage.English);
        }
    }

    private static string Shown(OutputView console)
    {
        console.Flush();
        return console.Document.Snapshot.ToString();
    }

    /// <summary>A stream read at once in pieces of the lengths given, in turn (each no longer than the read asks), to its end.</summary>
    private sealed class Pieces(string text, int[] lengths) : TextReader
    {
        private int at;
        private int next;

        public override ValueTask<int> ReadAsync(Memory<char> buffer, CancellationToken cancellationToken = default)
        {
            int read = Math.Min(Math.Min(lengths[next++ % lengths.Length], buffer.Length), text.Length - at);
            text.AsSpan(at, read).CopyTo(buffer.Span);
            at += read;
            return ValueTask.FromResult(read);
        }
    }

    /// <summary>A source writing one line of a length and no break, then holding until <see cref="End"/>.</summary>
    private sealed class Unbroken(int characters) : TextReader
    {
        private readonly TaskCompletionSource ended = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private int left = characters;

        /// <summary>Whether all of it has been read.</summary>
        public bool AllRead => Volatile.Read(ref left) == 0;

        public void End() => ended.TrySetResult();

        public override async ValueTask<int> ReadAsync(Memory<char> buffer, CancellationToken cancellationToken = default)
        {
            if (left == 0)
            {
                await ended.Task.WaitAsync(cancellationToken);
                return 0;
            }
            int read = Math.Min(left, buffer.Length);
            buffer.Span[..read].Fill('x');
            Volatile.Write(ref left, left - read);
            return read;
        }
    }
}
