using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Passenger.App.ToolWindows;
using Passenger.Core;
using Passenger.Editor;

namespace Passenger.App.Godot;

/// <summary>The project's resources a property may take, each with its thumbnail and path, filtered as a name is typed:
/// a click, or Enter, chooses one; Escape leaves it. Shown beside its button (<see cref="IGodotTuner.ShowPopup"/>).</summary>
public sealed class GodotResourcePicker : Border
{
    private readonly ListBox list;
    private readonly TextBox filter;
    private readonly EmptyState empty;
    private readonly string folder;
    private IReadOnlyList<string> all = [];

    public GodotResourcePicker(string folder, IReadOnlyList<string> classes, string? current)
    {
        this.folder = folder;
        Classes.Add(StyleClasses.Popup);
        Width = PopupFrame.Narrow;
        Padding = PopupFrame.Inset;
        filter = SearchBox.InPopup(GodotWording.ChooseResource, classes.Count > 0 ? GodotWording.FilterClasses(string.Join(", ", classes)) : GodotWording.FilterResources);
        list = new ListBox { Classes = { StyleClasses.Tree }, Height = ListRow.Height * 12 };
        ReusedRows.Use(list, Row);
        empty = new EmptyState(GodotWording.LookingForResources);
        TypedText.Hear(filter, Show);
        filter.KeyDown += (_, e) =>
        {
            if (ListKeys.Move(list, e))
            {
                e.Handled = true;
            }
        };
        list.PointerReleased += (_, _) => Choose();
        AddHandler(KeyDownEvent, OnKeyDown, RoutingStrategies.Tunnel);
        Child = new StackPanel
        {
            Spacing = Gaps.Small,
            Children =
            {
                new TextBlock { Classes = { StyleClasses.PaneTitle }, [ShownWords.TextProperty] = GodotWording.ChooseResource },
                filter,
                new Panel { Children = { list, empty } },
            },
        };
        IdeErrors.Observe(FindAsync(classes, current));
        Dispatcher.UIThread.Post(() => filter.Focus(), DispatcherPriority.Loaded);
    }

    /// <summary>The resource chosen (its <c>res://</c> path), or null when the list was left.</summary>
    public event EventHandler<string?>? Chosen;

    /// <summary>The resources listed, as the filter leaves them.</summary>
    public IReadOnlyList<string> Listed => list.ItemsSource as IReadOnlyList<string> ?? [];

    /// <summary>Chooses a resource by its path, as a click on its row does.</summary>
    public void Choose(string path)
    {
        list.SelectedItem = path;
        Choose();
    }

    private async Task FindAsync(IReadOnlyList<string> classes, string? current)
    {
        all = await BackgroundWork.Run(() => GodotResources.Under(folder, classes));
        Show();
        if (current is not null && Listed.Contains(current))
        {
            list.SelectedItem = current;
        }
        else if (Listed.Count > 0)
        {
            list.SelectedIndex = 0;
        }
    }

    private void Show()
    {
        string typed = filter.Text?.Trim() ?? string.Empty;
        list.ItemsSource = typed.Length == 0 ? all : all.Where(p => p.Contains(typed, StringComparison.OrdinalIgnoreCase)).ToList();
        empty.Say(all.Count == 0 ? GodotWording.NoResourceToTake : GodotWording.NoResourceMatches);
        empty.IsVisible = Listed.Count == 0;
    }

    private void Choose()
    {
        if (list.SelectedItem is string chosen)
        {
            Chosen?.Invoke(this, chosen);
        }
    }

    private void OnKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            e.Handled = true;
            Chosen?.Invoke(this, null);
        }
        else if (e.Key == Key.Enter)
        {
            e.Handled = true;
            Choose();
        }
    }

    /// <summary>A resource's row: its thumbnail, its file's name, and its folder muted after it, which narrowed ends in an
    /// ellipsis first, then the name.</summary>
    private Control Row()
    {
        Image thumbnail = new() { Width = 18, Height = 18, Stretch = Stretch.Uniform, Margin = new Thickness(0, 0, Gaps.Small, 0) };
        TextBlock name = new() { VerticalAlignment = VerticalAlignment.Center };
        TextBlock where = ListRow.BesideText();
        ShrinkingRow line = new() { Height = ListRow.Height, Margin = ListRow.Inset, Children = { thumbnail, name, where } };
        return line.Showing<string>(path =>
        {
            name.Text = path.Split('/')[^1];
            string under = path[..(path.Length - name.Text.Length)];
            where.Text = under == Passenger.Workspace.GodotResPaths.Scheme ? string.Empty : under;
            IdeErrors.Observe(ThumbnailAsync(thumbnail, path));
        });
    }

    private async Task ThumbnailAsync(Image image, string path)
    {
        image.Tag = path;
        image.Source = null;
        Avalonia.Media.Imaging.Bitmap? made = Passenger.Workspace.GodotResPaths.FileOf(folder, path) is { } file ? await GodotResources.ThumbnailAsync(file, 36) : null;
        if (Equals(image.Tag, path))
        {
            image.Source = made;
        }
    }
}

