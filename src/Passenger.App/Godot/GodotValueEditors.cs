using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Passenger.App.LiveTree;
using Passenger.App.ToolWindows;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Inspector;
using Passenger.Workspace;

namespace Passenger.App.Godot;

/// <summary>A running game's array (a packed one too) as its items, or a dictionary as its keys and values: a row each,
/// typed as its value reads (as the property's element type where it names one, else as the item's own, else as the text
/// reads), taken at Enter or as the field is left; Add makes one more, a row's remove takes it away, and an item's arrows
/// (or Move Line Up and Down's keys in its field) move it up or down the list. An item that is itself
/// an array or a dictionary opens its own form under the rows, and one that is an object its own properties. Each change
/// sends the whole value to the game (a nested item's through the form it is in), and the rows then show what it holds;
/// changes go one at a time, each made on what the one before left.</summary>
public sealed class GodotItemsEditor : Border
{
    private readonly string name;
    private readonly GodotType type;
    private readonly GodotHint hint;
    private readonly IGodotTuner tuner;

    /// <summary>Sends a whole value to where it is held, answering what is held then.</summary>
    private readonly Func<object?, Task<object?>> send;

    /// <summary>Tells what holds the value that it has settled in the game.</summary>
    private readonly Action settled;

    /// <summary>The form of an object an item holds, by its id and where it is held.</summary>
    private readonly Func<ulong, string, Control> objectForm;

    // Clear of the scroll bar, which shows over the rows' right.
    private readonly StackPanel rows = new() { Spacing = Gaps.Hair, Margin = new Thickness(0, 0, Gaps.Group, 0) };
    private readonly EmptyState empty;
    private readonly List<TextBox> fields = [];
    private readonly Border slot = new() { IsVisible = false };

    /// <summary>The types an item (a dictionary's value) and a key are read as: Nil where any value is taken.</summary>
    private readonly GodotType itemType;
    private readonly GodotType keyType;

    /// <summary>What the container is typed to hold as the game sent it, which every value sent back keeps.</summary>
    private readonly GodotElement items;
    private readonly GodotElement keys;
    private object? shown;

    /// <summary>What stands for each row, by its index, whatever the rows taken out before it: a change a row asked for is
    /// made on the row it was, however long it waited for its turn.</summary>
    private readonly List<object> rowsNow = [];

    /// <summary>Whether the rows are being cleared: a field going with them hands on nothing.</summary>
    private bool showing;

    /// <summary>The last change asked for, the next one's turn coming once it ends.</summary>
    private Task lastChange = Task.CompletedTask;

    /// <summary>How each field hands on what is typed in it, by the row it is in.</summary>
    private readonly List<(object Row, Action Take)> typed = [];

    public GodotItemsEditor(GodotGame game, long element, GodotProperty property, GodotHint hint, IGodotTuner tuner)
        : this(property.Name, property.Type, property.Value, hint, tuner, async value =>
        {
            await game.SetValueAsync(element, property.Name, value);
            GodotObjectState state = await game.InspectAsync((ulong)element);
            return state.Properties.FirstOrDefault(p => p.Name == property.Name)?.Value ?? value;
        }, () => tuner.Settled(element), (held, named) => new GodotResourceEditor(game, held, named, tuner))
    {
    }

