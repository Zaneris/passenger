using System.Text;
using Passenger.Terminal;

namespace Passenger.UnitTests.Terminal;

/// <summary>The terminal's screen reading a control sequence's parameters: it keeps a sequence's first 32 and drops the
/// rest, so a binary file written out, millions of separators after an escape, grows nothing the screen keeps; and its
/// lines read as a program wrote them, wrapped rows joined, a clear's rows told apart from those written before.</summary>
public class TerminalScreenTests
{
    [Fact]
    public void A_screens_lines_read_as_written_and_a_clear_is_told_by_its_top() => Cases.All(
        ("A line wider than the screen reads whole with the space a wrap fell on", A_line_wider_than_the_screen_reads_whole_with_the_space_a_wrap_fell_on),
        ("A clear of the main screen is counted with its top and an alternate screens is not", A_clear_of_the_main_screen_is_counted_with_its_top_and_an_alternate_screens_is_not));

    private void A_line_wider_than_the_screen_reads_whole_with_the_space_a_wrap_fell_on()
    {
        TerminalScreen screen = new(10, 4);
        screen.Feed("abcdefghi jklm\r\nnext\r\n");
        Assert.True(screen.Lines[0].Wrapped && screen.Lines[0].Text() == "abcdefghi", $"The wrap did not fall on the space: '{screen.Lines[0].Text()}'");
        List<string> read = screen.TextOf(screen.ScreenTop, screen.ScreenTop + 2);
        Assert.True(read.SequenceEqual(["abcdefghi jklm", "next"]),
            $"A line wrapped where a space fell at the row's end read as [{string.Join(" | ", read)}]: a copy or an agent gets its words joined or cut");
    }

    private void A_clear_of_the_main_screen_is_counted_with_its_top_and_an_alternate_screens_is_not()
    {
        TerminalScreen screen = new(20, 4);
        screen.Feed("1\r\n2\r\n3\r\n4\r\n5\r\n");
        long top = screen.ScreenTop;
        screen.Feed("\e[H\e[2Jcleared\r\n");
        Assert.True(screen.Erasures == 1 && screen.ErasedTop == top && screen.ScreenTop + screen.CursorRow == top + 1,
            $"A clear was counted {screen.Erasures} times at {screen.ErasedTop}, the screen's top {top}, its cursor at {screen.ScreenTop + screen.CursorRow}");
        screen.Feed("\e[?1049h\e[2Jfull screen\e[?1049l");
        Assert.True(screen.Erasures == 1, $"A full-screen program's clear of its own screen was counted as the shell's: {screen.Erasures}");
    }

    [Fact]
    public void A_folder_the_shell_says_is_this_machines_only_where_its_host_is_this_machine() => Cases.All(
        ("Another machines folder gives none until this machines shell says where it is", Another_machines_folder_gives_none_until_this_machines_shell_says_where_it_is),
        ("No host localhost and this machines name are this machine in any case with or without its domain", No_host_localhost_and_this_machines_name_are_this_machine_in_any_case_with_or_without_its_domain),
        ("This machines own prompt ends another machines folder and no other prompt does", This_machines_own_prompt_ends_another_machines_folder_and_no_other_prompt_does));

    private void Another_machines_folder_gives_none_until_this_machines_shell_says_where_it_is()
    {
        TerminalScreen screen = new(40, 5);
        screen.Feed("\e]7;file://localhost/tmp/shop\a");
        Assert.True(screen.WorkingDirectory is not null && !screen.IsElsewhere, $"This machine's folder was taken as '{screen.WorkingDirectory}', elsewhere {screen.IsElsewhere}");
        screen.Feed("\e]7;file://far-server.example.com/home/me/shop\a");
        Assert.True(screen.WorkingDirectory is null && screen.IsElsewhere,
            $"After ssh the server's folder was taken as this machine's '{screen.WorkingDirectory}': a path it prints could open a file here");
        screen.Feed("\e]7;file:///tmp/shop\a");
        Assert.True(screen.WorkingDirectory is not null && !screen.IsElsewhere, $"Back on this machine its folder was '{screen.WorkingDirectory}', elsewhere {screen.IsElsewhere}");
    }