/// <summary>What Keep will write, shown before it writes: each value's file and line, the line as it reads now struck
/// through (none for a line added) and as it will read; or, where an engine's editor writes it, its place and the value as
/// it was and will be, with how the editor writes them. Keep (or Enter) writes them, Cancel or Escape leaves them.</summary>
public sealed class GodotKeepPreview : Border
{
    public GodotKeepPreview(Words title, IReadOnlyList<GodotKept> kept, IReadOnlyList<Words> refused)
        : this(title, [.. kept.Select(one => (Written(one), one.Before, one.After))], refused, null)
    {
    }

    /// <summary>Values each at a place (<paramref name="kept"/>), as they were and will be, <paramref name="how"/> under them.</summary>
    public GodotKeepPreview(Words title, IReadOnlyList<(Words At, string? Before, string After)> kept, IReadOnlyList<Words> refused, Words? how)
    {
        Classes.Add(StyleClasses.Popup);
        Width = PopupFrame.Medium;
        Padding = PopupFrame.Inset;
        StackPanel page = new() { Spacing = Gaps.Normal };
        page.Children.Add(new TextBlock { Classes = { StyleClasses.PaneTitle }, [ShownWords.TextProperty] = title });
        foreach ((Words at, string? before, string after) in kept)
        {
            StackPanel block = new() { Spacing = Gaps.Hair };
            block.Children.Add(new TextBlock { Classes = { StyleClasses.Muted, StyleClasses.Caption }, [ShownWords.TextProperty] = at });
            if (before is not null)
            {
                block.Children.Add(Line("− ", before, struck: true));
            }
            block.Children.Add(Line("+ ", after, struck: false));
            page.Children.Add(block);
        }
        foreach (Words why in refused)
        {
            page.Children.Add(new WrappingWords { Classes = { StyleClasses.Muted, StyleClasses.Caption }, [ShownWords.TextProperty] = why });
        }
        if (how is not null && kept.Count > 0)
        {
            page.Children.Add(new WrappingWords { Classes = { StyleClasses.Muted, StyleClasses.Caption }, [ShownWords.TextProperty] = how });
        }
        KeepButton = new Button { [ShownWords.ContentProperty] = GodotWording.Keep, Classes = { StyleClasses.Primary }, IsEnabled = kept.Count > 0 };
        KeepButton.Click += (_, _) => Done?.Invoke(this, true);
        StackPanel answers = DialogFooter.Popup(KeepButton, () => Done?.Invoke(this, false));
        answers.HorizontalAlignment = HorizontalAlignment.Right;
        page.Children.Add(answers);
        Child = page;
        AddHandler(KeyDownEvent, (_, e) =>
        {
            if (e.Key == Key.Escape)
            {
                e.Handled = true;
                Done?.Invoke(this, false);
            }
            else if (e.Key == Key.Enter && kept.Count > 0)
            {
                e.Handled = true;
                Done?.Invoke(this, true);
            }
        }, RoutingStrategies.Tunnel);
        Dispatcher.UIThread.Post(() => KeepButton.Focus(), DispatcherPriority.Loaded);
    }

    /// <summary>A text value's file and line, as its heading says it, a line added said so.</summary>
    private static Words Written(GodotKept one)
    {
        string at = string.Create(CultureInfo.InvariantCulture, $"{Path.GetFileName(one.File)}:{one.Line + 1}");
        return one.Before is null ? GodotWording.LineAdded(at) : Words.Verbatim(at);
    }

    /// <summary>Keep (true) or Cancel (false) pressed.</summary>
    public event EventHandler<bool>? Done;

    public Button KeepButton { get; }

    /// <summary>The lines shown, as they read, for a test to read.</summary>
    public IReadOnlyList<string> Lines => [.. ((StackPanel)Child!).Children.OfType<StackPanel>().SelectMany(b => b.Children.OfType<TextBlock>()).Select(t => t.Text ?? string.Empty)];