    /// <summary>The form of a value held somewhere <paramref name="send"/> sends it to: a property's, or an item's of another form.</summary>
    public GodotItemsEditor(string name, GodotType type, object? value, GodotHint hint, IGodotTuner tuner, Func<object?, Task<object?>> send, Action settled, Func<ulong, string, Control> objectForm)
    {
        this.tuner = tuner;
        this.hint = hint;
        this.send = send;
        this.settled = settled;
        this.objectForm = objectForm;
        this.name = name;
        this.type = type;
        (items, keys) = value switch
        {
            GodotArray array => (array.Element, default),
            GodotDictionary dictionary => (dictionary.ValueType, dictionary.KeyType),
            _ => (GodotElement.Of(hint.Element), default),
        };
        itemType = hint.Element != GodotType.Nil ? hint.Element : items.Kind == 0 ? GodotType.Nil : items.Type;
        keyType = hint.Key != GodotType.Nil ? hint.Key : keys.Kind == 0 ? GodotType.Nil : keys.Type;
        Classes.Add(StyleClasses.Popup);
        Width = PopupFrame.Narrow;
        Padding = PopupFrame.Inset;
        empty = new EmptyState(Entries ? GodotWording.NoEntries : GodotWording.NoItems);
        Button add = new() { [ShownWords.ContentProperty] = Entries ? GodotWording.AddEntry : GodotWording.AddItem, HorizontalAlignment = HorizontalAlignment.Left };
        add.Click += (_, _) => IdeErrors.Observe(InTurnAsync(AddAsync));
        Add = add;
        string of = itemType == GodotType.Nil && keyType == GodotType.Nil ? GodotVariant.TypeName(type)
            : Entries ? $"Dictionary[{Named(keyType, keys)}, {Named(itemType, items)}]" : $"{GodotVariant.TypeName(type)}[{Named(itemType, items)}]";
        Child = new StackPanel
        {
            Spacing = Gaps.Small,
            Children =
            {
                new TextBlock { Classes = { StyleClasses.PaneTitle }, Text = $"{name}: {of}", TextTrimming = TextTrimming.CharacterEllipsis },
                new ScrollViewer { MaxHeight = ListRow.Height * 12, Content = new Panel { Children = { rows, empty } } },
                add,
                slot,
            },
        };
        Show(value);

        static string Named(GodotType type, GodotElement typed) => typed.Name.Length > 0 ? typed.Name : GodotVariant.TypeName(type);
    }

    /// <summary>Whether it shows a dictionary's entries rather than an array's items.</summary>
    public bool Entries => hint.Editing == GodotEditing.Entries;

    /// <summary>Each row's fields as shown, in order: an item's value, or an entry's key then its value.</summary>
    public IReadOnlyList<TextBox> Fields => fields;

    /// <summary>The button that adds an item or an entry.</summary>
    public Button Add { get; }

    /// <summary>The value as the rows show it.</summary>
    public object? Value => shown;

    private IReadOnlyList<object?> Listed => GodotVariant.Items(shown) ?? [];

    private IReadOnlyList<KeyValuePair<object?, object?>> Pairs => shown is GodotDictionary dictionary ? dictionary.Entries : [];

    private void Show(object? value)
    {
        shown = value;
        showing = true;
        rows.Children.Clear();
        fields.Clear();
        typed.Clear();
        showing = false;
        int count = Entries ? Pairs.Count : Listed.Count;
        rowsNow.RemoveRange(Math.Min(count, rowsNow.Count), Math.Max(0, rowsNow.Count - count));
        while (rowsNow.Count < count)
        {
            rowsNow.Add(new object());
        }
        for (int i = 0; i < count; i++)
        {
            rows.Children.Add(Entries ? EntryRow(i) : ItemRow(i));
        }
        empty.IsVisible = count == 0;
    }

    /// <summary>A change made once those asked for before it have ended, so it reads the value they left.</summary>
    private Task InTurnAsync(Func<Task> change)
    {
        lastChange = Next(lastChange);
        return lastChange;

        async Task Next(Task before)
        {
            if (!before.IsCompleted)
            {
                await before.Ended();
            }
            await change();
        }
    }

    /// <summary>A change a row asked for, in its turn, at the index the row is at by then; none where it has gone.</summary>
    private void InTurn(object row, Func<int, Task> change) => IdeErrors.Observe(InTurnAsync(async () =>
    {
        if (rowsNow.IndexOf(row) is >= 0 and int at)
        {
            await change(at);
        }
    }));

    private Control ItemRow(int index)
    {
        Grid row = new() { ColumnDefinitions = new ColumnDefinitions("32,*,Auto,Auto,Auto") };
        object asked = rowsNow[index];
        TextBlock at = new TextBlock { Classes = { StyleClasses.Muted, StyleClasses.Code }, Text = index.ToString(System.Globalization.CultureInfo.InvariantCulture), VerticalAlignment = VerticalAlignment.Center };
        Control field = Opens(Listed[index], string.Create(CultureInfo.InvariantCulture, $"{name}[{index}]"), asked, Replaced) is { } opens ? opens
            : Field(Listed[index], asked, text => InTurn(asked, now => SetItemAsync(now, text)));
        Grid.SetColumn(field, 1);
        Button up = ToolButtons.Of(IconKeys.ArrowUp, Settings.SettingsWords.MoveUp, () => Move(asked, -1));
        Button down = ToolButtons.Of(IconKeys.ArrowDown, Settings.SettingsWords.MoveDown, () => Move(asked, 1));
        up.IsEnabled = index > 0;
        down.IsEnabled = index < Listed.Count - 1;
        Grid.SetColumn(up, 2);
        Grid.SetColumn(down, 3);
        Button remove = ToolButtons.Glyph(IconKeys.Close, GodotWording.RemoveItem(index), () => Remove(asked));
        Grid.SetColumn(remove, 4);
        row.Children.Add(at);
        row.Children.Add(field);
        row.Children.Add(up);
        row.Children.Add(down);
        row.Children.Add(remove);
        return row;
    }

