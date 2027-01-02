using System.Collections.ObjectModel;
using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.LogicalTree;
using Avalonia.Media;
using Avalonia.VisualTree;
using Passenger.App.LiveTree;
using Passenger.App.ToolWindows;
using Passenger.App.Xaml;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Workspace.WinForms;
using Passenger.Xaml.Features;

namespace Passenger.App.WinForms;

/// <summary>A row of a component's Properties or Events: the property (or a part of one, at a depth under it) or the event it
/// lists, and whether its parts are shown under it.</summary>
public sealed class FormPropertyRow(DesignProperty? property, DesignEvent? raised, int depth, bool expanded) : ITreeRow
{
    public DesignProperty? Property { get; } = property;

    public DesignEvent? Event { get; } = raised;

    /// <summary>The property's dotted name (a part's after its value's), or the event's.</summary>
    public string Name => Property?.Name ?? Event!.Name;

    /// <summary>The name as the property grid shows it: an extender's as its provider names it, a part's alone, in
    /// parentheses where its type says, as the component's own (Name).</summary>
    public string Shown => Property is { Shown: { } named } ? named
        : Property is { Parenthesized: true } ? $"({Name[(Name.LastIndexOf('.') + 1)..]})" : Name[(Name.LastIndexOf('.') + 1)..];

    /// <summary>Whether it is the component's name, which a rename of its field changes.</summary>
    public bool Naming => Property is { Name: "Name", Parenthesized: true };

    public int Depth { get; } = depth;

    public bool Expands => Property?.Parts is { Count: > 0 };

    public bool IsExpanded { get; } = expanded;

    /// <summary>Whether it shows what another row shows: a row made again for the same is the same row.</summary>
    public bool Alike(FormPropertyRow other) => Depth == other.Depth && IsExpanded == other.IsExpanded && Event == other.Event && Same(Property, other.Property);

    private static bool Same(DesignProperty? one, DesignProperty? other) => one is null || other is null ? one == other
        : one with { Choices = null, Flags = null, Parts = null, Held = null } == other with { Choices = null, Flags = null, Parts = null, Held = null }
            && (one.Held ?? new Dictionary<string, bool>()).OrderBy(f => f.Key, StringComparer.Ordinal).SequenceEqual((other.Held ?? new Dictionary<string, bool>()).OrderBy(f => f.Key, StringComparer.Ordinal))
            && (one.Choices ?? []).SequenceEqual(other.Choices ?? []) && (one.Flags ?? []).SequenceEqual(other.Flags ?? [])
            && (one.Parts ?? []).Select(p => (p.Name, p.Text, p.Set, p.Differs)).SequenceEqual((other.Parts ?? []).Select(p => (p.Name, p.Text, p.Set, p.Differs)));
}

/// <summary>What was typed in a row of a component's Properties or Events, or of several's: whose it is, whichever is chosen by
/// now, the one chosen last at the end, and whether it was entered, where a row left by a press elsewhere goes to no handler's code.</summary>
public sealed record FormTyped(FormDesign Design, IReadOnlyList<string> Components, FormPropertyRow Row, string Text, bool Entered);

/// <summary>The properties or the events of the component chosen in a form's design, in the Properties window, as Windows
/// Forms' property grid lists them: its name and type over a row for each by name, what the code
/// sets in bold, its category under it, a value of parts (a Point, a Font, FlatAppearance) opening to them. A value is typed
/// in its row (Enter, Enter again or leaving it writing it, Escape not), chosen from its list, turned on and off flag by flag (Anchor), picked as a
/// colour, a list of words edited a line an item, a collection given an item of a type it takes; Reset in a row's menu puts
/// it back to its default. An event's row double-clicked hooks a handler, written into the form's code where it declares none, and
/// goes to it; Enter types one over a list of those that fit; Remove Handler unhooks it. Of several components chosen, what they
/// share is listed, a value they differ in said so, and each change is all of theirs. Each asked of the window as an edit of the design.</summary>
public sealed class FormProperties : DockPanel
{
    private const string PropertiesKey = "properties";
    private const string EventsKey = "events";

