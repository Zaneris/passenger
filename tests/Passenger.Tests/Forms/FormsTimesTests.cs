using System.Diagnostics;
using Passenger.Core;
using Passenger.TestTables;

namespace Passenger.Tests.Forms;

/// <summary>A time a Windows Forms app writes in the person's English has a plain space before AM and PM, as on Windows, and one in any other language is .NET's (#4006); what was written with either is read.</summary>
[Collection(Beside.Name)]
public sealed class FormsTimesTests
{
    private const string Plain = "3:04 PM", Narrow = "3:04<202F>PM";

    [Fact]
    public async Task A_time_in_the_persons_english_is_written_as_on_windows()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Windows writes them so itself");
        await Cases.EachAsync<(string Name, string Language, bool IsEnglish)>([("American", "en_US.UTF-8", true), ("Canadian English", "en_CA.UTF-8", true), ("Namibia's Afrikaans, where Windows has the narrow one too", "af_NA.UTF-8", false)], async row =>
        {
            ProcessStartInfo app = FormsAppRun.Command("times");
            FormsAppRun.AtHome(app, PathNames.Canonical(TestFolders.Create("forms-times-")));
            (app.Environment["LANG"], app.Environment["LC_ALL"]) = (row.Language, row.Language);
            ChildResult ended = await ChildProcesses.RunAsync(app, cancel: TestContext.Current.CancellationToken);
            Dictionary<string, string> said = ended.Output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Where(line => line.Contains(" = ", StringComparison.Ordinal)).Select(line => line.Split(" = ", 2)).ToDictionary(parts => parts[0], parts => parts[1]);
            Assert.True(ended.ExitCode == 0 && said.ContainsKey("its own, with a form"), $"{ended.ExitCode}: {ended.Output}{ended.Error}");
            Assert.All(new[] { "short", "long", "thread", "pool" }, what => Assert.True(said[what].Contains("<202F>", StringComparison.Ordinal) != row.IsEnglish, $"{what} is {said[what]}"));
            Assert.All(new[] { "full", "plain" }, what => Assert.Equal("ends as the long one", said[what]));
            Assert.Equal("3<202F>04<202F>pm", said["its own"]);
            Assert.Equal(said["its own"], said["its own, with a form"]);
            Assert.Equal("True True", said["the same as by its name"]);
            if (row.Name == "American")
            {
                Assert.Equal((Plain, Narrow), (said["short"], said["named"]));
                Assert.Equal(("yes", "yes"), (said["reads 0020"], said["reads 202F"]));
            }
        }, row => row.Name);
    }
}
