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

/// <summary>What a property may take, each with its name and place, filtered as a name is typed: a Godot game's resources of
/// the project, each with its thumbnail, or a Unity Editor Play mode's GameObjects, components and assets of a reference's
/// type (<see cref="Unity.UnityPlayMode.ReferencesAsync"/>). A click, or Enter, chooses one; Escape leaves it. Shown beside its
/// button (<see cref="IGodotTuner.ShowPopup"/>); each is known by a key the one who made it reads.</summary>
public sealed class GodotResourcePicker : Border
{
    private readonly ListBox list;
    private readonly TextBox filter;
    private readonly EmptyState empty;
    private readonly Func<string, (Words Name, string Where)> describe;
    private readonly Func<string, Task<Avalonia.Media.Imaging.Bitmap?>>? thumbnail;
    private readonly (Words None, Words NoneMatches) emptyWords;
    private IReadOnlyList<string> all = [];

    /// <summary>The project's resources of <paramref name="classes"/>, by their <c>res://</c> paths.</summary>
    public GodotResourcePicker(string folder, IReadOnlyList<string> classes, string? current)
        : this(GodotWording.ChooseResource, classes.Count > 0 ? GodotWording.FilterClasses(string.Join(", ", classes)) : GodotWording.FilterResources,
            GodotWording.LookingForResources, (GodotWording.NoResourceToTake, GodotWording.NoResourceMatches), () => BackgroundWork.Run(() => GodotResources.Under(folder, classes)),
            path => (Words.Verbatim(path.Split('/')[^1]), FolderOf(path)), path => ThumbnailAsync(folder, path), current)
    {
    }

    /// <summary>What <paramref name="find"/> finds, each by its key, named and placed by <paramref name="describe"/>, with its
    /// thumbnail where <paramref name="thumbnail"/> draws one.</summary>
    public GodotResourcePicker(Words title, Words filterTip, Words looking, (Words None, Words NoneMatches) emptyWords, Func<Task<IReadOnlyList<string>>> find,
        Func<string, (Words Name, string Where)> describe, Func<string, Task<Avalonia.Media.Imaging.Bitmap?>>? thumbnail, string? current)
    {
        this.describe = describe;
        this.thumbnail = thumbnail;
        this.emptyWords = emptyWords;
        Classes.Add(StyleClasses.Popup);
        Width = PopupFrame.Narrow;
        Padding = PopupFrame.Inset;
        filter = SearchBox.InPopup(title, filterTip);
        list = new ListBox { Classes = { StyleClasses.Tree }, MaxHeight = ListRow.Height * 12, IsVisible = false };
        ReusedRows.Use(list, Row);
        empty = new EmptyState(looking);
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
                new TextBlock { Classes = { StyleClasses.PaneTitle }, [ShownWords.TextProperty] = title },
                filter,
                new Panel { Children = { list, empty } },
            },
        };
        IdeErrors.Observe(FindAsync(find, current));
        Dispatcher.UIThread.Post(() => filter.Focus(), DispatcherPriority.Loaded);
    }

    /// <summary>The key of what was chosen, or null when the list was left.</summary>
    public event EventHandler<string?>? Chosen;

    /// <summary>The keys listed, as the filter leaves them.</summary>
    public IReadOnlyList<string> Listed => list.ItemsSource as IReadOnlyList<string> ?? [];

    /// <summary>Chooses one by its key, as a click on its row does.</summary>
    public void Choose(string key)
    {
        list.SelectedItem = key;
        Choose();
    }

    private async Task FindAsync(Func<Task<IReadOnlyList<string>>> find, string? current)
    {
        all = await find();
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
        list.ItemsSource = typed.Length == 0 ? all
            : all.Where(key => key.Contains(typed, StringComparison.OrdinalIgnoreCase) || describe(key) is var (name, where)
                && (WordsMatch.Finds(name.Shown, typed) || where.Contains(typed, StringComparison.OrdinalIgnoreCase))).ToList();
        empty.Say(all.Count == 0 ? emptyWords.None : emptyWords.NoneMatches);
        empty.IsVisible = Listed.Count == 0;
        // The list takes no room of the empty state's while it lists nothing.
        list.IsVisible = !empty.IsVisible;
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

    /// <summary>A row: its thumbnail, its name, and its place muted after it, which narrowed ends in an ellipsis first, then
    /// the name.</summary>
    private Control Row()
    {
        Image image = new() { Width = 18, Height = 18, Stretch = Stretch.Uniform, Margin = new Thickness(0, 0, Gaps.Small, 0) };
        TextBlock name = new() { VerticalAlignment = VerticalAlignment.Center };
        TextBlock where = ListRow.BesideText(path: true);
        ShrinkingRow line = new() { Height = ListRow.Height, Margin = ListRow.Inset, Children = { image, name, where } };
        image.IsVisible = thumbnail is not null;
        return line.Showing<string>(key =>
        {
            (Words named, string place) = describe(key);
            ShownWords.Set(name, TextBlock.TextProperty, named);
            where.Text = place;
            if (thumbnail is not null)
            {
                IdeErrors.Observe(ThumbnailAsync(image, key));
            }
        });
    }

    private async Task ThumbnailAsync(Image image, string key)
    {
        image.Tag = key;
        image.Source = null;
        Avalonia.Media.Imaging.Bitmap? made = await thumbnail!(key);
        if (Equals(image.Tag, key))
        {
            image.Source = made;
        }
    }

    /// <summary>A resource's folder as its row places it, none at the project's top.</summary>
    private static string FolderOf(string path)
    {
        string under = path[..(path.Length - path.Split('/')[^1].Length)];
        return under == Passenger.Workspace.GodotResPaths.Scheme ? string.Empty : under;
    }

    private static async Task<Avalonia.Media.Imaging.Bitmap?> ThumbnailAsync(string folder, string path) =>
        Passenger.Workspace.GodotResPaths.FileOf(folder, path) is { } file ? await GodotResources.ThumbnailAsync(file, 36) : null;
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
            values.Text = $"{tuned.Writes(tuned.Original)} → {tuned.Writes(tuned.Value)}";
            ShownWords.Set(name, ToolTip.TipProperty, Words.Verbatim(tuned.Place.Path));
        });
    }
}