    /// <summary>How long a component's properties may take to come before the list says that it reads them.</summary>
    private static readonly TimeSpan ReadingLong = TimeSpan.FromMilliseconds(300);

    private readonly Segments<string> kinds = new();
    private readonly TreeList list = new();
    private readonly PropertyList<FormPropertyRow> properties;
    private readonly PropertyColumns columns;
    private readonly Action<Control, Control> showPopup;
    private readonly Action closePopup;

    /// <summary>The values whose parts are shown, by their dotted names, kept as the rows are read again.</summary>
    private readonly HashSet<string> open = new(StringComparer.Ordinal);

    /// <summary>The value or handler typed in its row, for the design and component it is typed for.</summary>
    private readonly TypedRow<FormPropertyRow, Designed> typed;

    /// <summary>A design's components whose rows are listed, the inspected one last.</summary>
    private sealed record Designed(FormDesign Design, IReadOnlyList<string> Components)
    {
        /// <summary>Whether they are those a design lists now.</summary>
        public bool Listed(FormDesign? now) => now == Design && Components.SequenceEqual(now.InspectedTogether);
    }
    private bool showing;

    /// <summary>The row last chosen among the properties and among the events, how far below the list's top it stood and how far
    /// the list was scrolled: the next component's rows take the place of these, and the person works on down the same property.</summary>
    private readonly Dictionary<string, (string? Name, double? Below, double At)> last = [];

    /// <summary>Says that the properties are being read, once they have taken long to come.</summary>
    private readonly Debounce slow;
    private bool saysReading;
    private event Action? Refreshed;

    /// <param name="showPopup">Shows a popup beside the control that opened it (the colour picker).</param>
    public FormProperties(Action<Control, Control> showPopup, Action closePopup)
    {
        this.showPopup = showPopup;
        this.closePopup = closePopup;
        typed = new TypedRow<FormPropertyRow, Designed>(list, r => r.Name, () => Shown is { Inspected: not null } design ? new Designed(design, design.InspectedTogether) : null, Refresh,
            async (to, row, text, entered) => Typed is { } write && await write(new FormTyped(to.Design, to.Components, row, text, entered)))
        {
            // A handler's or a component's name taken out and nothing typed for it names none.
            TakesNothing = row => row.Property is not null && !row.Naming,
        };
        kinds.Add(PropertiesKey, FormWords.Properties);
        kinds.Add(EventsKey, FormWords.Events);
        kinds.Choice = PropertiesKey;
        kinds.Chosen += (_, _) =>
        {
            typed.Lose();
            Fill();
        };
        properties = new PropertyList<FormPropertyRow>(list, r => r.Name, r => r.Property is { Set: false } || r.Event is { Handler: null, Differs: false },
            r => ListRow.Indent(r.Depth).Left + RowExpander.Column, Acts, shownOf: r => r.Shown, depthOf: r => r.Depth, steady: "AutoCompleteCustomSource")
        {
            Open = () => typed?.Name,
            // A form is designed: every property it can be given shows until the person hides the defaults.
            ShowsDefaults = true,
        };
        properties.UnderTitle(kinds);
        columns = properties.Columns;
        ReusedRows.Use(list, Row);
        TreeKeys.Attach<FormPropertyRow>(list, Toggle, row =>
        {
            Open(row);
            return true;
        }, properties.Keys with { Open = () => Doubled(Chosen), Enter = () => Entered(Chosen), Source = null, Keys = _ => Waits });
        Children.Add(properties);
        slow = new Debounce(ReadingLong, () =>
        {
            saysReading = true;
            Fill();
            return Task.CompletedTask;
        });
        Show(null);
    }

    /// <summary>What a row offers: a property's value copied, put back to its default, typed or opened to its parts; an event's
    /// handler gone to, or taken off.</summary>
    private PropertyActs Acts(FormPropertyRow chosen) => chosen.Property is { } property
        ? new PropertyActs
        {
            Value = property.Text,
            Edit = () => Open(chosen),
            Reset = () => Ask(ResetRequested, property.Name),
            WhyNotReset = property.Set && !property.ReadOnly ? null : Refusals.PropertyAtDefault,
        }
        : new PropertyActs
        {
            Value = chosen.Event!.Handler ?? string.Empty,
            Edit = () => Open(chosen),
            More =
            [
                ListMenus.Item(FormWords.GoToHandler, () => Ask(HookRequested, (chosen.Event!.Name, null))),
                ListMenus.Item(FormWords.RemoveHandler, () => Ask(UnhookRequested, chosen.Event!.Name), chosen.Event is { Handler: null, Differs: false } ? Refusals.NoHandler : null),
            ],
        };

