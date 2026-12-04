using System.Globalization;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Passenger.Core;
using Passenger.Editor;

namespace Passenger.App.Settings;

/// <summary>Appearance's explorer of VS Code colour themes from Open VSX: closed until a person opens it, so Open VSX is
/// reached only while it is open or a theme is chosen; opened, it lists the themes category's most downloaded first, by
/// words, by rating, newest or by name on request, one row for each colour theme an extension contributes (icon themes
/// and the like left out), with its extension's name, publisher, downloads and rating. Choosing one fetches its extension's
/// <c>.vsix</c>, reads only its manifest and the theme's files, and keeps them as a theme laid over that base
/// (<see cref="ThemeSource.OpenVsx"/>), shown at once before Apply; one that cannot be read says why and changes
/// nothing.</summary>
public sealed class ThemeExplorer : StackPanel
{
    private const double Gap = Gaps.Normal;
    private static readonly Words[] Orders = [SettingsWords.OrderPopular, SettingsWords.OrderTopRated, SettingsWords.OrderNewest, SettingsWords.OrderName];
    private readonly Func<AppSettings> working;
    private readonly Action<Func<AppSettings, AppSettings>> change;
    private readonly Action chosen;
    private readonly List<ExplorerRow> rows = [];
    private readonly Dictionary<string, byte[]> fetched = new(StringComparer.Ordinal);
    private readonly StackPanel opened = new() { Spacing = Gaps.Small, IsVisible = false };
    private CancellationTokenSource? searching;
    private CancellationTokenSource? choosing;
    private int found;
    private int total;
    private bool filling;

