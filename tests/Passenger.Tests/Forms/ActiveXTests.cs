using System.Diagnostics;
using Passenger.Core;
using Passenger.TestTables;
using Passenger.Tests.Debugging.Helpers;

namespace Passenger.Tests.Forms;

/// <summary>An app whose form holds an ActiveX control, which no system but Windows has: its form opens with a stand-in in the control's place, its other controls work, it closes and ends with its own exit code; and
/// an app that is ready to catch that the control isn't there catches it, as on Windows (#4343).</summary>
public sealed class ActiveXTests
{
    private const string Missing = "{6bf52a52-394a-11d3-b153-00c04f79faa6}", Browser = "{8856f961-340a-11d0-a96b-00c04fd705a2}", Caught = "caught by the app", StandsIn = "AxPlayer";

    [Fact]
    public async Task A_form_with_an_activex_control_opens_closes_and_ends_its_app_with_the_control_there_or_not()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Windows has ActiveX controls, and answers for itself");
        await Cases.EachAsync<(string Name, string Which, string How, bool Catches)>([
            ("one that isn't there, from the start", Missing, "start", false), ("one that isn't there, later", Missing, "later", false), ("one that isn't there, where the form catches it", Missing, "start catches", true),
            ("one that isn't there, later, where the form catches it", Missing, "later catches", true), ("one that isn't there, where Main catches whatever there is", Missing, "main", false),
            ("the web browser's, from the start", Browser, "start", false), ("the web browser's, later", Browser, "later", false),
        ], async row =>
        {
            ProcessStartInfo app = FormsAppRun.Command("activex", row.Which, row.How);
            FormsAppRun.AtHome(app, PathNames.Canonical(TestFolders.Create("activex-")));
            ChildResult ended = await ChildProcesses.RunAsync(app, limit: TimeSpan.FromMinutes(1) * TestRun.TimeScale, cancel: TestContext.Current.CancellationToken);
            string[] said = [.. ended.Output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)];
            string all = $"{ended.ExitCode}: {ended.Output}{ended.Error}";
            Assert.True(ended.ExitCode == 0 && said is [.., "closed", "disposed", "ends by itself"], $"the form doesn't close, or the app doesn't end by itself: {all}");
            Assert.True(said.Contains("shown") && said.Contains("pressed") && said.Any(line => line.StartsWith("typed beside", StringComparison.Ordinal)), $"the form doesn't show, or its other controls don't work: {all}");
            Assert.True(said.Contains(Caught) == row.Catches, $"an app ready to catch that the control isn't there {(row.Catches ? "never hears of it" : "hears of it where it isn't")}: {all}");
            Assert.True(said.Contains("asked, it isn't there"), $"an app that asks for a control by its name isn't told that there is none: {all}");
            if (row.Which == Missing && !row.Catches)
            {
                Assert.True(said.Any(line => line.StartsWith("typed beside one that reads", StringComparison.Ordinal) && line.Contains(StandsIn, StringComparison.Ordinal)), $"what stands in the control's place doesn't say what it is: {all}");
                Assert.True(ended.Error.Split('\n').Count(line => line.Contains(StandsIn, StringComparison.Ordinal) && line.Contains(Missing, StringComparison.OrdinalIgnoreCase)) == 1, $"the app's author isn't told once of the control: {all}");
            }
            Assert.True(row.Catches || (said.Contains("moved to 20,100 120x60") && said.Contains("stands on a panel")), $"what stands in the control's place isn't moved, resized or given another parent as a control is: {all}");
            Assert.True(row.Catches || said.Contains("a call of it is refused"), $"a call of a control that isn't there is answered: {all}");
        }, row => row.Name);
    }
}
