using System.Diagnostics;
using Passenger.Core;
using Passenger.TestTables;

namespace Passenger.Tests.Forms;

/// <summary>What a Windows Forms app (tests/FormsApp) starts by Windows' names where there is no Windows. Nothing of the person's opens: what would open it is
/// a stand-in, and where the system's own can't be stood in for, it isn't asked.</summary>
[Collection(Beside.Name)]
public sealed class FormsStartsTests
{
    [Fact]
    public async Task An_app_starts_itself_again_and_hears_by_name_what_isnt_there()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Windows starts its own programs");
        string[] said = await RunAsync("alone");
        Assert.Equal(["started again", "again ended with 0", "cmd.exe refused as 2, by its name", "find refused as 2, by its name", "powershell refused as 2, by its name", @"C:\Windows\regedit.exe refused as 2, by its name"], said);
    }

    [Fact]
    public async Task Folders_files_and_pages_open_with_what_opens_them_on_the_system()
    {
        Assert.SkipUnless(OperatingSystem.IsLinux(), "A Mac's own opener can't be stood in for, and opens on the person's screen");
        string opened = Path.Combine(TestFolders.Create("forms-opened-"), "opened.txt"), folder = TestFolders.Create("forms-openers-");
        StandInProgram.Write(Path.Combine(folder, "xdg-open"), $"#!/bin/sh\n{TestFolders.RecordsSh(opened)}\n");
        string[] said = await RunAsync("opens", folder);
        string[] asked = await File.ReadAllLinesAsync(opened, TestContext.Current.CancellationToken);
        string letters = asked[0];
        Assert.EndsWith("/Drive C/Letters", letters, StringComparison.Ordinal);
        Assert.Equal([letters, letters, letters + "/a list.txt", letters + "/a list.txt", "https://example.org/a?b=c&d"], asked);
        // The app's own description of the start says what the app wrote there.
        Assert.Equal(@"asked for explorer.exe /select,""C:\Letters\a list.txt""", said[^1]);
    }

    /// <summary>As an app's build has them, by the step of Passenger.WindowsForms.Build: .NET finds them by such names on Windows alone.</summary>
    [Fact]
    public async Task Functions_of_Windows_an_app_calls_by_hand_are_found_and_take_its_letters()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Windows has its functions itself");
        Assert.Equal(["8 letters: Grüße 你好", "named Größe, found True", "named Ärger, style True", "no window 0 as 1400, a message True as 0", "compared True 0", "of a class True, themed 0", "screen True True True",
            "a key 0 Grüße of 5", "a value 0 Größe of 5, in bytes Grüße of 6", "a file Grüße.zzz"], await AskAsync(null, "hand"));
    }

    private static Task<string[]> RunAsync(string word, string? openers = null) => AskAsync(openers, "starts", word);

    private static async Task<string[]> AskAsync(string? openers, params string[] words)
    {
        ProcessStartInfo start = FormsAppRun.Command(words);
        FormsAppRun.AtHome(start, PathNames.Canonical(TestFolders.Create("forms-starts-")));
        if (openers is not null)
        {
            start.Environment["PATH"] = $"{openers}:{start.Environment["PATH"]}";
        }
        ChildResult ended = await ChildProcesses.RunAsync(start, cancel: TestContext.Current.CancellationToken);
        Assert.True(ended.ExitCode == 0, $"the app ended with {ended.ExitCode}: {ended.Output}{ended.Error}");
        return ended.Output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
    }
}
