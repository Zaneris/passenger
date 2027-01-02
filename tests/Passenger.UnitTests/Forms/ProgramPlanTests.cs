using Passenger.WindowsForms;

namespace Passenger.UnitTests.Forms;

/// <summary>What a Windows Forms app starts by Windows' names, off Windows (src/Passenger.WindowsForms' ProgramPlan). Nothing is started.</summary>
public sealed class ProgramPlanTests
{
    private const string App = "/app/", Own = "/app/Tool", Host = "/host/passenger-forms", Dotnet = "/usr/bin/dotnet", Opener = "xdg-open", MacOpener = "/usr/bin/open";

    private static readonly HashSet<string> Files = ["/c/notes/a list.txt", "/c/notes/old/letter.txt", "/work/plan.txt", "/c/notes/manual.pdf", "/app/manual.pdf", "/app/helper", "/app/part.dll", "/app/part.runtimeconfig.json", "/app/old.exe", "/app/library.dll", Own];
    private static readonly HashSet<string> Programs = ["/app/helper", Own, "/usr/bin/git", "/usr/bin/timeout", "/sbin/shutdown", "/usr/bin/find", Dotnet];

    private static ProgramPlaces Places(bool isMac = false, params string[] runBy) => new()
    {
        At = path => path.Replace('\\', '/').Replace("C:", "/c", StringComparison.OrdinalIgnoreCase),
        IsFile = Files.Contains,
        IsFolder = path => path is "/c/notes" or "/c/notes/",
        Runs = Programs.Contains,
        OnPath = name => Programs.FirstOrDefault(each => !each.StartsWith(App, StringComparison.Ordinal) && Path.GetFileName(each) == name),
        Own = runBy.Length > 0 ? Host : Own,
        AppFolder = App,
        Current = () => "/work/",
        RunBy = runBy,
        IsMac = isMac,
    };

    private static string Told(ProgramPlan plan) => $"{(plan.ByShell ? "opens" : "starts")} {string.Join(" | ", plan.First.Prepend(plan.Program))}{(plan.KeepsArguments ? " + its own" : string.Empty)}";

    [Fact]
    public void What_an_app_asks_of_Windows_is_done_by_what_does_it_here_and_nothing_else_is_put_in_its_place()
    {
        (string Name, string Arguments, bool ByShell, string Comes)[] asked =
        [
            ("https://example.org/a?b=c&d", "", true, "opens https://example.org/a?b=c&d + its own"),
            ("https://example.org", "", false, "starts https://example.org + its own"),
            ("www.example.org", "", true, "opens http://www.example.org + its own"),
            ("mailto:a@example.org", "", true, "opens mailto:a@example.org + its own"),
            ("ms-settings:display", "", true, "starts ms-settings:display + its own"),
            (@"C:\notes\a list.txt", "", true, "opens /c/notes/a list.txt + its own"),
            (@"C:\notes", "", true, "opens /c/notes + its own"),
            (@"C:\notes\none.txt", "", true, "starts /c/notes/none.txt + its own"),
            ("manual.pdf", "", true, "opens /app/manual.pdf + its own"),
            ("explorer.exe", @"C:\notes", false, $"starts {Opener} | /c/notes"),
            ("explorer", @"/select,""C:\notes\a list.txt""", true, $"starts {Opener} | /c/notes"),
            ("explorer.exe", @"/e, /select, C:\notes\a list.txt", true, $"starts {Opener} | /c/notes"),
            ("EXPLORER.EXE", "https://example.org", true, $"starts {Opener} | https://example.org"),
            ("explorer.exe", @"C:\nowhere", true, "starts /c/nowhere"),
            ("explorer.exe", "", true, "starts explorer.exe + its own"),
            (@"C:\Windows\explorer.exe", @"C:\notes", true, $"starts {Opener} | /c/notes"),
            ("notepad.exe", @"""C:\notes\a list.txt""", true, $"starts {Opener} | /c/notes/a list.txt"),
            ("notepad", @"C:\notes", true, "starts /c/notes"),
            ("notepad", "", true, "starts notepad + its own"),
            ("cmd.exe", "/c dir", false, "starts cmd.exe + its own"),
            ("powershell", "-c x", true, "starts powershell + its own"),
            ("shutdown", "/s /t 0", true, "starts shutdown.exe + its own"),
            ("timeout", "/t 5", false, "starts timeout.exe + its own"),
            ("find.exe", "a b", false, "starts find.exe + its own"),
            ("git.exe", "status", false, "starts /usr/bin/git + its own"),
            ("helper.exe", "x", false, "starts /app/helper + its own"),
            (@"C:\elsewhere\helper.exe", "x", false, "starts /c/elsewhere/helper.exe + its own"),
            ("part.exe", "x", false, $"starts {Dotnet} | /app/part.dll + its own"),
            ("library.exe", "x", false, "starts library.exe + its own"),
            (Own, "again", true, $"starts {Own} + its own"),
        ];
        Cases.All([.. asked.Select(each => ($"{each.Name} {each.Arguments} {(each.ByShell ? "by the shell" : "itself")}", (Action)(() => Assert.Equal(each.Comes, Told(ProgramPlan.Of(each.Name, each.Arguments, each.ByShell, Places()))))))]);
    }