    /// <summary>The list the rows show in, with its filter and menu.</summary>
    public PropertyList<FormPropertyRow> List => properties;

    /// <summary>A property (its dotted name: a part of one too) given the value its text says.</summary>
    public event EventHandler<(string Property, string Text)>? SetRequested;

    /// <summary>A property put back to its default.</summary>
    public event EventHandler<string>? ResetRequested;

    /// <summary>An event's handler hooked (the one named, else the one hooked or the designer's name for it) and gone to.</summary>
    public event EventHandler<(string Event, string? Handler)>? HookRequested;

    public event EventHandler<string>? UnhookRequested;

    /// <summary>Writes what was typed in a row: a property's value, an event's handler, or its (Name), a rename of the code; false where it couldn't be yet, and may be.</summary>
    public Func<FormTyped, Task<bool>>? Typed { get; set; }

    /// <summary>A list of words given whole, a line an item.</summary>
    public event EventHandler<(string Property, string Lines)>? ItemsRequested;

    /// <summary>An item of a type (its full name with its assembly's) added to a collection.</summary>
    public event EventHandler<(string Property, string Type)>? AddItemRequested;

    /// <summary>A picture asked for a picture's property (an Image, an Icon), by its name.</summary>
    public event EventHandler<string>? PictureRequested;

    /// <summary>The popup a list of words' items are edited in, while it is open.</summary>
    public ItemsPopup? EditingItems { get; private set; }

    /// <summary>The inspected component's rows, as the filter and the Defaults toggle leave them; none while those before stay
    /// in sight (<see cref="Waits"/>).</summary>
    public IReadOnlyList<FormPropertyRow> Rows => Waits ? [] : properties.Rows;

    /// <summary>Whether the rows in sight are still those of the component chosen before, this one's being read: they stay so
    /// the list doesn't flicker, take no key or press, and ask for no change, which would land on the component chosen now.</summary>
    public bool Waits { get; private set; }

    /// <summary>Holds back the list's saying that it reads, for a test of what stays in sight meanwhile on a slow machine.</summary>
    public IDisposable HoldReading() => slow.HoldOpen();

    /// <summary>Asks for a change of the inspected component, unless the rows it comes from are the one's before.</summary>
    private void Ask<T>(EventHandler<T>? asked, T what)
    {
        if (Waits)
        {
            ShowAgain();
            return;
        }
        asked?.Invoke(this, what);
    }

    /// <summary>The design shown, and its component inspected; none for none.</summary>
    public FormDesign? Shown { get; private set; }

    /// <summary>Whether the rows are the events, rather than the properties.</summary>
    public bool ShowsEvents
    {
        get => kinds.Choice == EventsKey;
        set
        {
            kinds.Choice = value ? EventsKey : PropertiesKey;
            Fill();
        }
    }

    /// <summary>What the pane says in place of rows; null while it lists some.</summary>
    public string? Said => properties.Said;

    /// <summary>The row chosen, or null.</summary>
    public FormPropertyRow? Chosen => list.SelectedItem as FormPropertyRow;

    /// <summary>The box a row's value is typed in, while one is.</summary>
    public TextBox? Typing => list.GetVisualDescendants().OfType<TextBox>()
        .FirstOrDefault(t => t.IsEffectivelyVisible && (t.DataContext as FormPropertyRow)?.Name == typed.Name);