    private void This_machines_own_prompt_ends_another_machines_folder_and_no_other_prompt_does()
    {
        string own = ShellMarks.NewOwn();
        TerminalScreen screen = new(40, 5) { OwnMark = own };
        screen.Feed("\e]7;file://localhost/tmp/shop\a\e]7;file://far-server.example.com/home/me/shop\a");
        foreach (string other in (string[])["\e]133;A\a", "\e]133;A;aid=4242\a", $"\e]133;A;{own}\a", $"\e]133;A;aid={own}0\a"])
        {
            screen.Feed("\r\n" + other);
            Assert.True(screen.IsElsewhere && screen.WorkingDirectory is null && !screen.AtOwnPrompt,
                $"A prompt marked {other[2..^1]} by a shell on another machine was taken for this machine's, so a path printed there could open a file here");
        }
        screen.Feed($"\r\n\e]133;A;cl=m;aid={own}\a");
        Assert.True(!screen.IsElsewhere && screen.WorkingDirectory == "/tmp/shop" && screen.AtOwnPrompt,
            $"Back at this machine's prompt, its own mark on it, the folder was '{screen.WorkingDirectory}', elsewhere {screen.IsElsewhere}: relative paths stay no links");
        screen.Feed("\e]133;A;click_events=1\a\e]133;B\a");
        Assert.True(screen.AtOwnPrompt, "A mark of the shell's own after Passenger's on the same prompt, as fish writes one, left the prompt no longer this machine's");
        screen.Entered();
        Assert.False(screen.AtOwnPrompt, "A line entered at this machine's prompt left it taken as waiting there, so ssh run from it would go unasked");
        screen.Feed("\e]7;file://far-server.example.com/home/me/shop\a");
        Assert.True(screen.IsElsewhere, "Another machine's folder said again as before was passed over once this machine's prompt had ended it");
        screen.BackInFront();
        Assert.True(!screen.IsElsewhere && screen.WorkingDirectory == "/tmp/shop",
            $"This machine's shell back in front by the system's word, the folder was '{screen.WorkingDirectory}', elsewhere {screen.IsElsewhere}: a shell marking no prompt keeps relative paths no links");
        screen.Feed("\e]7;file://far-server.example.com/home/me/shop\a");
        Assert.True(screen.IsElsewhere, "Another machine's folder said again as before was passed over once the system's word had ended it");
        int prompts = 0;
        screen.Prompted += () => prompts++;
        screen.Feed($"\r\n\e]133;A;aid=4242;cwd=/far\a\r\n\e]133;A;aid={own};cwd=/tmp/a;b\a");
        Assert.True(prompts == 1 && screen.WorkingDirectory == "/tmp/a;b", $"The folder said with this machine's own prompt, and not with another's, is '{screen.WorkingDirectory}' after {prompts} prompts");
        screen.Feed("\e]133;C;cmdline=npm run dev; ls\a");
        Assert.Equal("npm run dev; ls", screen.Command?.Line);
        // A terminal made wider or narrower at a prompt forgets the prompt's line, never whose shell runs what is typed next.
        foreach ((string ran, string by) in (ReadOnlySpan<(string, string)>)[("\e]133;C;cmdline=vim\a", "marked as run"), (string.Empty, "entered")])
        {
            screen.Feed($"\r\n\e]133;A;aid={own}\a");
            screen.Resize(screen.Columns + 5, 5);
            if (ran.Length > 0)
            {
                screen.Feed(ran);
            }
            else
            {
                screen.Entered();
            }
            Assert.True(screen.Command is { Own: true }, $"A command {by} after the terminal was resized at this machine's prompt is no longer its shell's, so its tab is not named after it");
        }
        TerminalScreen unmarked = new(40, 5);
        unmarked.Feed("\e]7;file://far-server.example.com/home/me/shop\a\e]133;A;aid=\a");
        Assert.True(unmarked.IsElsewhere, "A prompt marked with an empty mark ended another machine's folder in a terminal whose shell was given no mark");
    }

    private void No_host_localhost_and_this_machines_name_are_this_machine_in_any_case_with_or_without_its_domain()
    {
        string machine = Environment.MachineName;
        foreach (string host in (string[])["", "LocalHost", machine.ToUpperInvariant(), machine.ToLowerInvariant(), machine + ".example.com"])
        {
            Assert.True(TerminalScreen.IsThisMachine(host), $"'{host}' was taken for another machine, so this machine's shell gives no folder");
        }
        Assert.False(TerminalScreen.IsThisMachine("far-server-" + machine), "Another machine's host was taken for this one");
    }

    [Fact]
    public void A_sequences_parameters_are_capped_at_32_and_a_million_leave_nothing_held() => Cases.All(
        ("A sequence keeps its first 32 parameters and drops the rest", A_sequence_keeps_its_first_32_parameters_and_drops_the_rest),
        ("A sequence of a million parameters is capped and leaves nothing held", A_sequence_of_a_million_parameters_is_capped_and_leaves_nothing_held));

    private void A_sequence_keeps_its_first_32_parameters_and_drops_the_rest()
    {
        TerminalScreen screen = new(80, 24);
        screen.Feed($"\e[{Repeated("0;", 31)}4mA\e[m\e[{Repeated("0;", 32)}4mB\e[m");
        Assert.True(Flags(screen, 0, 0) == CellFlags.Underline, $"A sequence's 32nd parameter was dropped: A is drawn {Flags(screen, 0, 0)}");
        Assert.True(Flags(screen, 0, 1) == CellFlags.None, $"A sequence's 33rd parameter was taken: B is drawn {Flags(screen, 0, 1)}");
    }

    private void A_sequence_of_a_million_parameters_is_capped_and_leaves_nothing_held()
    {
        TerminalScreen screen = new(80, 24);
        // Bold a million times, then underline past the cap.
        byte[] million = Encoding.ASCII.GetBytes($"\e[1{Repeated(";1", 999_999)};4mx\e[m\r\n");
        screen.Feed("\e[1;1;4mw\e[m\r\n"u8);
        long before = GC.GetAllocatedBytesForCurrentThread();
        screen.Feed(million);
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.True(allocated == 0,
            $"Reading a sequence of a million parameters allocated {allocated:N0} bytes: a binary file written to the terminal grows what its tab holds");
        Assert.True(screen.Lines[1].Text() == "x" && Flags(screen, 1, 0) == CellFlags.Bold,
            $"The million parameters' first were not kept and the rest dropped: '{screen.Lines[1].Text()}' is drawn {Flags(screen, 1, 0)}");

        screen.Feed("\e[0;4my"u8);
        Assert.True(Flags(screen, 2, 0) == CellFlags.Underline, $"The sequence after the million was not read whole: y is drawn {Flags(screen, 2, 0)}");
    }

    private static CellFlags Flags(TerminalScreen screen, int row, int column) => screen.Lines[row].Cells[column].Style.Flags;

    private static string Repeated(string text, int times) => string.Concat(Enumerable.Repeat(text, times));
}