    public ThemeExplorer(Func<AppSettings> working, Action<Func<AppSettings, AppSettings>> change, Action chosen)
    {
        this.working = working;
        this.change = change;
        this.chosen = chosen;
        Spacing = Gaps.Small;
        ShownWords.Set(OrderBox, Avalonia.Automation.AutomationProperties.NameProperty, SettingsWords.VsCodeThemesOrder);
        ShownWords.Set(List, Avalonia.Automation.AutomationProperties.NameProperty, SettingsWords.VsCodeThemesLabel);
        OrderBox.ItemsSource = Orders.Select(o => o.Shown).ToArray();
        OrderBox.SelectedIndex = 0;
        ReusedRows.Use(List, () =>
        {
            TextBlock label = new() { VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
            TextBlock about = MutedText.Of(string.Empty);
            about.Margin = new Avalonia.Thickness(10, 0, 0, 0);
            DockPanel row = new() { Children = { label, about } };
            DockPanel.SetDock(label, Dock.Left);
            return row.Showing<ExplorerRow>(shown =>
            {
                label.Text = shown.Theme.Label;
                ShownWords.Set(about, TextBlock.TextProperty, shown.About);
                // A row too long for the list ends in an ellipsis; its tip says it whole.
                ShownWords.Set(row, ToolTip.TipProperty, SettingsWords.ExplorerRowTip(shown.Theme.Label, shown.About));
            });
        });
        OpenButton.Click += (_, _) => Open();
        SearchBox.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter)
            {
                e.Handled = true;
                IdeErrors.Observe(SearchAsync(more: false));
            }
        };
        OrderBox.SelectionChanged += (_, _) =>
        {
            if (opened.IsVisible)
            {
                IdeErrors.Observe(SearchAsync(more: false));
            }
        };
        MoreButton.Click += (_, _) => IdeErrors.Observe(SearchAsync(more: true));
        List.SelectionChanged += (_, _) =>
        {
            if (!filling && List.SelectedItem is ExplorerRow row)
            {
                IdeErrors.Observe(ChooseAsync(row));
            }
        };
        DetachedFromVisualTree += (_, _) =>
        {
            searching?.Cancel();
            choosing?.Cancel();
        };
        opened.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Spacing = Gap, Children = { SearchBox, OrderBox } });
        opened.Children.Add(new Border { Classes = { StyleClasses.Framed }, Child = List });
        opened.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Spacing = Gaps.Normal, Children = { MoreButton } });
        Children.Add(OpenButton);
        Children.Add(opened);
        Children.Add(Said);
    }

    /// <summary>Opens the explorer, searching Open VSX for its most downloaded colour themes.</summary>
    public Button OpenButton { get; } = new() { [ShownWords.ContentProperty] = SettingsWords.BrowseVsCodeThemes, Name = "BrowseVsCodeThemes" };

    /// <summary>The words searched for: a theme's or extension's name, its publisher, or words it is described by.</summary>
    public TextBox SearchBox { get; } = Passenger.App.SearchBox.Of(SettingsWords.SearchVsCodeThemes, SettingsWords.SearchVsCodeThemesPlaceholder);

    /// <summary>The order the themes are listed in.</summary>
    public ComboBox OrderBox { get; } = new ToolDropDown();

    /// <summary>The colour themes found, one row each.</summary>
    public ListBox List { get; } = new() { Classes = { StyleClasses.Tree }, Height = 240 };

    /// <summary>Lists the next page of what the search found.</summary>
    public Button MoreButton { get; } = new() { [ShownWords.ContentProperty] = SettingsWords.ShowMore, IsVisible = false };

    /// <summary>What the explorer is doing, what it found, or why a search or a theme was refused.</summary>
    public TextBlock Said { get; } = new WrappingWords { HorizontalAlignment = HorizontalAlignment.Left, IsVisible = false };

    /// <summary>Whether it is open, and so reaches Open VSX.</summary>
    public bool IsOpen => opened.IsVisible;

    /// <summary>Each row listed, as its theme's label, then its extension and publisher.</summary>
    public IReadOnlyList<string> Listed => [.. rows.Select(r => $"{r.Theme.Label} ({r.Entry.DisplayName}, {r.Entry.Namespace})")];

    /// <summary>The order searched in.</summary>
    public OpenVsxOrder Order
    {
        get => (OpenVsxOrder)Math.Max(0, OrderBox.SelectedIndex);
        set => OrderBox.SelectedIndex = (int)value;
    }

    /// <summary>The search or choice under way, for a test to wait for.</summary>
    public Task Working { get; private set; } = Task.CompletedTask;

    /// <summary>Lays it under a row of a drop-down and its button, as wide as both: its search box as the drop-down, its
    /// order as the button, its list and words across them.</summary>
    public void Under(Control box, Control button)
    {
        void Fit()
        {
            if (box.Bounds.Width > 0 && button.Bounds.Width > 0)
            {
                SearchBox.Width = box.Bounds.Width;
                OrderBox.Width = button.Bounds.Width;
                MaxWidth = box.Bounds.Width + Gap + button.Bounds.Width;
            }
        }
        box.SizeChanged += (_, _) => Fit();
        button.SizeChanged += (_, _) => Fit();
        Fit();
    }

    /// <summary>Opens it and searches, as its button does.</summary>
    public void Open()
    {
        OpenButton.IsVisible = false;
        opened.IsVisible = true;
        IdeErrors.Observe(SearchAsync(more: false));
    }

    /// <summary>Chooses the row of a theme's label (and extension, where two share it), as a click on it does.</summary>
    public void Choose(string label, string? extension = null) =>
        List.SelectedItem = rows.First(r => r.Theme.Label == label && (extension is null || r.Entry.Id == extension));

    private Task SearchAsync(bool more)
    {
        Task search = SearchOnceAsync(more);
        Working = search;
        return search;
    }

    private async Task SearchOnceAsync(bool more)
    {
        searching?.Cancel();
        CancellationTokenSource cancel = searching = new CancellationTokenSource();
        string words = SearchBox.Text ?? string.Empty;
        OpenVsxOrder order = Order;
        int offset = more ? found : 0;
        Say(SettingsWords.SearchingOpenVsx, problem: false);
        ToolButtons.Grey(MoreButton, Refusals.UnderWay);
        (List<ExplorerRow>? read, OpenVsxPage? page, Words? why) = await BackgroundWork.Run(async () =>
        {
            (OpenVsxPage? listed, Words? unread) = await OpenVsx.SearchAsync(words, order, offset, cancel.Token);
            if (listed is null)
            {
                return ((List<ExplorerRow>?)null, (OpenVsxPage?)null, unread);
            }
            // Each extension's manifest names its colour themes; four asked at once.
            using SemaphoreSlim turns = new(4);
            List<ExplorerRow>[] each = await Task.WhenAll(listed.Extensions.Select(async entry =>
            {
                await turns.WaitAsync(cancel.Token);
                try
                {
                    (VsCodeExtension? extension, _) = await OpenVsx.ManifestAsync(entry, cancel.Token);
                    return extension is null ? [] : extension.Themes.Select(t => new ExplorerRow(entry, t)).ToList();
                }
                finally
                {
                    turns.Release();
                }
            }));
            return ([.. each.SelectMany(r => r)], listed, (Words?)null);
        }, cancel.Token);
        if (cancel.IsCancellationRequested)
        {
            return;
        }
        ToolButtons.Grey(MoreButton, null);
        if (read is null || page is null)
        {
            Say(SettingsWords.OpenVsxUnsearched(why ?? Words.Verbatim(string.Empty)), problem: true);
            return;
        }
        filling = true;
        if (!more)
        {
            rows.Clear();
        }
        rows.AddRange(read);
        List.ItemsSource = rows.ToArray();
        List.SelectedItem = null;
        filling = false;
        found = offset + page.Extensions.Count;
        total = page.Total;
        MoreButton.IsVisible = found < total && page.Extensions.Count > 0;
        Say(rows.Count == 0 ? SettingsWords.OpenVsxNone : SettingsWords.OpenVsxFound(rows.Count, rows.Select(r => r.Entry.Id).Distinct().Count()),
            problem: false);
    }

    private async Task ChooseAsync(ExplorerRow row)
    {
        Task choice = ChooseOnceAsync(row);
        Working = choice;
        await choice;
    }

    private async Task ChooseOnceAsync(ExplorerRow row)
    {
        choosing?.Cancel();
        CancellationTokenSource cancel = choosing = new CancellationTokenSource();
        Say(SettingsWords.FetchingTheme(row.Theme.Label), problem: false);
        string key = $"{row.Entry.Id} {row.Entry.Version}";
        byte[]? had = fetched.GetValueOrDefault(key);
        (string? name, byte[]? vsix, Words? why) = await BackgroundWork.Run(async () =>
        {
            (byte[]? bytes, Words? unread) = had is null ? await OpenVsx.VsixAsync(row.Entry, cancel.Token) : (had, null);
            if (bytes is null)
            {
                return ((string?)null, (byte[]?)null, unread);
            }
            (VsCodeTaken? taken, Words? refused) = VsCodeThemes.FromVsix(bytes, row.Theme.Label);
            if (taken is null)
            {
                return (null, bytes, refused);
            }
            string named = KeptName(row);
            // No version pinned, so Refresh takes Open VSX's newest.
            Words? unkept = KeptThemes.KeepOver(ThemeSource.OpenVsx, false, named, new VsCodeBase(row.Entry.Id, row.Theme.Label, null), taken.Files);
            return (unkept is null ? named : null, bytes, unkept);
        }, cancel.Token);
        if (vsix is not null)
        {
            fetched[key] = vsix;
        }
        if (cancel.IsCancellationRequested)
        {
            return;
        }
        if (name is null)
        {
            Say(SettingsWords.ThemeNotUsed(row.Theme.Label, row.Entry.DisplayName, why ?? Words.Verbatim(string.Empty)), problem: true);
            return;
        }
        Themes.Reload();
        change(s => s with { Look = new SourcedTheme(ThemeSource.OpenVsx.Name, name) });
        chosen();
        Say(SettingsWords.ThemeShown(row.Theme.Label, row.Entry.DisplayName, row.Entry.Version), problem: false);
    }

    /// <summary>The name a theme is kept under, as a theme file holds one (<see cref="ThemeFiles.NameOf"/>): its label, unless
    /// another extension's theme is kept under that, then with its extension's name after it.</summary>
    private static string KeptName(ExplorerRow row)
    {
        string label = ThemeFiles.NameOf(row.Theme.Label);
        byte[]? kept = KeptThemes.Bytes(ThemeSource.OpenVsx, false, label);
        VsCodeBase? held = kept is null ? null : ThemeFiles.ReadTheme(label, kept, new Dictionary<string, ThemeTokenKind>()).Read?.Base;
        return held is null || held.Id == row.Entry.Id ? label : ThemeFiles.NameOf(row.Theme.Label, $" ({row.Entry.DisplayName})");
    }

    private void Say(Words? words, bool problem)
    {
        ShownWords.Set(Said, TextBlock.TextProperty, words);
        Said.IsVisible = words is not null;
        Said.Classes.Set(StyleClasses.Error, problem);
        Said.Classes.Set(StyleClasses.Muted, !problem);
    }

    /// <summary>A colour theme an extension found contributes, and what its row says of it.</summary>
    private sealed record ExplorerRow(OpenVsxEntry Entry, VsCodeContribution Theme)
    {
        public Words About => ((Words?[])
        [
            Theme.Dark ? SettingsWords.ThemeDark : SettingsWords.ThemeLight,
            SettingsWords.ExtensionBy(Entry.DisplayName, Entry.Namespace),
            SettingsWords.Downloads(Count(Entry.Downloads)),
            Entry.Rating is { } rated ? SettingsWords.Rated(rated.ToString("0.0", CultureInfo.InvariantCulture)) : null,
        ]).OfType<Words>().Aggregate(SettingsWords.AboutThen);

        public override string ToString() => Theme.Label;

        private static string Count(long many) => many switch
        {
            >= 1_000_000 => (many / 1_000_000.0).ToString("0.#", CultureInfo.InvariantCulture) + "M",
            >= 1_000 => (many / 1_000.0).ToString("0.#", CultureInfo.InvariantCulture) + "K",
            _ => many.ToString(CultureInfo.InvariantCulture),
        };
    }
}