    /// <summary>An item moved one place up (-1) or down (1) the list, what is typed in the rows handed on first, as a
    /// remove hands it on.</summary>
    private void Move(object row, int by)
    {
        foreach ((object _, Action take) in typed.ToList())
        {
            take();
        }
        InTurn(row, at => MoveAsync(at, by));
    }

    /// <summary>The list with the item at an index and its neighbour swapped, sent whole; nothing where it has no neighbour there.</summary>
    private async Task MoveAsync(int index, int by)
    {
        int to = index + by;
        if (to < 0 || to >= Listed.Count)
        {
            return;
        }
        List<object?> moved = [.. Listed];
        (moved[index], moved[to]) = (moved[to], moved[index]);
        (rowsNow[index], rowsNow[to]) = (rowsNow[to], rowsNow[index]);
        await SendAsync(GodotVariant.Packed(type, moved, items), () => (rowsNow[index], rowsNow[to]) = (rowsNow[to], rowsNow[index]));
    }

    private Control EntryRow(int index)
    {
        Grid row = new() { ColumnDefinitions = new ColumnDefinitions("2*,3*,Auto") };
        KeyValuePair<object?, object?> entry = Pairs[index];
        object asked = rowsNow[index];
        TextBox key = Field(entry.Key, asked, text => InTurn(asked, now => SetEntryAsync(now, text, key: true)));
        Control value = Opens(entry.Value, $"{name}[{GodotVariant.Shown(entry.Key, quoted: true)}]", asked, ReplacedValue) is { } opens ? opens
            : Field(entry.Value, asked, text => InTurn(asked, now => SetEntryAsync(now, text, key: false)));
        value.Margin = new Thickness(Gaps.Tight, 0, 0, 0);
        Grid.SetColumn(value, 1);
        Button remove = ToolButtons.Glyph(IconKeys.Close, GodotWording.RemoveEntry(GodotVariant.Shown(entry.Key, quoted: true)), () => Remove(asked));
        Grid.SetColumn(remove, 2);
        row.Children.Add(key);
        row.Children.Add(value);
        row.Children.Add(remove);
        return row;
    }