    /// <summary>The editor a row shows in its value's place, for a test to drive: its list, its flags' toggles, its colour's
    /// button; null where it shows words.</summary>
    public Control? EditorOf(string name)
    {
        if (Rows.FirstOrDefault(r => r.Name == name) is not { } row)
        {
            return null;
        }
        list.ScrollIntoView(row);
        list.UpdateLayout();
        return list.GetLogicalDescendants().OfType<PropertyRow>().FirstOrDefault(g => g.DataContext == row)?.Tag is Control[] editors
            ? editors.FirstOrDefault(e => e.IsVisible)
            : null;
    }

    /// <summary>Chooses a property's or an event's row by its (dotted) name, scrolled into view.</summary>
    public void Choose(string name)
    {
        if (Rows.FirstOrDefault(r => r.Name == name) is { } row)
        {
            list.SelectedItem = row;
            list.ScrollIntoView(row);
        }
    }

    /// <summary>Every row shows its value again, one let go of as it is by now.</summary>
    private void Refresh()
    {
        properties.LetGo();
        Refreshed?.Invoke();
    }

    /// <summary>The row last chosen chosen again, where it stood, once another component's rows are listed; the list scrolled as
    /// it was where they hold none of its name, or it was out of sight. Laid out before a place is read and once it is set, or the
    /// next component, chosen at once, would take over a place the rows hadn't come to yet.</summary>
    private void ChooseAgain()
    {
        if (!last.TryGetValue(ShowsEvents ? EventsKey : PropertiesKey, out (string? Name, double? Below, double At) before) || list.Scroll is not { } view)
        {
            return;
        }
        list.UpdateLayout();
        if (before.Name is { } name)
        {
            Choose(name);
            list.UpdateLayout();
        }
        double moved = before.Below is { } was && Chosen is { } row && row.Name == before.Name && Below(row) is { } now ? view.Offset.Y + now - was : before.At;
        view.Offset = view.Offset.WithY(moved);
        list.UpdateLayout();
    }

    /// <summary>How far below the list's top a row stands; null where it is scrolled out of sight.</summary>
    private double? Below(FormPropertyRow row) => list.ContainerFromItem(row)?.TranslatePoint(default, list)?.Y;

    /// <summary>Shows the inspected component of a design, or none.</summary>
    public void Show(FormDesign? design)
    {
        if (design != Shown)
        {
            typed.Lose();
        }
        if (Shown is { } before)
        {
            before.Changed -= DesignChanged;
        }
        Shown = design;
        if (design is not null)
        {
            design.Changed += DesignChanged;
        }
        Fill();
    }

    /// <summary>Shows a value's parts under it, or hides them.</summary>
    public void Toggle(FormPropertyRow row)
    {
        if (!row.Expands)
        {
            return;
        }
        if (!open.Remove(row.Name))
        {
            open.Add(row.Name);
        }
        Fill();
    }

    private void DesignChanged(object? sender, EventArgs e) => Fill();

    /// <summary>A row opened: an event's handler or a property's value typed (an event's Enter on nothing hooks its default
    /// handler and goes to it); a value of parts opened.</summary>
    private void Open(FormPropertyRow row)
    {
        if (Waits)
        {
            return;
        }
        if (row.Event is not null || row.Property is { ReadOnly: false })
        {
            typed.Open(row);
        }
        else
        {
            Toggle(row);
        }
    }

    private void Entered(FormPropertyRow? row)
    {
        if (row is not null)
        {
            Open(row);
        }
    }

    /// <summary>A row double-clicked: an event's handler gone to, made with the designer's name where it has none; any other's opened.</summary>
    private void Doubled(FormPropertyRow? row)
    {
        if (row?.Event is { } raised)
        {
            Ask(HookRequested, (raised.Name, null));
        }
        else
        {
            Entered(row);
        }
    }

    /// <summary>What was typed on the form while the components' rows were yet to come, and where the keys go back to.</summary>
    private (Designed Whose, string Text, Action Back)? ahead;

