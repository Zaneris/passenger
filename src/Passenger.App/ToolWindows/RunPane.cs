using System.Globalization;
using Avalonia.Controls;
using Passenger.App.Run;
using Passenger.App.Telemetry;
using Passenger.Core;
using Passenger.Editor;

namespace Passenger.App.ToolWindows;

/// <summary>The Run window: its console and, beside it, the Telemetry of the program it shows, their tabs in the window's
/// header (<see cref="Pages"/>); a program with neither metrics nor records to show has its console alone. While a run of
/// several parts is the last started, a tab of each part before them (<see cref="ShowParts"/>), each saying where its part
/// stands, the two pages then the part's shown.</summary>
public sealed class RunPane : DockPanel
{
    /// <summary>The Console and Telemetry tabs, the latter's key true.</summary>
    private readonly ToolTabs.Strip<bool> tabs = new();
    private RunTelemetry? program;

    /// <summary>The tabs of a run of several parts, a part's console each.</summary>
    private readonly ToolTabs.Strip<PartRun> partTabs = new();
    private readonly Panel consoles;
    private readonly List<PartRun> parts = [];

    public RunPane(OutputView console)
    {
        Console = console;
        tabs.Add(false, ToolWindowWords.ConsoleTab, name: "runConsoleTab");
        tabs.Add(true, RunWindows.TitleOf(RunWindows.TelemetryTab), name: "runTelemetryTab");
        tabs.Choice = false;
        tabs.Chosen += (_, telemetry) =>
        {
            Show(telemetry);
            Follow();
        };
        tabs.IsVisible = false;
        Telemetry.IsVisible = false;
        Telemetry.ActionRequested += OnPartAsked;
        partTabs.Chosen += (_, part) => ShowPart(part);
        Pages = new ShrinkingRow { Spacing = Gaps.Wide, Children = { partTabs, tabs } };
        consoles = new Panel { Children = { console, Telemetry } };
        Children.Add(consoles);
    }

    /// <summary>The pages' tabs, for the window's header, where they give way as every header's tabs do.</summary>
    public Control Pages { get; }

    /// <summary>The parts whose consoles it shows, in their order; none while the console shows.</summary>
    public IReadOnlyList<PartRun> Parts => parts;

    /// <summary>The part whose console is shown, or null while the console is.</summary>
    public PartRun? ShownPart => parts.Count > 0 && partTabs.HasChoice ? partTabs.Choice : null;