    /// <summary>The button an item that is a form of its own opens it with, under the rows: an array's or a dictionary's,
    /// whose changes send this whole value with the item <paramref name="within"/> puts at its row's index; an object's own
    /// properties. Null for an item typed as text.</summary>
    private Button? Opens(object? item, string named, object row, Func<int, object?, object?> within)
    {
        GodotType of = GodotVariant.TypeOf(item);
        bool nested = of is GodotType.Array or GodotType.Dictionary || of >= GodotType.PackedByteArray;
        if (!nested && item is not GodotObjectId)
        {
            return null;
        }
        TextBlock words = new TextBlock { Classes = { StyleClasses.Code }, Text = GodotVariant.Shown(item), TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
        Button button = new()
        {
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Left,
            Padding = new Thickness(Gaps.Tight, Gaps.Hair, Gaps.Normal, Gaps.Hair),
            Content = words,
        };
        button[ShownWords.TipProperty] = item is GodotObjectId ? GodotWording.OwnPropertiesTip(named) : GodotWording.ItemsTip(named);
        button.Click += (_, _) =>
        {
            Control form = item is GodotObjectId held
                ? objectForm(held.Id, named)
                : new GodotItemsEditor(named, of, item, new GodotHint(of == GodotType.Dictionary ? GodotEditing.Entries : GodotEditing.Items) { Element = GodotVariant.ElementOf(of) },
                    tuner, changed => SendItemAsync(row, changed, within, named, item), settled, objectForm);
            slot.Child = form;
            slot.IsVisible = true;
        };
        return button;
    }

    /// <summary>A nested form's change, in this value's turn: the whole value sent with it, the item held then answered; the
    /// item as it was where its row has gone.</summary>
    private async Task<object?> SendItemAsync(object row, object? changed, Func<int, object?, object?> within, string named, object? item)
    {
        object? held = item;
        await InTurnAsync(async () =>
        {
            if (rowsNow.IndexOf(row) is >= 0 and int at)
            {
                held = Pick(await SendWholeAsync(within(at, changed)), named, item);
            }
        });
        return held;
    }

    /// <summary>This value with the item at an index replaced.</summary>
    private object? Replaced(int index, object? held)
    {
        List<object?> changed = [.. Listed];
        changed[index] = held;
        return GodotVariant.Packed(type, changed, items);
    }

    /// <summary>This dictionary with the value of the entry at an index replaced.</summary>
    private object? ReplacedValue(int index, object? held)
    {
        List<KeyValuePair<object?, object?>> entries = [.. Pairs];
        entries[index] = new(entries[index].Key, held);
        return Typed(entries);
    }

    /// <summary>The item a nested form shows, out of the whole value held now: at its index, or under its key, as it was named
    /// (<c>name[2]</c>, <c>name["key"]</c>); the item as sent where it is gone.</summary>
    private object? Pick(object? whole, string named, object? fallback)
    {
        string inside = named[(name.Length + 1)..^1];
        if (whole is GodotDictionary dictionary)
        {
            return dictionary.Entries.FirstOrDefault(e => GodotVariant.Shown(e.Key, quoted: true) == inside) is { Key: not null } found ? found.Value : fallback;
        }
        return int.TryParse(inside, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out int index)
            && GodotVariant.Items(whole) is { } listed && index < listed.Count ? listed[index] : fallback;
    }

    /// <summary>A row's Remove pressed: a button that takes no focus leaves what is typed in another row's field unhanded, which
    /// the rows made again would lose, so it is handed on first; what is typed in the row going goes with it.</summary>
    private void Remove(object row)
    {
        foreach ((object each, Action take) in typed.ToList())
        {
            if (each != row)
            {
                take();
            }
        }
        InTurn(row, RemoveAsync);
    }

    /// <summary>A field showing a value as it is typed back in a row, which hands what was typed on at Enter or as it is left,
    /// where that differs from what it showed; Escape puts back what it showed; an item's moves it up or down the list at
    /// Move Line Up's or Down's keys.</summary>
    private TextBox Field(object? value, object row, Action<string> taken)
    {
        string was = GodotVariant.Shown(value, quoted: value is string or GodotName or GodotNodePath);
        TextBox field = new ValueField { Text = was };
        field.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter)
            {
                e.Handled = true;
                Take();
            }
            else if (!Entries && (AppActions.Presses(EditorActions.MoveLineUp, e) || AppActions.Presses(EditorActions.MoveLineDown, e)))
            {
                e.Handled = true;
                Move(row, AppActions.Presses(EditorActions.MoveLineUp, e) ? -1 : 1);
            }
            else if (e.Key == Key.Escape && field.Text != was)
            {
                e.Handled = true;
                field.Text = was;
            }
        };
        field.LostFocus += (_, _) => Take();
        fields.Add(field);
        typed.Add((row, Take));
        return field;

