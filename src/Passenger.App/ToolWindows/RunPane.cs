using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Passenger.App.Run;
using Passenger.App.Telemetry;
using Passenger.Core;
using Passenger.Editor;

namespace Passenger.App.ToolWindows;

/// <summary>The Run window's Console and Telemetry follow the same program. A run of several parts has a tab above
/// them for each part, saying where it stands. A command with no sources keeps its console alone.</summary>
public sealed class RunPane : DockPanel
{
    private readonly Border tabBar;
    /// <summary>The Console and Telemetry tabs, the latter's key true.</summary>
    private readonly ToolTabs.Strip<bool> tabs = new() { Margin = new Thickness(Gaps.Normal, 0) };
    private RunTelemetry? program;

    /// <summary>The tabs of a run of several parts, a part's console each.</summary>
    private readonly ToolTabs.Strip<PartRun> partTabs = new() { Margin = new Thickness(Gaps.Normal, 0) };
    private readonly Border partBar;
    private readonly Panel consoles;
    private readonly List<PartRun> parts = [];

    public RunPane(OutputView console)
    {
        Console = console;
        tabs.Add(false, ToolWindowWords.ConsoleTab, name: "runConsoleTab");
        tabs.Add(true, RunWindows.TitleOf(RunWindows.TelemetryTab), name: "runTelemetryTab");
        tabs.Choice = false;
        tabs.Chosen += (_, telemetry) => Show(telemetry);
        tabBar = ToolBars.Top(tabs);
        tabBar[DockProperty] = Dock.Top;
        tabBar.IsVisible = false;
        Telemetry.IsVisible = false;
        Telemetry.ActionRequested += OnPartAsked;
        partTabs.Chosen += (_, part) => ShowPart(part);
        partBar = ToolBars.Top(new ScrollViewer { Content = partTabs, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, VerticalScrollBarVisibility = ScrollBarVisibility.Disabled });
        partBar[DockProperty] = Dock.Top;
        // A run left with one part shows no strip, and no empty bar in its place.
        partBar.Bind(IsVisibleProperty, partTabs.GetObservable(IsVisibleProperty));
        Children.Add(partBar);
        Children.Add(tabBar);
        consoles = new Panel { Children = { console, Telemetry } };
        Children.Add(consoles);
    }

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
        }
    }

    /// <summary>Shows a part, keeping the page chosen when possible.</summary>
    public void ShowPart(PartRun part)
    {
        if (!parts.Contains(part))
        {
            return;
        }
        partTabs.Choice = part;
        Follow();
    }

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

    /// <summary>A part's tab's words beside its name: where it stands, its exit code once it has ended.</summary>
    private static Words StateOf(PartRun part) => part.State switch
    {
        PartState.Waiting => ToolWindowWords.PartWaiting,
        PartState.Starting => ToolWindowWords.PartStarting,
        PartState.Running => ToolWindowWords.PartRunning,
        _ => part.ExitCode is { } code ? ToolWindowWords.PartEndedWith(code.ToString(System.Globalization.CultureInfo.InvariantCulture)) : ToolWindowWords.PartEnded,
    };

    public OutputView Console { get; }

    /// <summary>The run's Telemetry, streaming while its tab is shown.</summary>
    public TelemetryPane Telemetry { get; } = new(forRun: true);

    /// <summary>Whether the Telemetry tab is shown, rather than the console.</summary>
    public bool ShowsTelemetry => Telemetry.IsVisible;

    /// <summary>The start that owns the window's own console, even while a part is shown over it.</summary>
    internal RunTelemetry? Program
    {
        get => program;
        set
        {
            if (program != value)
            {
                program?.Dispose();
                program = value;
            }
            Follow();
        }
    }

    public RunDashboard? Dashboard => program?.Dashboard;

    /// <summary>A program started or ended, its dashboard changed, or another part was chosen.</summary>
    public void Follow()
    {
        RunTelemetry? selected = ShownPart is { } part ? part.Telemetry : program;
        tabBar.IsVisible = selected?.Available == true;
        Telemetry.ForProgram(tabBar.IsVisible ? selected : null);
        Show(ShowsTelemetry);
    }

    /// <summary>Shows the Telemetry tab, or the console.</summary>
    public void Show(bool telemetry)
    {
        bool shown = telemetry && tabBar.IsVisible;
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