    private static TextBlock Line(string sign, string text, bool struck)
    {
        TextBlock line = new TextBlock { Classes = { StyleClasses.Code }, Text = sign + text.Trim(), TextTrimming = TextTrimming.CharacterEllipsis };
        if (struck)
        {
            line.TextDecorations = TextDecorations.Strikethrough;
            line.Classes.Add(StyleClasses.Muted);
        }
        return line;
    }
}

/// <summary>The values a game changed from the properties pane and did not keep, listed as it ends so none is lost unasked:
/// each with what it was and is, and Keep; Keep All and Discard for the lot.</summary>
public sealed class GodotUnkeptPanel : DockPanel
{
    private readonly ListBox list;
    private readonly TextBlock said;

    public GodotUnkeptPanel(string game, GodotTuning of, Action<GodotTuned, Control> keep, Action<Control> keepAll, Action discard)
    {
        said = new WrappingWords { Classes = { StyleClasses.Caption }, Margin = new Thickness(Gaps.Wide, Gaps.Normal, Gaps.Wide, Gaps.Tight) };
        SetDock(said, Dock.Top);
        list = new ListBox { Classes = { StyleClasses.Tree } };
        ReusedRows.Use(list, () => Row(keep));
        Button all = new() { [ShownWords.ContentProperty] = GodotWording.KeepAllLink, Classes = { StyleClasses.Primary } };
        all.Click += (_, _) => keepAll(all);
        Button drop = new() { [ShownWords.ContentProperty] = GodotWording.Discard };
        drop[ShownWords.TipProperty] = GodotWording.DiscardTip;
        drop.Click += (_, _) => discard();
        StackPanel answers = DialogFooter.Listed(drop, all);
        answers.Margin = new Thickness(Gaps.Wide, Gaps.Small);
        answers.HorizontalAlignment = HorizontalAlignment.Right;
        SetDock(answers, Dock.Bottom);
        Children.Add(said);
        Children.Add(answers);
        Children.Add(list);
        Game = game;
        Of = of;
        KeepAllButton = all;
    }

    public string Game { get; }

    /// <summary>The values of the game it lists.</summary>
    public GodotTuning Of { get; }

    public Button KeepAllButton { get; }

    /// <summary>The values listed.</summary>
    public IReadOnlyList<GodotTuned> Values => list.ItemsSource as IReadOnlyList<GodotTuned> ?? [];

    public string Said => said.Text ?? string.Empty;

    /// <summary>Lists its game's values, saying which other games' values come once these are kept or discarded.</summary>
    public void Show(IReadOnlyList<GodotTuned> values, IReadOnlyList<string> waiting)
    {
        ShownWords.Set(said, TextBlock.TextProperty, waiting.Count == 0 ? GodotWording.EndedUnkept(Game, values.Count)
            : GodotWording.EndedUnkeptNext(Game, values.Count, Plural.Listed([.. waiting.Select(w => GodotWording.Possessive(w))])));
        list.ItemsSource = values;
    }

    private static Control Row(Action<GodotTuned, Control> keep)
    {
        TextBlock name = new() { VerticalAlignment = VerticalAlignment.Center };
        TextBlock values = new TextBlock { Classes = { StyleClasses.Muted, StyleClasses.Code }, Margin = new Thickness(Gaps.Normal, 0), VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
        Button link = new() { Classes = { StyleClasses.Link, StyleClasses.Caption }, [ShownWords.ContentProperty] = GodotWording.KeepLink, VerticalAlignment = VerticalAlignment.Center };
        DockPanel.SetDock(link, Dock.Right);
        DockPanel.SetDock(name, Dock.Left);
        DockPanel line = new() { Height = ListRow.Height, Margin = ListRow.Inset, Children = { link, name, values } };
        link.Click += (_, _) =>
        {
            if (line.DataContext is GodotTuned tuned)
            {
                keep(tuned, link);
            }
        };
        return line.Showing<GodotTuned>(tuned =>
        {
            name.Text = $"{tuned.NodeName}.{tuned.Label}";
            values.Text = $"{GodotValueCell.Written(tuned.Original)} → {GodotValueCell.Written(tuned.Value)}";
            ShownWords.Set(name, ToolTip.TipProperty, Words.Verbatim(tuned.Place.Path));
        });
    }
}