        void Take()
        {
            if (field.Text is { } text && text != was && !showing)
            {
                was = text;
                taken(text);
            }
        }
    }

    /// <summary>A typed item read as <paramref name="of"/> reads it where that is known and reads it, else as the text
    /// reads (a number, true or false, a literal, a vector's numbers, null), else as the words typed.</summary>
    private static async Task<(object? Value, Words? WhyNot)> ReadAsync(GodotType of, bool strict, string text)
    {
        if (of != GodotType.Nil)
        {
            (object? value, Words? wanted) = await GodotVariant.ReadAsync(of, text, script: null);
            if (wanted is null || strict)
            {
                return (value, wanted);
            }
        }
        return (GodotVariant.Guessed(text), null);
    }

    private async Task SetItemAsync(int index, string text)
    {
        if (index >= Listed.Count)
        {
            return;
        }
        GodotType of = itemType != GodotType.Nil ? itemType : GodotVariant.TypeOf(Listed[index]);
        (object? read, Words? wanted) = await ReadAsync(of, itemType != GodotType.Nil, text);
        if (wanted is not null)
        {
            Refused(LiveTreeWords.PropertyTakesValue(string.Create(CultureInfo.InvariantCulture, $"{name}[{index}]"), wanted));
            return;
        }
        List<object?> changed = [.. Listed];
        changed[index] = read;
        await SendAsync(GodotVariant.Packed(type, changed, items));
    }

    private async Task SetEntryAsync(int index, string text, bool key)
    {
        if (index >= Pairs.Count)
        {
            return;
        }
        KeyValuePair<object?, object?> entry = Pairs[index];
        GodotType given = key ? keyType : itemType;
        (object? read, Words? wanted) = await ReadAsync(given != GodotType.Nil ? given : GodotVariant.TypeOf(key ? entry.Key : entry.Value), given != GodotType.Nil, text);
        if (wanted is not null)
        {
            Refused(key ? GodotWording.KeyTakes(name, wanted) : LiveTreeWords.PropertyTakesValue($"{name}[{GodotVariant.Shown(entry.Key, quoted: true)}]", wanted));
            return;
        }
        if (key && Pairs.Where((_, i) => i != index).Any(p => GodotVariant.Same(p.Key, read)))
        {
            Refused(GodotWording.KeyAlready(GodotVariant.Shown(read, quoted: true), name));
            return;
        }
        List<KeyValuePair<object?, object?>> entries = [.. Pairs];
        entries[index] = key ? new(read, entry.Value) : new(entry.Key, read);
        await SendAsync(Typed(entries));
    }

    /// <summary>One more item, of the element type or the last item's (zero, empty, false), or an entry whose key no other
    /// has, of the type the keys are; an untyped dictionary takes a string where its last key's type gives none.</summary>
    private async Task AddAsync()
    {
        if (Entries)
        {
            List<KeyValuePair<object?, object?>> entries = [.. Pairs];
            List<object?> taken = [.. entries.Select(e => e.Key)];
            GodotType newKey = keyType != GodotType.Nil ? keyType : entries.Count > 0 ? GodotVariant.TypeOf(entries[^1].Key) : GodotType.String;
            GodotType newValue = itemType != GodotType.Nil ? itemType : entries.Count > 0 ? GodotVariant.TypeOf(entries[^1].Value) : GodotType.Nil;
            if (!GodotVariant.TryNewKey(newKey, taken, out object? key) && (keyType != GodotType.Nil || !GodotVariant.TryNewKey(GodotType.String, taken, out key)))
            {
                Refused(GodotWording.NoNewKey(GodotVariant.TypeName(newKey), name));
                return;
            }
            entries.Add(new(key, GodotVariant.Default(newValue)));
            await SendAsync(Typed(entries));
            return;
        }
        List<object?> added = [.. Listed];
        GodotType of = itemType != GodotType.Nil ? itemType : added.Count > 0 ? GodotVariant.TypeOf(added[^1]) : GodotType.Nil;
        added.Add(GodotVariant.Default(of));
        await SendAsync(GodotVariant.Packed(type, added, items));
    }

    /// <summary>Entries as a dictionary typed as the one the game sent.</summary>
    private GodotDictionary Typed(IReadOnlyList<KeyValuePair<object?, object?>> entries) => new(entries) { KeyType = keys, ValueType = items };

    /// <summary>An item or an entry taken out, the form of one nested in this value closed with it: it names its item by the
    /// index it had. A row refused stays the row it was.</summary>
    private async Task RemoveAsync(int index)
    {
        object? left = Entries ? Typed([.. Pairs.Where((_, i) => i != index)]) : GodotVariant.Packed(type, [.. Listed.Where((_, i) => i != index)], items);
        object row = rowsNow[index];
        rowsNow.RemoveAt(index);
        slot.Child = null;
        slot.IsVisible = false;
        await SendAsync(left, () => rowsNow.Insert(index, row));
    }

    /// <summary>Sends the whole value, then shows what the game holds, the properties pane's row read again with it;
    /// <paramref name="refused"/> runs first where it was not set.</summary>
    private async Task SendAsync(object? value, Action? refused = null)
    {
        try
        {
            await SendWholeAsync(value);
        }
        catch (LiveAppException failed)
        {
            refused?.Invoke();
            Refused(GodotWording.NotSetBecause(name, failed.Why));
            return;
        }
        settled();
    }

    /// <summary>Sends the whole value where it is held and shows what is held then, which it answers; a nested form's change
    /// comes this way too, so its rows and these show the same.</summary>
    private async Task<object?> SendWholeAsync(object? value)
    {
        object? held = await send(value);
        Show(held);
        return held;
    }

    private void Refused(Words why)
    {
        tuner.Refuse(why);
        Show(shown);
    }
}

