using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Workspace.WinForms;

namespace Passenger.App.WinForms;

/// <summary>A form's menus, tool bars and status bars written on the form: a chosen strip has room after its last item, a
/// chosen menu item its menu open under it with an empty last row, where a text and Enter make the next item and a hyphen a
/// separator. The room is Windows Forms' own, the text typed in its colours and font. It has the keys while it shows, so an
/// input method's first letter is its; empty, it lets the arrows walk the items, F2 type a chosen one's text over and Delete
/// take it out. What is typed and left is made, as a table's cell left is written: only Escape drops it. The menus are laid
/// over the form within what the pane shows of it.</summary>
public sealed partial class FormDesignPane
{
    /// <summary>The room at a field's end for the arrow that lists the other kinds of item, and for the caret.</summary>
    private const double ArrowRoom = 18;

    private readonly Canvas menus = new();
    private readonly List<ScrollViewer> opened = [];
    private readonly TextBox entry = new() { Classes = { StyleClasses.OnForm }, IsVisible = false };

    /// <summary>The form's ground under the field where it lies over a text already there.</summary>
    private readonly Border under = new() { IsHitTestVisible = false, IsVisible = false };

    /// <summary>The line round the field while it has the keys, square as a chosen item's.</summary>
    private readonly Border typing = new() { BorderThickness = new Thickness(OutlineWidth), IsHitTestVisible = false, IsVisible = false };