    /// <summary>Takes what is typed on the form with a component chosen: the property chosen among the properties, where it is one
    /// a text is typed for, else the component's Text, is typed in its row, which Enter writes and Escape lets go of, the keys
    /// going <paramref name="back"/> then. Nothing where the component has no such property.</summary>
    public void Type(string text, Action back)
    {
        if (typed.More(text) || Shown is not { Inspected: not null } design)
        {
            return;
        }
        if (Waits || design is { Running: true, Shared.Count: 0, SharedEvents.Count: 0 })
        {
            string before = ahead is { } waiting && waiting.Whose.Listed(design) ? waiting.Text : string.Empty;
            ahead = (new Designed(design, design.InspectedTogether), before + text, back);
            return;
        }
        if (ShowsEvents)
        {
            ShowsEvents = false;
        }
        if (Chosen?.Property is not { } property || !TakesText(property))
        {
            if (!design.Shared.Any(p => p.Name == "Text" && TakesText(p)))
            {
                return;
            }
            if (Rows.All(r => r.Name != "Text"))
            {
                properties.ShowAll();
            }
            Choose("Text");
        }
        if (Chosen is { } row)
        {
            list.ScrollIntoView(row);
            list.UpdateLayout();
            typed.Open(row, text, back);
        }

        static bool TakesText(DesignProperty of) => of is { ReadOnly: false, Lines: null, Picture: false } and not { Adds.Count: > 0 };
    }

    /// <summary>What is typed in a row written now, as by a press elsewhere, for what is asked next to find it in the code:
    /// false where some of it may be written yet, each reason said; null where nothing waits to be written.</summary>
    public Task<bool>? TakeTyped() => typed.Take();

    private void Fill()
    {
        // Another component chosen by no press, as an agent or the outline chooses one, leaves the row typed in too.
        if (typed.For is { } written && !written.Listed(Shown))
        {
            typed.Lose();
        }
        FormDesign? design = Shown;
        DesignedBox? box = design?.Inspected is { } field ? design.Components.FirstOrDefault(c => c.Field == field) : null;
        Words? whose = box is null ? null : design!.InspectedTogether.Count > 1 ? Counted(design) : Words.Verbatim($"{(box.Field.Length == 0 ? design!.Files.Class[(design.Files.Class.LastIndexOfAny(['.', '+']) + 1)..] : box.Field)}: {box.Type}");
        if (properties.Rows is [var listed, ..])
        {
            string kind = listed.Event is null ? PropertiesKey : EventsKey;
            (string? Name, double? Below, double At) before = last.GetValueOrDefault(kind);
            double at = list.Scroll?.Offset.Y ?? 0;
            last[kind] = Chosen is { } leaving ? (leaving.Name, Below(leaving), at) : before with { At = at };
        }
        bool reading = design is { Running: true, Inspected: not null, Shared.Count: 0, SharedEvents.Count: 0 };
        if (reading && !saysReading && properties.Rows is [var shownStill, ..] && shownStill.Event is not null == ShowsEvents)
        {
            Wait();
            return;
        }
        saysReading &= reading;
        slow.Stop();
        Waits = false;
        list.IsHitTestVisible = true;
        properties.Title(whose);
        List<FormPropertyRow> now = [];
        if (design is not null && ShowsEvents)
        {
            now.AddRange(design.SharedEvents.Select(e => new FormPropertyRow(null, e, 0, false)));
        }
        else if (design is not null)
        {
            Add(design.Shared.OrderBy(p => p.Parenthesized ? 0 : 1), 0);
        }
        // A design whose designer does not run (elsewhere than Windows) says why itself, once, in its own place.
        Words? instead = design is null ? Refusals.NoComponentChosen
            : design.Inspected is null ? (design.Running ? Refusals.NoComponentChosen : FormWords.DesignSaysWhy)
            : now.Count == 0 ? (design.Running ? FormWords.ReadingProperties : FormWords.DesignSaysWhy) : null;
        // A row whose value is being typed keeps its box, and what is typed in it, until Enter or Escape.
        bool kept = properties.Show(now, (shown, made) => shown.Alike(made), instead);
        if (kept || typed.Name is not null)
        {
            Refreshed?.Invoke();
        }
        else
        {
            ChooseAgain();
        }
        if (ahead is var (whom, begun, back) && !reading)
        {
            ahead = null;
            if (whom.Listed(design))
            {
                Type(begun, back);
            }
        }

        void Add(IEnumerable<DesignProperty> given, int depth)
        {
            foreach (DesignProperty property in given)
            {
                bool expanded = open.Contains(property.Name) && property.Parts is { Count: > 0 };
                now.Add(new FormPropertyRow(property, null, depth, expanded));
                if (expanded)
                {
                    // A size's as its value reads: across, then down.
                    Add(property.Parts!.OrderBy(p => p.Name.EndsWith(".Height", StringComparison.Ordinal) && property.Parts!.Any(o => o.Name == $"{property.Name}.Width") ? 1 : 0), depth + 1);
                }
            }
        }
    }

