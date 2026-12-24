using Avalonia.Headless.XUnit;
using Passenger.App;
using Passenger.App.Debugging;
using Passenger.App.LiveTree;
using Passenger.App.Run;
using Passenger.Core;
using Passenger.Text;

namespace Passenger.Tests;

/// <summary>What Passenger makes of a program whose own build turned off, in its runtime configuration, what Passenger comes
/// in by, as one published with AOT: run or debugged it starts as it was built, and what is missed says why; profiled it
/// starts on a copy of that configuration with what the recording needs on.</summary>
public sealed class BuildLimitsTests : IDisposable
{
    private readonly string folder = PathNames.Canonical(TestFolders.Create("limits-"));

    public void Dispose() => TestFolders.Delete(folder);

    [AvaloniaFact]
    public async Task A_program_starts_with_the_limits_its_build_gives_it_and_what_they_keep_out_says_so()
    {
        Flow.Step("an Avalonia app whose build calls no startup hook says so where its live tree would be, and starts as it was built", An_avalonia_app_whose_build_calls_no_startup_hook_says_so_and_starts_as_it_was_built);
        await Flow.StepAsync("an app published with AOT says why its XAML's changes wait for a build", An_app_published_with_AOT_says_why_its_xamls_changes_wait_for_a_build);
        await Flow.StepAsync("a program is profiled on a copy of its configuration and nothing else of its start moves", A_program_is_profiled_on_a_copy_of_its_configuration_and_nothing_else_of_its_start_moves);
    }

    private LaunchPlan Plan => new() { Name = "App", Program = Dotnet.Host(), WorkingDirectory = folder };

    private string Write(string name, string text = "")
    {
        string path = Path.Combine(folder, name);
        File.WriteAllText(path, text);
        return path;
    }

    /// <summary>A build beside its runtime configuration, which turns off each of <paramref name="off"/>.</summary>
    private string Configured(params string[] off)
    {
        string assembly = Write("App.dll");
        Write("Avalonia.Controls.dll");
        File.WriteAllText(RuntimeConfig.FileOf(assembly), "{ \"runtimeOptions\": { \"tfm\": \"net10.0\", \"configProperties\": { "
            + string.Join(", ", off.Select(name => $"\"{name}\": false")) + " } } }");
        return assembly;
    }

    private void An_avalonia_app_whose_build_calls_no_startup_hook_says_so_and_starts_as_it_was_built()
    {
        LaunchPlan plan = Plan with { Arguments = [Configured(RuntimeSwitches.StartupHooks)], Environment = new Dictionary<string, string> { ["OWN"] = "1" } };
        using LiveApp app = LiveApp.For(plan) ?? throw new InvalidOperationException("The app is no Avalonia app to the window, whose Live Visual Tree says nothing of it");
        Assert.True(app.State == LiveAppState.Refused, $"The app is {app.State}, so its Live Visual Tree waits for windows no inspector will tell of");
        Assert.Equal(LaunchWords.BuiltWithoutHooks(without: "other", program: plan.Name).English, app.Problem?.English);
        Assert.Same(plan, app.Plan);
        Assert.Null(UpdateHandlerHook.For(plan));
        Assert.Same(plan.Environment, UpdateHandlerHook.Placing(plan, plan.Environment));
    }

    private async Task An_app_published_with_AOT_says_why_its_xamls_changes_wait_for_a_build()
    {
        LaunchPlan plan = Plan with { Arguments = [Configured(RuntimeSwitches.DynamicCode)] };
        using LiveApp app = LiveApp.For(plan)!;
        string file = Path.Combine(folder, "Main.axaml");
        XamlHotReload xaml = new(app, _ => null, _ => Task.FromResult<Passenger.Xaml.XamlProject?>(null));
        Assert.True(xaml.Written(file, "<Window />"));
        HotReloadOutcome? outcome = await xaml.ApplyAsync(paused: false);
        Assert.Equal((HotReloadResult.Failed, Refusals.XamlMakesNoCode(Words.Verbatim("Main.axaml"), app.Name).English), (outcome!.Result, outcome.Said.English));
        Assert.False(xaml.Changed, "The change is asked for again at each apply, which only a build brings in");
    }

    private async Task A_program_is_profiled_on_a_copy_of_its_configuration_and_nothing_else_of_its_start_moves()
    {
        string built = Configured(RuntimeSwitches.EventSource, RuntimeSwitches.DynamicCode);
        string before = File.ReadAllText(RuntimeConfig.FileOf(built));
        LaunchPlan plan = Plan with { Built = built, Arguments = [built, "--own", "x"], Leading = 1 };
        Assert.Null(await ConfigurationCopy.OfAsync(built, [RuntimeSwitches.StartupHooks]));
        using ConfigurationCopy copy = await ConfigurationCopy.OfAsync(built, [RuntimeSwitches.EventSource]) ?? throw new InvalidOperationException("No copy was made of a configuration that turns event sources off");
        LaunchPlan started = plan.StartedOn(copy) ?? throw new InvalidOperationException("The program was not started on the copy");
        Assert.Equal((true, false), (started.Configured()?.Switch(RuntimeSwitches.EventSource), started.Configured()?.Switch(RuntimeSwitches.DynamicCode)));
        Assert.Equal(["--own", "x"], started.OwnArguments);
        Assert.Equal((plan.Program, plan.WorkingDirectory, before), (started.Program, started.WorkingDirectory, File.ReadAllText(RuntimeConfig.FileOf(built))));
        // What a project's own RunCommand starts, or a start by another word than its assembly, stays as it is.
        Assert.Null((plan with { Program = Write("run.sh") }).StartedOn(copy));
    }
}
