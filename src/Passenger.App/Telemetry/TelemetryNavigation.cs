using Avalonia.Controls;
using Avalonia.Input;
using Passenger.App.ToolWindows;
using Passenger.Core;

namespace Passenger.App.Telemetry;

/// <summary>Run and Debug route a row's menu, its source link and its keyboard actions to the same selected signal.
/// A selection belongs to one start, even when another start publishes identical names.</summary>
internal sealed class TelemetryNavigation
{
    public TelemetrySignal? Selected { get; private set; }
    public bool HasTraces { get; set; }
    public MetricSample? Sample => HasTraces ? Selected?.Sample : null;
    public event EventHandler? SelectionChanged;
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

    public void Attach(ListBox list)
    {
        ListKeys.Act(list, new ListActs { Open = Open, Source = Open });
        ListMenus.Attach(list, () => list.SelectedItem is null ? [] : Menu());
    }

    public void Attach(Grid row, Button name, TelemetrySignal metric)
    {
        name.GotFocus += (_, _) => Select(metric);
        name.Click += (_, _) =>
        {
            Select(metric);
            Open();
        };
        name.KeyDown += (_, e) =>
        {
            if (e.Key == ListKeys.SourceKey && e.KeyModifiers == KeyModifiers.None)
            {
                Select(metric);
                Open();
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
    }

    private List<Control> Menu()
    {
        List<Control> items =
        [
            ListMenus.Source(() => Ask(AppActions.GoToTelemetrySource)),
            ActionItem(TelemetryWords.FindSites, AppActions.FindTelemetrySites),
            ActionItem(ActionTitles.CallHierarchy, AppActions.TelemetryCallHierarchy),
        ];
        if (Sample is not null)
        {
            items.Add(ActionItem(TelemetryWords.ShowSampleTrace, AppActions.ShowTelemetrySample));
        }
        items.Add(new Separator());
        items.Add(ActionItem(TelemetryWords.CaptureNext, AppActions.CaptureTelemetry));
        return items;

        MenuItem ActionItem(Words title, string action) => ListMenus.Keyed(title, action, () => Ask(action));
        void Ask(string action) => Requested?.Invoke(this, action);
    }
}