    /// <summary>How many components a design lists together and of what kind, where all are of one: "6 Button controls".</summary>
    private static Words Counted(FormDesign design)
    {
        List<DesignedBox> all = [.. design.InspectedTogether.Select(f => design.Components.FirstOrDefault(c => c.Field == f)).OfType<DesignedBox>()];
        return all.Select(c => c.Type).Distinct().ToList() is [var kind] ? FormWords.ControlsOfKind(count: all.Count, kind: Words.Verbatim(kind)) : FormWords.ControlsCounted(all.Count);
    }

    /// <summary>The rows in sight left there, title and all, until the inspected component's come or have taken long.</summary>
    private void Wait()
    {
        if (Waits)
        {
            return;
        }
        Waits = true;
        list.IsHitTestVisible = false;
        slow.Restart();
    }

    /// <summary>A row: its chevron where its value has parts, its name (bold where the code sets it), its value's words or
    /// the editor fit for it (a list of choices, the flags' toggles, a colour's swatch, the box it is typed in), and its
    /// category under them; an event's handler as its value.</summary>
    private Control Row()
    {
        PropertyRow grid = new() { Columns = columns };
        RowExpander chevron = RowExpander.Of<FormPropertyRow>(Toggle);
        DockPanel.SetDock(chevron, Avalonia.Controls.Dock.Left);
        grid.Named.Children.Insert(0, chevron);
        ValueEditors editors = new(grid, (name, text) => Ask(SetRequested, (name, text)), Pick, ShowAgain);
        Button items = new() { [ShownWords.ContentProperty] = FormWords.EditItems, HorizontalAlignment = HorizontalAlignment.Left, IsVisible = false };
        items.Click += (_, _) =>
        {
            if (grid.DataContext is FormPropertyRow { Property: { Lines: { } lines } property })
            {
                EditItems(items, property, lines);
            }
        };
        grid.InValue(items);
        ToolDropDown adds = new(FormWords.AddItem) { HorizontalAlignment = HorizontalAlignment.Stretch, IsVisible = false };
        ReusedRows.Use(adds, () =>
        {
            TextBlock kind = new() { VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
            return kind.Showing<string>(type => kind.Text = ShortName(type));
        });
        adds.SelectionChanged += (_, _) =>
        {
            if (showing || grid.DataContext is not FormPropertyRow { Property: { } property } || adds.SelectedItem is not string type)
            {
                return;
            }
            if (!ValueEditors.ChosenByPerson(adds))
            {
                ShowAgain();
                return;
            }
            showing = true;
            adds.SelectedItem = null;
            showing = false;
            Ask(AddItemRequested, (property.Name, type));
        };
        grid.InValue(adds);
        Button picture = new() { [ShownWords.ContentProperty] = FormWords.ChoosePicture, HorizontalAlignment = HorizontalAlignment.Left, IsVisible = false };
        ShownWords.Set(picture, ToolTip.TipProperty, FormWords.PictureTip);
        picture.Click += (_, _) =>
        {
            if (grid.DataContext is FormPropertyRow { Property: { Picture: true } property })
            {
                Ask(PictureRequested, property.Name);
            }
        };
        grid.InValue(picture);
        // An event's handler is typed over a list of those it may have, the one a double click makes first.
        ToolDropDown handlers = new() { IsEditable = true, HorizontalAlignment = HorizontalAlignment.Stretch, MaxDropDownHeight = 320, IsVisible = false };
        ReusedRows.Use(handlers, () =>
        {
            TextBlock handler = new() { Classes = { StyleClasses.Code }, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
            return handler.Showing<string>(name => handler.Text = name);
        });
        grid.InValue(handlers);
        handlers.DropDownClosed += (_, _) =>
        {
            // One taken from the list is chosen as it closes; closed otherwise, the field keeps what is typed.
            if (!showing && grid.DataContext is FormPropertyRow { Event: not null } hooked && typed.Name == hooked.Name && handlers.SelectedItem is string picked && picked == handlers.Text)
            {
                typed.Enter();
                ListKeys.Hold(list);
            }
            else if (!showing)
            {
                typed.LeaveOnceLeft(handlers);
            }
        };
        handlers.LostFocus += (_, _) => typed.LeaveOnceLeft(handlers);
        handlers.AddHandler(KeyDownEvent, (_, e) =>
        {
            if (grid.DataContext is not FormPropertyRow shown || e.Key is not (Key.Enter or Key.Escape))
            {
                return;
            }
            e.Handled = true;
            // Enter, which closes an open list on what the field holds, takes that, where the list closing has not.
            if (e.Key == Key.Enter && typed.Name == shown.Name)
            {
                typed.Enter();
            }
            else if (e.Key == Key.Escape)
            {
                typed.Stop();
            }
            ListKeys.Hold(list);
        }, Avalonia.Interactivity.RoutingStrategies.Tunnel, handledEventsToo: true);
        grid.Tag = (Control[])[.. editors.All, items, adds, picture];
        typed.InBox(grid);
        Refreshed += () =>
        {
            if (grid.DataContext is FormPropertyRow shown)
            {
                Show(shown);
            }
        };
        return grid.Showing<FormPropertyRow>(Show);

        void Show(FormPropertyRow row)
        {
            showing = true;
            chevron.Expands = row.Expands;
            chevron.IsOpen = row.IsExpanded;
            grid.Named.Margin = ListRow.Indent(row.Depth);
            grid.Label.Text = row.Shown;
            grid.Label.Classes.Set(StyleClasses.Strong, row.Property?.Set == true || row.Event is { Handler: not null } or { Differs: true });
            string text = row.Property?.Text ?? row.Event?.Handler ?? string.Empty;
            bool differs = row.Property is { Differs: true } || row.Event is { Differs: true };
            ShownWords.Set(grid.Value, TextBlock.TextProperty, differs ? FormWords.Differs : Words.Verbatim(text));
            ShownWords.Set(grid.Box, TextBox.PlaceholderTextProperty, differs ? FormWords.Differs : null);
            ShownWords.Set(grid, ToolTip.TipProperty, differs ? FormWords.DiffersTip : null);
            // An event with no handler says how one is made, where one that has it says what kind of event it is.
            Words? made = row.Event is { Handler: null, Differs: false } unhooked && Shown is { } design ? FormWords.DoubleClickFor(Words.Verbatim(design.UsualHandler(unhooked))) : null;
            ShownWords.Set(grid.Label, ToolTip.TipProperty, (row.Property?.Description ?? row.Event?.Description) is { } described ? Words.Verbatim(described) : null);
            ShownWords.Set(grid.Value, ToolTip.TipProperty, text.Length > 0 ? Words.Verbatim(text) : null);
            ShownWords.Set(grid.Source, TextBlock.TextProperty, row.Property is { Drawn: { } drawn } ? FormWords.DrawnAt(Words.Verbatim(drawn))
                : made ?? Words.Verbatim(row.Property is { } property ? $"{property.Category} · {property.Type}" : row.Event!.Category));
            ShownWords.Set(grid.Source, ToolTip.TipProperty, made is not null ? made : row.Property is not { Drawn: not null } sized ? null : sized.DrawnByLayout ? FormWords.DrawnByLayout : FormWords.DrawnByScale);
            bool opened = typed.Name == row.Name;
            bool edited = editors.Show(!opened && row.Property is { ReadOnly: false } given
                ? new EditedValue(given.Name, given.Text) { Choices = given.Exclusive ? given.Choices : null, Flags = given.Flags, Argb = given.Argb, Differs = given.Differs, Held = given.Held } : null);
            bool lined = !opened && row.Property is { Lines: not null };
            items.IsVisible = lined;
            bool adding = !opened && row.Property is { Adds.Count: > 0 };
            if (adding)
            {
                adds.ItemsSource = FormKinds.UsualFirst(Shown?.Components.FirstOrDefault(c => c.Field == Shown.Inspected)?.Items?.Usual, row.Property!.Adds!);
                adds.SelectedItem = null;
            }
            adds.IsVisible = adding;
            bool pictured = !opened && row.Property is { Picture: true };
            picture.IsVisible = pictured;
            bool handling = opened && row.Event is not null;
            if (handling && !handlers.IsVisible)
            {
                IReadOnlyList<string> offered = Shown?.HandlersOf(row.Event!) ?? [];
                handlers.ItemsSource = offered;
                handlers.SelectedItem = null;
                handlers.Text = text;
                string? was = handlers.Text;
                UiThread.Post(() =>
                {
                    if (handlers.GetVisualDescendants().OfType<TextBox>().FirstOrDefault() is { } field && field.Focus())
                    {
                        field.SelectAll();
                        typed.Hold(row, handlers, was, () => handlers.Text);
                        handlers.IsDropDownOpen = handlers.IsVisible && offered.Count > 1;
                    }
                });
            }
            else if (!handling && handlers.IsVisible)
            {
                handlers.IsDropDownOpen = false;
            }
            handlers.IsVisible = handling;
            typed.ShowBox(grid, row, text, opened && !handling);
            grid.Value.IsVisible = !opened && !edited && !lined && !adding && !pictured;
            grid.SplitFor(editor: opened || edited || lined || adding || pictured);
            grid.Value.Classes.Set(StyleClasses.Muted, row.Property is { ReadOnly: true } || differs);
            showing = false;
        }
    }

    /// <summary>Each row's own value shown over its lists again once a selection that settled on another row's has been told.</summary>
    private void ShowAgain() => UiThread.Post(() => Refreshed?.Invoke());

    /// <summary>A list of words' items edited as text in a popup over its row's button, the lines given written as the list.</summary>
    private void EditItems(Control from, DesignProperty property, IReadOnlyList<string> lines)
    {
        ItemsPopup popup = new(property.Name, lines);
        IReadOnlyList<string>? whose = Shown?.InspectedTogether;
        popup.Chosen += (_, given) =>
        {
            EditingItems = null;
            closePopup();
            if (given is not null && whose is not null && Shown?.InspectedTogether.SequenceEqual(whose) == true)
            {
                Ask(ItemsRequested, (property.Name, given));
            }
        };
        EditingItems = popup;
        showPopup(popup, from);
    }

    /// <summary>A type's name alone, without its namespace or assembly.</summary>
    private static string ShortName(string type)
    {
        string full = type.Split(',')[0];
        return full[(full.LastIndexOfAny(['.', '+']) + 1)..];
    }

    /// <summary>The colour picker over a colour's swatch: the one chosen written as its red, green and blue (and alpha where
    /// it is not opaque), as the type converter reads a colour.</summary>
    private void Pick(Control from, EditedValue property, uint argb)
    {
        Argb start = new((byte)(argb >> 24), (byte)(argb >> 16), (byte)(argb >> 8), (byte)argb);
        ColourPicker picker = new(start);
        IReadOnlyList<string>? whose = Shown?.InspectedTogether;
        picker.Chosen += (_, chosen) =>
        {
            closePopup();
            if (chosen is { } taken && whose is not null && Shown?.InspectedTogether.SequenceEqual(whose) == true)
            {
                string text = taken.A == 255
                    ? string.Create(CultureInfo.InvariantCulture, $"{taken.R}{Separator} {taken.G}{Separator} {taken.B}")
                    : string.Create(CultureInfo.InvariantCulture, $"{taken.A}{Separator} {taken.R}{Separator} {taken.G}{Separator} {taken.B}");
                Ask(SetRequested, (property.Name, text));
            }
        };
        showPopup(picker, from);
    }

    /// <summary>The list separator a colour's channels are written apart with, as its converter reads them in the person's culture.</summary>
    private static string Separator => CultureInfo.CurrentCulture.TextInfo.ListSeparator;
}