    /// <summary>The arrow of the other kinds, filled and small as the menu's own.</summary>
    private readonly Avalonia.Controls.Shapes.Path more = new() { Data = Geometry.Parse("M0,0 L7,0 L3.5,4 Z"), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
    private Button kinds = null!;

    /// <summary>What the text in the field is for: the strip or menu a new item goes in with where it keeps its items, or the item
    /// whose text is typed over (none kept); none while nothing is typed.</summary>
    private (string Owner, DesignItems? Items)? meant;

    /// <summary>The strip or menu the field was typed in since it was chosen, where Backspace pressed once too often takes nothing out.</summary>
    private string? typedIn;

    /// <summary>Whether another kind is being chosen for what is typed, which the field keeps meanwhile.</summary>
    private bool choosing;

    /// <summary>The item whose text is typed over, by its field, while one's is.</summary>
    private string? renaming;

    /// <summary>What was typed and is yet to be made, in turn: an item typed while the one before it is made waits for it, and
    /// where that one couldn't be made, until it is made or given up.</summary>
    private readonly List<(DesignEdit Edit, string Keeps)> typedAhead = [];

    /// <summary>The making of what was typed, whether all of it was made.</summary>
    private Task<bool> making = Task.FromResult(true);

    /// <summary>The text that couldn't be made, back in the field, the reason said: Enter tries it again, leaving it gives it up.</summary>
    private string? refused;

    /// <summary>Makes an edit typed on a strip, the component of that field chosen after it; whether it was made.</summary>
    public Func<DesignEdit, string, Task<bool>>? Typed { get; set; }

    /// <summary>Another kind of item is asked for the strip or menu typed in, beside the control given.</summary>
    public event EventHandler<Control>? KindsRequested;

    /// <summary>The field an item is typed in, while it shows.</summary>
    public TextBox? Field => entry.IsVisible ? entry : null;

    /// <summary>Whether words are being typed on the form, whose keys are theirs and none of the design's.</summary>
    public bool Typing => entry.IsVisible && entry.IsKeyboardFocusWithin && (entry.Text is { Length: > 0 } || renaming is not null);

    /// <summary>The menus open, by the item or context menu whose each is.</summary>
    public IReadOnlyList<string> Opened => [.. opened.Where(o => o.IsVisible).Select(o => (string)o.Tag!)];

    private Canvas MakeStrips(Action<string> request)
    {
        ShownWords.Set(entry, TextBox.PlaceholderTextProperty, FormWords.TypeHere);
        kinds = ToolButtons.Small(more, FormWords.OtherKinds, () =>
        {
            choosing = true;
            KindsRequested?.Invoke(this, entry);
        });
        entry.InnerRightContent = kinds;
        entry.AddHandler(KeyDownEvent, (_, e) => OnFieldKey(e, request), RoutingStrategies.Tunnel);
        TypedText.Hear(entry, () =>
        {
            Mean();
            if (string.IsNullOrEmpty(entry.Text))
            {
                GiveUp();
            }
            ShowStrips();
        });
        entry.GotFocus += (_, _) =>
        {
            choosing = false;
            ShowStrips();
        };
        // Told once the press that took the keys has chosen what it chooses.
        entry.LostFocus += (_, _) => UiThread.Post(() =>
        {
            if (!entry.IsKeyboardFocusWithin && !choosing)
            {
                Leave(Chosen?.Field);
                ShowStrips();
            }
        });
        entry.PointerEntered += (_, _) => ShowArrow();
        entry.PointerExited += (_, _) => ShowArrow();
        menus.Children.Add(under);
        menus.Children.Add(entry);
        menus.Children.Add(typing);
        // The line's colour is the theme's accent, by the ground it lies on.
        Tokens.Follow(this, ShowStrips);
        return menus;
    }

    private void ShowArrow() => kinds.IsVisible = renaming is null && (entry.IsKeyboardFocusWithin || entry.IsPointerOver || choosing);

    private void Mean()
    {
        meant = renaming is { } item ? (item, null) : string.IsNullOrEmpty(entry.Text) || Chosen is not { Items: { } items } owner ? null : (owner.Field, items);
        typedIn = meant?.Owner ?? typedIn;
    }

    /// <summary>What is typed on the form, and the Tab order being given, made now, as by a press elsewhere, for what is asked next to find it in the code:
    /// whether all of it was, each reason said; null where nothing waits to be made, a text refused before no longer.</summary>
    public Task<bool>? TakeTyped()
    {
        // Read from the field, whose word of the last key may still be on its way.
        if (entry.IsVisible && (renaming is not null || entry.Text is { Length: > 0 } typed && typed != refused))
        {
            Mean();
            Leave(Chosen?.Field);
            ShowStrips();
        }
        if (ordering is not null)
        {
            EndOrdering();
        }
        if (refused is null)
        {
            MakeNext();
        }
        return making.IsCompleted ? null : making;
    }

    /// <summary>Lets go of a text that couldn't be made; those typed after it are made.</summary>
    private void GiveUp()
    {
        if (refused is not null)
        {
            refused = null;
            MakeNext();
        }
    }

    /// <summary>What is typed and not entered, made as it is left, <paramref name="chosen"/> chosen after it: typed words are
    /// never lost by a press elsewhere, and one step of Undo takes them back. One refused before is made only as Enter asks it
    /// <paramref name="again"/>.</summary>
    private void Leave(string? chosen, bool again = false)
    {
        if (meant is not var (owner, items))
        {
            renaming = null;
            return;
        }
        string text = entry.Text ?? string.Empty;
        bool over = renaming is not null;
        (meant, renaming) = (null, null);
        TypedText.Set(entry, string.Empty);
        if (text == refused && !again)
        {
            GiveUp();
        }
        else if (over ? BoxOf(owner)?.Text is { } was && was != text : text.Trim().Length > 0)
        {
            Make(owner, items, text, chosen ?? owner);
        }
    }

    /// <summary>Asks for an item of a text in a strip or a menu, a hyphen a separator, or an item's text typed over.</summary>
    private void Make(string owner, DesignItems? items, string text, string keeps)
    {
        bool separates = text.Trim() == "-";
        Send(items is null ? new DesignEdit(DesignEditKinds.Set) { Components = [owner], Member = "Text", Text = text }
            : new DesignEdit(DesignEditKinds.AddItem) { Components = [owner], Member = items.Collection, Type = separates ? Separator : items.Usual, Text = separates ? null : text }, keeps);
    }

    /// <summary>The keys given to the field where it shows, else to the design.</summary>
    private void TakeKeys()
    {
        if (entry.IsVisible)
        {
            entry.Focus();
        }
        else
        {
            Focus();
        }
    }

    private DesignedBox? BoxOf(string? named) => named is null ? null : design.Components.FirstOrDefault(c => c.Field == named);

    /// <summary>The items of a strip or a menu, in their order.</summary>
    private List<DesignedBox> ItemsOf(string owner) => [.. design.Components.Where(c => c.Parent == owner && c.Place is not null).OrderBy(c => c.Place)];

    /// <summary>The strip or menu item a component is an item of; null for none.</summary>
    private DesignedBox? StripOf(DesignedBox? item) => item is { Place: not null } && BoxOf(item.Parent) is { Items: not null } strip ? strip : null;

    /// <summary>The menus open for what is chosen, and the field where it takes an item or its text is typed over.</summary>
    private void ShowStrips()
    {
        if (Chosen is { } now && meant is var (owner, _) && owner != now.Field)
        {
            Leave(now.Field);
        }
        typedIn = typedIn == Chosen?.Field ? typedIn : null;
        HashSet<string> path = [];
        for (DesignedBox? at = Chosen; at is not null; at = StripOf(at))
        {
            path.Add(at.Field);
        }
        List<(DesignMenu Menu, Bitmap Picture)> open = design.Frame is null || ordering is not null ? [] : [.. design.Menus.Where(m => path.Contains(m.Menu.Owner))];
        while (opened.Count < open.Count)
        {
            ScrollViewer made = new() { HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled };
            made.AddHandler(PointerPressedEvent, OnMenuPressed);
            made.DoubleTapped += OnMenuDoubleTapped;
            opened.Add(made);
            menus.Children.Insert(menus.Children.IndexOf(under), made);
        }
        bool takes = Chosen is { Items: not null } && beside.Count == 0 && ordering is null && design.WhyNotAdded is null && design.Frame is not null;
        // Laid out for what was chosen before, it is shown once the drawing of what is chosen now has come; it has the keys at once.
        DesignField? field = (renaming is not null ? design.Over : takes ? design.Next : null) is { } laid && laid.Owner == Chosen?.Field ? laid : null;
        double wide = field is null ? 0 : Math.Max(field.At.Width, field.Text.X + FormsLook.Width(TextOf(), field.Look) + ArrowRoom);
        Rect shown = new(room.TranslatePoint(default, image) ?? default, room.Viewport);
        Rect? place = field is null ? null : new Rect(field.At.X, field.At.Y, wide, field.At.Height);
        Rect? last = null;
        for (int i = 0; i < opened.Count; i++)
        {
            ScrollViewer view = opened[i];
            view.IsVisible = i < open.Count;
            if (!view.IsVisible)
            {
                (view.Tag, view.Content, view.DataContext) = (null, null, null);
                continue;
            }
            (DesignMenu menu, Bitmap picture) = open[i];
            bool typedIn = field is not null && (renaming is null ? menu.Owner == field.Owner : menu.Items.Any(r => r.Field == field.Owner));
            double wider = typedIn ? wide - field!.At.Width : 0;
            Rect at = PlacedIn(shown, From(menu.Owner, i == 0 ? null : (open[i - 1].Menu, last!.Value)), new Size(menu.Width + wider, menu.Height), last);
            DesignBounds? marked = menu.Items.FirstOrDefault(r => path.Contains(r.Field))?.At;
            Show(view, menu, picture, wider, marked, field?.Look.Ground, at);
            if (typedIn)
            {
                // Its last row, which the field is in, is in sight at the foot of a menu taller than there is room.
                double scrolled = renaming is null ? menu.Height - at.Height : view.Offset.Y;
                view.Offset = new Vector(0, scrolled);
                place = new Rect(at.X + field!.At.X, at.Y + field.At.Y - scrolled, wide, field.At.Height);
            }
            last = at;
        }
        bool had = entry.IsKeyboardFocusWithin;
        bool appears = !entry.IsVisible && (takes || renaming is not null) && IsFocused;
        entry.IsVisible = takes || renaming is not null;
        if (!entry.IsVisible)
        {
            (typing.IsVisible, under.IsVisible) = (false, false);
            if (had)
            {
                Focus();
            }
            return;
        }
        ShownWords.Set(entry, AutomationProperties.NameProperty, FormWords.NewItemOf(Words.Verbatim(Chosen!.Field)));
        entry.Opacity = field is null ? 0 : 1;
        entry.IsHitTestVisible = field is not null;
        typing.IsVisible = field is not null && entry.IsKeyboardFocusWithin;
        under.IsVisible = false;
        ShowArrow();
        if (field is not null && place is { } where)
        {
            // On a strip with no room left, over the items before it.
            bool over = where.Right > shown.Right;
            where = over ? where.WithX(Math.Max(shown.X, shown.Right - where.Width)) : where;
            IBrush line = FormsLook.Brush(LineOn(field.Look.Ground));
            FormsLook.Give(entry, field, line);
            (under.IsVisible, under.Background) = (over || renaming is not null, FormsLook.Brush(field.Look.Ground));
            (more.Fill, typing.BorderBrush) = (entry.Foreground, line);
            foreach (Control laidOver in (Control[])[under, entry, typing])
            {
                Canvas.SetLeft(laidOver, where.X);
                Canvas.SetTop(laidOver, where.Y);
                laidOver.Width = where.Width;
                laidOver.Height = where.Height;
            }
        }
        if (appears)
        {
            entry.Focus();
        }
    }

    /// <summary>What marks a place on a ground of the form's: the theme's accent, where it shows there.</summary>
    private uint LineOn(uint ground) => FormsLook.Line(Tokens.Find(this, TokenKeys.Accent), ground);

    /// <summary>What is typed, or what the empty field says.</summary>
    private string TextOf() => string.IsNullOrEmpty(entry.Text) ? entry.PlaceholderText ?? string.Empty : entry.Text;

    /// <summary>The corner a menu opens at: a strip's item's lower one, beside an item of another menu, a context menu's the
    /// form's client area's.</summary>
    private Point From(string owner, (DesignMenu Menu, Rect At)? before)
    {
        if (before is var (menu, at))
        {
            return new Point(at.Right, at.Y + (menu.Items.FirstOrDefault(i => i.Field == owner)?.At.Y ?? 0));
        }
        return BoxOf(owner) is { Width: > 0 } item ? new Point(item.X, item.Y + item.Height) : BoxOf(string.Empty) is { } form ? new Point(form.ClientX ?? 0, form.ClientY ?? 0) : default;
    }

    /// <summary>A menu's place, kept within what the pane shows: one past the right opened to the left of the menu it comes from,
    /// one past the foot moved up, one taller than there is room as high as the room, its rows scrolled.</summary>
    private static Rect PlacedIn(Rect shown, Point from, Size size, Rect? before)
    {
        double x = from.X + size.Width <= shown.Right ? from.X : before is { } menu && menu.X - size.Width >= shown.X ? menu.X - size.Width : Math.Max(shown.X, shown.Right - size.Width);
        double height = Math.Min(size.Height, shown.Height);
        return new Rect(x, Math.Max(shown.Y, Math.Min(from.Y, shown.Bottom - height)), size.Width, height);
    }

    /// <summary>A menu's picture shown at its place, its row chosen, or whose own menu is open, marked; drawn anew only as it changes.</summary>
    private void Show(ScrollViewer view, DesignMenu menu, Bitmap picture, double wider, DesignBounds? marked, uint? ground, Rect at)
    {
        view.Tag = menu.Owner;
        uint line = LineOn(ground ?? design.Over?.Look.Ground ?? 0xFFFFFFFF);
        (Bitmap, double, DesignBounds?, uint) now = (picture, wider, marked, line);
        if (!now.Equals(view.DataContext))
        {
            view.DataContext = now;
            view.Content = new MenuPicture(menu, picture, wider, marked, FormsLook.Brush(line));
        }
        Canvas.SetLeft(view, at.X);
        Canvas.SetTop(view, at.Y);
        view.Width = at.Width;
        view.Height = at.Height;
    }

    private DesignedBox? MenuItemAt(object? sender, PointerEventArgs e) => sender is ScrollViewer { Content: MenuPicture drawn, Tag: string owner } && design.Menus.FirstOrDefault(m => m.Menu.Owner == owner).Menu is { } menu
        && e.GetPosition(drawn) is var at && menu.Items.FirstOrDefault(i => at.Y >= i.At.Y && at.Y < i.At.Y + i.At.Height) is { } row ? BoxOf(row.Field) : null;

    private void OnMenuPressed(object? sender, PointerPressedEventArgs e)
    {
        // A press anywhere on a menu is the menu's, never the form's under it.
        e.Handled = true;
        if (MenuItemAt(sender, e) is { } item)
        {
            Picked(item);
        }
    }

    private void OnMenuDoubleTapped(object? sender, TappedEventArgs e)
    {
        e.Handled = true;
        if (Chosen is { DefaultEvent: not null } item && StripOf(item) is not null)
        {
            DefaultEventRequested?.Invoke(this, item);
        }
    }

    private void OnFieldKey(KeyEventArgs e, Action<string> request)
    {
        bool empty = string.IsNullOrEmpty(entry.Text);
        if (e.KeyModifiers != KeyModifiers.None)
        {
            return;
        }
        switch (e.Key)
        {
            case Key.Enter:
                Entered();
                break;
            case Key.Escape when renaming is not null || !empty:
                (meant, renaming) = (null, null);
                TypedText.Set(entry, string.Empty);
                GiveUp();
                ShowStrips();
                TakeKeys();
                break;
            case Key.Escape when BoxOf(Chosen?.Parent) is { } holder:
                Picked(holder);
                break;
            case Key.Back when empty && renaming is null && typedIn == Chosen?.Field:
                break;
            case Key.Delete or Key.Back when empty && renaming is null:
                request(AppActions.FormDelete);
                break;
            case var key when empty && renaming is null && Walked(key):
                break;
            default:
                return;
        }
        e.Handled = true;
    }

    /// <summary>Enter in the field: the item typed made, a hyphen a separator, or the text typed over given; with nothing typed,
    /// done with a menu, whose strip or menu is chosen again.</summary>
    private void Entered()
    {
        Mean();
        if (meant is not null || renaming is not null)
        {
            Leave(Chosen?.Field, again: true);
            ShowStrips();
        }
        else if (StripOf(Chosen) is { } strip)
        {
            Picked(strip);
        }
    }

    private const string Separator = "System.Windows.Forms.ToolStripSeparator";

    /// <summary>An item of a kind chosen from the field's list, of the text typed where there is one.</summary>
    public void AddItem(string type)
    {
        if (Chosen is { Items: { } items } owner)
        {
            string text = entry.Text ?? string.Empty;
            (meant, choosing) = (null, false);
            TypedText.Set(entry, string.Empty);
            Send(new DesignEdit(DesignEditKinds.AddItem) { Components = [owner.Field], Member = items.Collection, Type = type, Text = text.Trim().Length > 0 ? text : null }, owner.Field);
        }
    }

    private void Send(DesignEdit edit, string keeps)
    {
        // One that takes the place of one refused goes before those typed after that one.
        typedAhead.Insert(refused is null ? typedAhead.Count : 0, (edit, keeps));
        refused = null;
        MakeNext();
    }

    private void MakeNext()
    {
        if (making.IsCompleted && typedAhead.Count > 0)
        {
            making = MakeAsync();
            IdeErrors.Observe(making);
        }
    }

    private async Task<bool> MakeAsync()
    {
        bool all = true;
        while (typedAhead is [var next, ..])
        {
            typedAhead.RemoveAt(0);
            if (Typed is not { } make || await make(next.Edit, next.Keeps))
            {
                continue;
            }
            all = false;
            string? text = next.Edit.Kind != DesignEditKinds.AddItem ? null : next.Edit.Type == Separator ? "-" : next.Edit.Text;
            if (text is null)
            {
                continue;
            }
            if (!string.IsNullOrEmpty(entry.Text) || renaming is not null)
            {
                // The field holds another text already, with which this one is tried again.
                typedAhead.Insert(0, next);
                return false;
            }
            // Back in the field of its strip or menu as if typed again, those after it waiting behind it.
            if (Chosen?.Field != next.Edit.Components[0] && BoxOf(next.Edit.Components[0]) is { } owner)
            {
                if (IsKeyboardFocusWithin)
                {
                    Picked(owner);
                }
                else
                {
                    Choose(owner.Field);
                }
            }
            refused = text;
            (entry.Text, entry.CaretIndex) = (text, text.Length);
            return false;
        }
        return all;
    }

    /// <summary>Types the chosen item's text over, in its place; false for what has none.</summary>
    private bool Rename()
    {
        if (Chosen is not { Text: { } text } item || StripOf(item) is null)
        {
            return false;
        }
        renaming = item.Field;
        ShowStrips();
        TypedText.Set(entry, text);
        meant = (item.Field, null);
        entry.Focus();
        entry.SelectAll();
        return true;
    }

    /// <summary>A key that walks a strip's items and menus, or types a chosen one's text over; false for any other, and where
    /// what is chosen is of no strip.</summary>
    private bool Walked(Key key)
    {
        if (Chosen is not { } at || this.beside.Count > 0)
        {
            return false;
        }
        if (StripOf(at) is not { } holder)
        {
            // From a strip's field, or a context menu's, back into its items.
            if (at.Items is null || ItemsOf(at.Field) is not { Count: > 0 } held || key is not (Key.Left or Key.Up or Key.Home))
            {
                return false;
            }
            Picked(key == Key.Home ? held[0] : held[^1]);
            return true;
        }
        if (key == Key.F2 || key == Key.Enter && at.Items is null)
        {
            return Rename();
        }
        bool across = StripOf(holder) is null && holder is { Width: > 0 } && holder.Width >= holder.Height;
        List<DesignedBox> beside = ItemsOf(holder.Field);
        int place = beside.FindIndex(i => i.Field == at.Field);
        (Key back, Key on, Key into, Key outOf) = across ? (Key.Left, Key.Right, Key.Down, Key.Up) : (Key.Up, Key.Down, Key.Right, Key.Left);
        DesignedBox? next = key switch
        {
            _ when key == back => place > 0 ? beside[place - 1] : holder,
            // Past the last item is the field, which its strip or menu shows as it is chosen.
            _ when key == on => place < beside.Count - 1 ? beside[place + 1] : holder,
            _ when key == into => ItemsOf(at.Field).FirstOrDefault(),
            // From the field at a menu's foot up to its last item; from a menu with none, back.
            _ when key == outOf => across ? ItemsOf(at.Field).LastOrDefault() ?? holder : holder,
            _ => null,
        };
        if (next is null)
        {
            return key is Key.Left or Key.Right or Key.Up or Key.Down;
        }
        Picked(next);
        return true;
    }
}
