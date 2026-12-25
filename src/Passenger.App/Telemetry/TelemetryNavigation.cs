using Avalonia.Controls;
using Avalonia.Input;
using Passenger.App.ToolWindows;
using Passenger.Core;

namespace Passenger.App.Telemetry;

/// <summary>The log, span or metric chosen in a Telemetry pane, and what a person asks of it, the same by its row's menu, its
/// keys and its name's link: its place in the code, every place it may be written at, and its next one captured.</summary>
internal sealed class TelemetryNavigation
{
    /// <summary>What is chosen on the page shown; null for nothing, as when another program is.</summary>
    public TelemetrySignal? Selected { get; private set; }

    /// <summary>Why the next one can't be captured now; null where it can.</summary>
    public Func<Words?> CannotCapture { get; set; } = () => TelemetryWords.DebugToCapture;

    public event EventHandler? SelectionChanged;

    /// <summary>One of the window's actions asked for, by its id, on what is chosen.</summary>
    public event EventHandler<string>? Requested;

    public void Select(TelemetrySignal? signal)
    {
        if (Selected != signal)
        {
            Selected = signal;
            SelectionChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    public void Open() => Requested?.Invoke(this, AppActions.GoToTelemetrySource);

    /// <summary>Has a list of logs or spans answer to the keys and the menu.</summary>
    public void Attach(ListBox list)
    {
        ListKeys.Act(list, new ListActs { Open = Open, Source = Open });
        ListMenus.Attach(list, () => list.SelectedItem is null ? [] : Menu());
    }

    /// <summary>Has a metric's row, whose <paramref name="name"/> is a link, answer as a list's row does.</summary>
    public void Attach(Control row, Button name, TelemetrySignal metric)
    {
        name.GotFocus += (_, _) => Select(metric);
        name.Click += (_, _) => OpenMetric();
        name.KeyDown += (_, e) =>
        {
            if (e.Key == ListKeys.SourceKey && e.KeyModifiers == KeyModifiers.None)
            {
                OpenMetric();
                e.Handled = true;
            }
        };
        ContextMenu menu = new();
        menu.Opening += (_, _) =>
        {
            Select(metric);
            menu.ItemsSource = Menu();
        };
        row.ContextMenu = menu;

        void OpenMetric()
        {
            Select(metric);
            Open();
        }
    }

    private List<Control> Menu() =>
    [
        ListMenus.Source(Open),
        ListMenus.Keyed(TelemetryWords.FindSites, AppActions.FindTelemetrySites, () => Requested?.Invoke(this, AppActions.FindTelemetrySites)),
        new Separator(),
        ListMenus.Keyed(TelemetryWords.CaptureNext, AppActions.CaptureTelemetry, () => Requested?.Invoke(this, AppActions.CaptureTelemetry), CannotCapture()),
    ];
}