/// <summary>A resource a node of a running game holds, as its own properties: read by the resource's id (one loaded from a
/// file through Passenger's helper), each row's editor the one its value takes in the properties pane, a value no editor
/// fits typed and taken at Enter, each set in the game as it changes; what one of its editors opens (a colour's picker,
/// another resource's properties) shows under its rows. A resource shared by several nodes changes in each.</summary>
public sealed class GodotResourceEditor : Border, IGodotTuner
{
    private readonly GodotGame game;
    private readonly IGodotTuner tuner;
    // Clear of the scroll bar, which shows over the rows' right.
    private readonly StackPanel rows = new() { Spacing = Gaps.Hair, Margin = new Thickness(0, 0, Gaps.Group, 0) };
    private readonly EmptyState words = new();
    private readonly TextBlock title;
    private readonly Border slot = new() { IsVisible = false };
    private readonly Dictionary<string, (Control Row, GodotValueCell Cell, TextBox Typed, TextBlock Shown)> made = new(StringComparer.Ordinal);
    private ulong? id;

    public GodotResourceEditor(GodotGame game, long element, string property, IGodotTuner tuner)
        : this(game, property, tuner) => IdeErrors.Observe(ReadAsync(element, property));

    /// <summary>An object an array or a dictionary holds, by its id, as its own properties (<paramref name="named"/> where it is held).</summary>
    public GodotResourceEditor(GodotGame game, ulong held, string named, IGodotTuner tuner)
        : this(game, named, tuner) => IdeErrors.Observe(ReadHeldAsync(game.Held(new GodotObjectId(held)), named));

    private GodotResourceEditor(GodotGame game, string property, IGodotTuner tuner)
    {
        this.game = game;
        this.tuner = tuner;
        Classes.Add(StyleClasses.Popup);
        Width = PopupFrame.Medium;
        Padding = PopupFrame.Inset;
        title = new TextBlock { Classes = { StyleClasses.PaneTitle }, Text = property, TextTrimming = TextTrimming.CharacterEllipsis };
        words.Say(GodotWording.ReadingProperties(property));
        Child = new StackPanel
        {
            Spacing = Gaps.Small,
            Children =
            {
                title,
                new ScrollViewer { MaxHeight = ListRow.Height * 14, Content = new Panel { Children = { rows, words } } },
                slot,
            },
        };
    }

    /// <summary>The resource's id once read.</summary>
    public ulong? Resource => id;

    /// <summary>A property's row, once shown.</summary>
    public Control? RowOf(string name) => made.TryGetValue(name, out (Control Row, GodotValueCell Cell, TextBox Typed, TextBlock Shown) row) ? row.Row : null;

    private async Task ReadAsync(long element, string property)
    {
        try
        {
            await ReadHeldAsync(await game.HeldAsync(element, property), property);
        }
        catch (LiveAppException failed)
        {
            words.Say(GodotWording.PropertiesUnread(property, failed.Why));
        }
    }

    private async Task ReadHeldAsync((ulong Id, string Class, string Path) held, string property)
    {
        try
        {
            id = held.Id;
            title.Text = $"{property}: {(held.Class.Length > 0 ? held.Class : "Resource")}{(held.Path.Length > 0 ? $" ({held.Path})" : string.Empty)}";
            Show(await game.InspectAsync(held.Id));
        }
        catch (LiveAppException failed)
        {
            words.Say(GodotWording.PropertiesUnread(property, failed.Why));
        }
    }