    [Fact]
    public void A_document_is_looked_for_where_the_start_is_to_work_by_the_shell_alone() => Cases.Each<(string Name, string Folder, bool ByShell, string Comes)>(
        [
            ("a list.txt", @"C:\notes\", true, "opens /c/notes/a list.txt + its own"),
            (@"old\letter.txt", @"C:\notes\", true, "opens /c/notes/old/letter.txt + its own"),
            ("manual.pdf", @"C:\notes\", true, "opens /c/notes/manual.pdf + its own"),
            ("plan.txt", "", true, "opens /work/plan.txt + its own"),
            ("plan.txt", @"C:\notes\", true, "starts plan.txt + its own"),
            ("manual.pdf", "", true, "opens /app/manual.pdf + its own"),
            (@"C:\notes\a list.txt", @"C:\elsewhere\", true, "opens /c/notes/a list.txt + its own"),
            ("a list.txt", @"C:\notes\", false, "starts a list.txt + its own"),
            ("git", @"C:\notes\", true, "starts /usr/bin/git + its own"),
        ],
        row => Assert.Equal(row.Comes, Told(ProgramPlan.Of(row.Name, "", row.ByShell, Places(), row.Folder))), row => $"{row.Name} in '{row.Folder}' {(row.ByShell ? "by the shell" : "itself")}");

    [Fact]
    public void On_a_Mac_a_file_is_shown_in_its_folder_and_a_text_opened_in_the_text_editor()
    {
        Assert.Equal($"starts {MacOpener} | -R | /c/notes/a list.txt", Told(ProgramPlan.Of("explorer.exe", @"/select,C:\notes\a list.txt", true, Places(isMac: true))));
        Assert.Equal($"starts {MacOpener} | -t | /c/notes/a list.txt", Told(ProgramPlan.Of("notepad.exe", @"C:\notes\a list.txt", true, Places(isMac: true))));
    }

    [Fact]
    public void An_app_another_program_runs_starts_itself_and_its_others_by_that_one()
    {
        ProgramPlaces places = Places(false, Host, "--windows", "/host/w.dll", "/app/Tool.dll");
        Assert.Equal($"starts {Host} | --windows | /host/w.dll | /app/Tool.dll + its own", Told(ProgramPlan.Of(Host, "again", true, places)));
        Assert.Equal($"starts {Host} | --windows | /host/w.dll | /app/part.dll + its own", Told(ProgramPlan.Of("part.exe", "", true, places)));
    }

    [Fact]
    public void A_command_kept_for_login_names_a_program_that_is_here_or_nothing()
    {
        ProgramPlaces places = Places();
        (string Command, string? Comes)[] kept =
        [
            ($"\"{Own}\" --hidden", $"{Own} | --hidden"), ($"{Own} /tray \"a b\"", $"{Own} | /tray | a b"), (Own, Own), ("helper.exe", "/app/helper"), ("git status", "/usr/bin/git | status"),
            (@"C:\nowhere\tool.exe /s", null), ("cmd /c start x", null), (string.Empty, null), ("\"", null), ("\"C:\\notes\\a list.txt\"", null),
        ];
        Cases.All([.. kept.Select(each => (each.Command, (Action)(() => Assert.Equal(each.Comes, ProgramPlan.OfCommand(each.Command, places) is var (program, arguments) ? string.Join(" | ", arguments.Prepend(program)) : null))))]);
    }

    [Theory]
    [InlineData("a b")]
    [InlineData("")]
    [InlineData(@"ends with \")]
    [InlineData(@"a ""quoted"" \"" word\\")]
    public void An_argument_put_first_is_taken_apart_as_it_was(string argument)
    {
        string quoted = ProgramPlan.Quoted(argument);
        Assert.Equal([argument, "next"], ProgramPlan.Split(quoted + " next"));
    }
}