    /// <summary>Shows a run of several parts' consoles, a tab of each in their order, the first chosen; none puts the console
    /// (and its Telemetry) back.</summary>
    public void ShowParts(IReadOnlyList<PartRun> shown)
    {
        foreach (PartRun part in parts)
        {
            part.StateChanged -= OnStateChanged;
            // A Compose part's console is the window's own, which stays.
            if (part.Console != Console)
            {
                consoles.Children.Remove(part.Console);
                part.Console.ActionRequested -= OnPartAsked;
                part.Console.LinkClicked -= OnPartLinkClicked;
            }
        }
        parts.Clear();
        partTabs.Clear();
        // A shell command or a script alone is all the window shows, as any one program is.
        partTabs.IsVisible = shown is not [{ Beside: not null }];
        foreach (PartRun part in shown)
        {
            parts.Add(part);
            TextBlock state = new() { [ShownWords.TextProperty] = StateOf(part) };
            partTabs.Add(part, ToolTabs.Stated(new TextBlock { Text = part.Name }, state), name: string.Create(CultureInfo.InvariantCulture, $"runPart{part.Place}Tab"));
            part.StateChanged += OnStateChanged;
            if (part.Console != Console)
            {
                part.Console.IsVisible = false;
                part.Console.ActionRequested += OnPartAsked;
                part.Console.LinkClicked += OnPartLinkClicked;
                consoles.Children.Add(part.Console);
            }
        }
        if (parts.Count > 0)
        {
            ShowPart(parts[0]);
        }
        else
        {
            Follow();
            PartShown?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>Shows a part, its Telemetry where that is the page shown and it has one, else its console.</summary>
    public void ShowPart(PartRun part)
    {
        if (!parts.Contains(part))
        {
            return;
        }
        partTabs.Choice = part;
        Follow();
        PartShown?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Another part's tab was shown, or the parts went.</summary>
    public event EventHandler? PartShown;

    /// <summary>One of the window's actions a part's console asked for (its Rerun, its Stop), as the window's console asks
    /// for its own.</summary>
    public event EventHandler<string>? ActionRequested;

    private void OnPartAsked(object? sender, string action) => ActionRequested?.Invoke(this, action);

    /// <summary>A link in a part's console clicked, as one in the window's console is heard by the window itself.</summary>
    public event EventHandler<LinkTarget>? LinkClicked;

    private void OnPartLinkClicked(object? sender, LinkTarget link) => LinkClicked?.Invoke(this, link);

    /// <summary>A part's tab says where it stands now.</summary>
    private void OnStateChanged(object? sender, EventArgs e)
    {
        if (sender is PartRun part && parts.Contains(part) && partTabs[part].Content is ShrinkingRow { Children: [_, TextBlock state] })
        {
            ShownWords.Set(state, TextBlock.TextProperty, StateOf(part));
            if (part == ShownPart)
            {
                Follow();
            }
        }
    }

    /// <summary>A part's tab's words beside its name: where it stands, its exit code once it has ended, or that it never ran.</summary>
    private static Words StateOf(PartRun part) => part.State switch
    {
        PartState.Waiting => ToolWindowWords.PartWaiting,
        PartState.Starting => ToolWindowWords.PartStarting,
        PartState.Running => ToolWindowWords.PartRunning,
        _ => part.ExitCode is { } code ? ToolWindowWords.PartEndedWith(code.ToString(System.Globalization.CultureInfo.InvariantCulture)) : part.HasRun ? ToolWindowWords.PartEnded : ToolWindowWords.PartNotStarted,
    };

    public OutputView Console { get; }

    /// <summary>The run's Telemetry, streaming while its tab is shown.</summary>
    public TelemetryPane Telemetry { get; } = new(forRun: true);

    /// <summary>Whether the Telemetry tab is shown, rather than the console.</summary>
    public bool ShowsTelemetry => Telemetry.IsVisible;

    /// <summary>What the start in the window's own console has to show beside it, a part of a run shown over it or not; null
    /// for nothing.</summary>
    internal RunTelemetry? Program
    {
        get => program;
        set
        {
            program = value;
            Follow();
        }
    }

    /// <summary>The dashboard of the run in the window's own console, where its logs and traces go; null where it has none.</summary>
    public RunDashboard? Dashboard => program?.Dashboard;

    /// <summary>A program started or ended, its dashboard came or went, or another part was chosen: the tabs and the page
    /// follow the program shown.</summary>
    public void Follow()
    {
        RunTelemetry? selected = ShownPart is { IsMain: false } part ? part.Telemetry : program;
        // The last readings of a program that ended stay until the person leaves them.
        tabs.IsVisible = selected?.Available == true || ShowsTelemetry && selected is not null && selected == Telemetry.Program && Telemetry.Metrics?.HasCharts == true;
        Telemetry.Program = tabs.IsVisible ? selected : null;
        Show(ShowsTelemetry);
    }

    /// <summary>Shows the Telemetry tab, or the console.</summary>
    public void Show(bool telemetry)
    {
        bool shown = telemetry && tabs.IsVisible;
        tabs.Choice = shown;
        OutputView selected = ShownPart?.Console ?? Console;
        Console.IsVisible = !shown && selected == Console;
        foreach (PartRun part in parts.Where(p => p.Console != Console))
        {
            part.Console.IsVisible = !shown && part.Console == selected;
        }
        Telemetry.IsVisible = shown;
    }
}