    private void Show(GodotObjectState state)
    {
        List<GodotProperty> shown = [.. state.Properties.Where(p => p.Name is not ("script" or "resource_path" or "resource_name" or "resource_local_to_scene" or "resource_scene_unique_id"))];
        words.IsVisible = shown.Count == 0;
        words.Say(GodotWording.NoPropertiesToShow);
        if (title.Text is { } named && !named.Contains(':', StringComparison.Ordinal))
        {
            title.Text = $"{named}: {state.Class}";
        }
        foreach (GodotProperty property in shown)
        {
            if (!made.TryGetValue(property.Name, out (Control Row, GodotValueCell Cell, TextBox Typed, TextBlock Shown) row))
            {
                made[property.Name] = row = Row(property.Name);
                rows.Children.Add(row.Row);
            }
            PropertyValue value = new(property.Name, property.Category, false, property.Type.ToString(), GodotVariant.Shown(property.Value), InspectorSays.AsWritten(property.Category), null, null);
            (bool edits, bool notes) = row.Cell.Show((long)state.Id, value);
            row.Cell.Editor.IsVisible = edits;
            row.Cell.Note.IsVisible = notes;
            bool typed = !edits && game.WhyNotSet((long)state.Id, property.Name) is null && GodotVariant.Parse(property.Type, GodotVariant.Shown(property.Value)).WhyNot is null;
            row.Typed.IsVisible = typed;
            row.Shown.IsVisible = !edits && !typed;
            if (!row.Typed.IsFocused)
            {
                row.Typed.Text = GodotVariant.Shown(property.Value);
            }
            row.Shown.Text = GodotVariant.Shown(property.Value);
            row.Shown[ShownWords.TipProperty] = game.WhyNotSet((long)state.Id, property.Name) ?? Words.Verbatim(GodotVariant.Shown(property.Value));
        }
    }

    private (Control Row, GodotValueCell Cell, TextBox Typed, TextBlock Shown) Row(string name)
    {
        Grid grid = new() { ColumnDefinitions = new ColumnDefinitions("2*,3*"), RowDefinitions = new RowDefinitions("Auto,Auto"), MinHeight = ListRow.Height };
        TextBlock label = new() { Text = name, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, Gaps.Normal, 0) };
        GodotValueCell cell = new(game, this);
        TextBox typed = new ValueField();
        TextBlock shown = new TextBlock { Classes = { StyleClasses.Code }, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
        typed.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter && id is { } resource)
            {
                e.Handled = true;
                IdeErrors.Observe(TypedAsync((long)resource, name, typed.Text ?? string.Empty));
            }
        };
        foreach (Control value in new[] { cell.Editor, typed, shown })
        {
            Grid.SetColumn(value, 1);
            grid.Children.Add(value);
        }
        // What a value changed was, and Keep, under its editor, as the pane's rows note it.
        Grid.SetRow(cell.Note, 1);
        Grid.SetColumn(cell.Note, 1);
        cell.Note.IsVisible = false;
        grid.Children.Add(cell.Note);
        grid.Children.Add(label);
        return (grid, cell, typed, shown);
    }

    private async Task TypedAsync(long resource, string name, string text)
    {
        if (game.InspectedOf(resource)?.Properties.FirstOrDefault(p => p.Name == name) is not { } property)
        {
            return;
        }
        (object? read, Words? wanted) = await GodotVariant.ReadAsync(property.Type, text, script: null);
        if (wanted is not null)
        {
            tuner.Refuse(LiveTreeWords.PropertyTakesValue(name, wanted));
            return;
        }
        try
        {
            await game.SetValueAsync(resource, name, read);
        }
        catch (LiveAppException failed)
        {
            tuner.Refuse(GodotWording.NotSetBecause(name, failed.Why));
            return;
        }
        Settled(resource);
    }

    /// <summary>A value set has settled: the resource's properties are read again, so the rows show what the game holds.</summary>
    public void Settled(long element)
    {
        if (id is { } resource && (long)resource == element)
        {
            IdeErrors.Observe(ReadAgainAsync(element));
        }
    }

    private async Task ReadAgainAsync(long element)
    {
        try
        {
            Show(await game.InspectAsync((ulong)element));
        }
        catch (LiveAppException failed)
        {
            tuner.Refuse(GodotWording.ResourceUnreadAgain(failed.Why));
        }
    }

    /// <summary>A resource's value kept where the resource is written, as the pane's Keep keeps a node's.</summary>
    public void Keep(GodotTuned tuned, Control from) => tuner.Keep(tuned, from);

    /// <summary>What an editor of a row opens, under the rows.</summary>
    public void ShowPopup(Control popup, Control from)
    {
        slot.Child = popup;
        slot.IsVisible = true;
        Dispatcher.UIThread.Post(() => popup.Focus(), DispatcherPriority.Loaded);
    }

    public void ClosePopup()
    {
        slot.Child = null;
        slot.IsVisible = false;
    }

    public void Refuse(Words why) => tuner.Refuse(why);
}
