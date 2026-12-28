using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Shapes;
using Avalonia.Layout;
using Avalonia.Media;
using Passenger.App.Run;
using Passenger.Core;
using Passenger.Editor;

namespace Passenger.App;

/// <summary>Every icon button, made here: a toolbar's (a tool window's, a diff's, a dialog's list's, the title bar's), a
/// control-high square with its icon at the one size every icon has, or a glyph a step smaller (<see cref="Glyph"/>), its
/// tip, its name for a screen reader, and what a click does; and the smaller one inside a chip, a field or a tab
/// (<see cref="Small"/>).
/// A tool window's never takes the keys from what it acts on, so the list or editor beside it keeps them. One call per
/// button, so every bar's buttons are alike; one that runs one of the window's actions is made by the overload that
/// takes it, or bound by <see cref="ActionButtons"/>. UiRulesTests fails an icon button styled anywhere else.</summary>
public static class ToolButtons
{
    public static Button Of(string icon, Words tip, Action? run = null) => Clicks(Made(new Button(), Icon(icon), tip), run);

    /// <summary>A toolbar button whose mark is drawn otherwise than one icon of the theme's (two over each other, one
    /// turned, a change's own arrow), at the size an icon is.</summary>
    public static Button Of(Control mark, Words tip, Action? run = null) => Clicks(Made(new Button(), mark, tip), run);

    /// <summary>A toolbar button whose icon is drawn in a colour of its own (<paramref name="colour"/>, a token's key): a
    /// run's, Hot Reload's.</summary>
    public static Button Coloured(string icon, string colour, Words tip, Action? run = null) => Of(Painted(icon, colour), tip, run);

    /// <summary>A toolbar button whose mark is a glyph, a step smaller than an icon: a × that closes or removes what it
    /// stands beside (a row's, the find bar's), a tool window header's own Options and Hide.</summary>
    public static Button Glyph(string glyph, Words tip, Action? run = null) => Clicks(Made(new Button(), GlyphOf(glyph), tip), run);

    /// <summary>A glyph's button no larger than its square, inside what it acts on: a chip's × that clears it, a field's
    /// + that opens its menu, a tab's pin and ×. It keeps the keys' reach a plain button has; one inside a field that takes
    /// every key is made unfocusable there.</summary>
    public static Button Small(string glyph, Words tip, Action? run = null)
    {
        Button button = new() { Classes = { StyleClasses.Small }, Content = RowIcon.Glyph(glyph) };
        return Clicks(Tip(button, tip), run);
    }

    /// <summary>A small button whose glyph its owner colours, on a ground that isn't the theme's (a form's design's), which leaves
    /// the keys where they are.</summary>
    public static Button Small(Avalonia.Controls.Shapes.Path glyph, Words tip, Action run) =>
        Clicks(Tip(new Button { Classes = { StyleClasses.Small }, Content = glyph, Focusable = false }, tip), run);

    /// <summary>A glyph's button that asks for one of the window's actions, its tip naming the action's keys, the keys left
    /// where they are: the gutter's mark of fixes at the caret's line, whose icon says which it has.</summary>
    public static Button Small(string action, RowIcon icon, Words tip, Action<string> request)
    {
        Button button = new() { Classes = { StyleClasses.Small }, Content = icon, Focusable = false };
        return Asking(Clicks(button, () => request(action)), action, tip);
    }

    /// <summary>Makes a button declared elsewhere (a window's XAML, one of a kind of its own that opens its menu) a
    /// toolbar's icon button, <paramref name="mark"/> a class its icon takes (the title bar's Run in its own colour).
    /// <paramref name="keys"/> keeps it where Tab reaches it, as a bar the keys go through has its buttons (the title
    /// bar's, the find bar's); a tool window's leaves the keys with what it acts on.</summary>
    public static T Give<T>(T button, string icon, Words tip, bool keys = false, bool glyph = false, [IdentifierOf(typeof(StyleClasses))] string? mark = null)
        where T : Button
    {
        Control shown = glyph ? GlyphOf(icon) : Icon(icon);
        if (mark is not null)
        {
            shown.Classes.Add(mark);
        }
        return Give(button, shown, tip, keys);
    }

    /// <summary>Makes a button the toolbar's icon button with a mark drawn otherwise than one icon of the theme's, kept
    /// where Tab reaches it for <paramref name="keys"/> (a page's, which the keys go through).</summary>
    public static T Give<T>(T button, Control mark, Words tip, bool keys = false)
        where T : Button
    {
        Made(button, mark, tip);
        button.Focusable = keys;
        return button;
    }

    /// <summary>Has an icon button show another icon, its place, its colour and what is over it (a ring, a dot) as they were, and
    /// where it has a word, <paramref name="word"/>.</summary>
    public static void Draw(Button button, string icon, Words word)
    {
        Control? mark = button.Content as Control;
        if (mark is WordedIcon worded)
        {
            worded.Say(word);
            mark = worded.Icon;
        }
        if ((mark is Panel { Children: [Control under, ..] } ? under : mark) is PathIcon drawn)
        {
            drawn.Bind(PathIcon.DataProperty, drawn.GetResourceObservable(icon));
        }
    }

    /// <summary>Gives an icon button a word after its icon, where a bar has the room to say it (the toolbar row's Run, its
    /// search's words), with room for each it says <paramref name="inTurn"/>
    /// (<see cref="Draw"/>); or, with null, its icon alone again; its tip and its name as they were.</summary>
    public static void Word(Button button, Words? word, params Words[] inTurn)
    {
        Control? icon = button.Content is WordedIcon held ? held.Icon : button.Content as Control;
        if (button.Content is WordedIcon before)
        {
            before.Icon = null;
        }
        button.Content = null;
        button.Content = word is null || icon is null ? icon : new WordedIcon(icon, word, inTurn);
        button.Classes.Set(StyleClasses.Worded, word is not null);
    }

    /// <summary>A button that asks for one of the window's actions its view's way (<paramref name="request"/>, given the
    /// action): named by the action, its tip naming the action's keys as the keymap in force has them
    /// (<see cref="ActionTips"/>), and marked so the window shows the action's work on it (<see cref="ActionButtons.ShowMarked"/>).</summary>
    public static Button Of(string action, string icon, Words tip, Action<string> request) => Asking(Of(icon, tip, () => request(action)), action, tip);

    /// <summary>A button that asks for what one that starts, ends or holds a program does (<see cref="ProgramButton"/>).</summary>
    public static Button Of(ProgramButton button, Action<string> request) => Of(button.Action, button.Icon, button.Said, request);

    /// <summary>A button that asks for one of the window's actions as <see cref="Of(string, string, Words, Action{string})"/>
    /// makes one, its icon drawn in a colour of its own (<paramref name="colour"/>, a token's key): Apply Hot Reload Changes'.</summary>
    public static Button Coloured(string action, string icon, string colour, Words tip, Action<string> request) =>
        Asking(Coloured(icon, colour, tip, () => request(action)), action, tip);

    /// <summary>A button that asks for one of the window's actions as <see cref="Of(string, string, Words, Action{string})"/>
    /// makes one, pressed in while what the action turns on is on, as its view shows it.</summary>
    public static ToggleButton Toggle(string action, string icon, Words tip, Action<string> request)
    {
        ToggleButton toggle = Toggle(icon, tip);
        toggle.Click += (_, _) => request(action);
        Asking(toggle, action, tip);
        return toggle;
    }

    /// <summary>Names a button by the action it asks for, its tip naming the action's keys, marked for the action's work.</summary>
    private static Button Asking(Button button, string action, Words tip)
    {
        button.Name = action;
        ActionTips.Set(button, action, tip);
        ActionButtons.Mark(button, action);
        return button;
    }

    /// <summary>Makes an action's button able to show that work waits for its action (<see cref="Waiting"/>): an editor tab's
    /// dot of unsaved changes at its icon's corner, which shows only then.</summary>
    public static T Waits<T>(T button)
        where T : Button
    {
        Control mark = (Control)button.Content!;
        button.Content = null;
        button.Content = new Panel { Children = { mark, new Ellipse { Classes = { StyleClasses.Modified }, Width = WaitingDot, Height = WaitingDot } } };
        return button;
    }

    /// <summary>Shows on a button made able to (<see cref="Waits"/>) that work waits for its action, or that none does: its
    /// dot, and <paramref name="waiting"/> under its tip's words and for a screen reader; null takes them away.</summary>
    public static void Waiting(Button button, Words? waiting)
    {
        button.Classes.Set(StyleClasses.Waiting, waiting is not null);
        ActionTips.About(button, waiting);
        ShownWords.Set(button, AutomationProperties.HelpTextProperty, waiting);
    }

    /// <summary>How wide and high the dot of work waiting is.</summary>
    private const double WaitingDot = 6;

    /// <summary>A list's filter for one kind of its rows (a test's outcome, a problem's severity): the kind's icon in its
    /// colour and how many rows are of it, pressed while the kind is chosen; <paramref name="count"/> is the count's words.</summary>
    public static ToggleButton Counted(string icon, string brush, Words tip, out TextBlock count)
    {
        PathIcon mark = Painted(icon, brush);
        count = new TextBlock { VerticalAlignment = VerticalAlignment.Center, Classes = { StyleClasses.Count } };
        ToggleButton button = new()
        {
            Classes = { StyleClasses.Outcome },
            Focusable = false,
            Content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = Gaps.Tight, Children = { mark, count } },
        };
        return Tip(button, tip);
    }

    /// <summary>An icon drawn in a token's colour.</summary>
    private static PathIcon Painted(string icon, string colour)
    {
        PathIcon mark = Icon(icon);
        mark.Bind(PathIcon.ForegroundProperty, mark.GetResourceObservable(colour));
        return mark;
    }

    /// <summary>A toolbar's button that stays pressed while what it turns on is on (Mute Breakpoints, Select Element).</summary>
    public static ToggleButton Toggle(string icon, Words tip) => Made(new ToggleButton(), Icon(icon), tip);

    /// <summary>Gives a button with no words on it its tip, and those words as the name a screen reader says for it; with
    /// <paramref name="keys"/>, the keys that do the same, which the tip names after its words as every tip does.</summary>
    public static T Tip<T>(T button, Words tip, Words? keys = null)
        where T : Control
    {
        ShownWords.Set(button, ToolTip.TipProperty, keys is null ? tip : SharedWords.WithKeys(tip, keys));
        ShownWords.Set(button, AutomationProperties.NameProperty, tip);
        return button;
    }

    /// <summary>Greys a button (or a choice that greys as one does: a check box, a drop-down) while it can't act, its tip
    /// saying why: after an icon's <paramref name="tip"/> (its keys kept) or name, as a refusal follows what it stopped
    /// ("Delete: main is checked out"), or alone on one of words, which names itself; null gives it back its tip while it can
    /// act, else its name alone. A screen reader names it as before. UiRulesTests fails a control greyed with why by hand.</summary>
    public static void Grey(Control button, Words? why, Words? tip = null)
    {
        Words? name = ShownWords.Of(button, AutomationProperties.NameProperty) ?? AutomationProperties.GetName(button);
        button.IsEnabled = why is null;
        button.SetValue(WhyGreyedProperty, why);
        ShownWords.Set(button, ToolTip.TipProperty, why is null ? tip ?? name : name is null ? why : SharedWords.Refused(tip ?? name, why));
    }

    /// <summary>An action's tip said again (another keymap, another language) as <see cref="Grey"/> left it: after why the
    /// control is greyed, while it is.</summary>
    public static Words? Refusing(Control button, Words? tip) =>
        button.GetValue(WhyGreyedProperty) is { } why && !button.IsEnabled ? tip is null ? why : SharedWords.Refused(tip, why) : tip;

    /// <summary>Why <see cref="Grey"/> greyed a control, null while it acts.</summary>
    public static Words? WhyGreyed(Control button) => button.IsEnabled ? null : button.GetValue(WhyGreyedProperty);

    private static readonly AttachedProperty<Words?> WhyGreyedProperty = AvaloniaProperty.RegisterAttached<Control, Words?>("WhyGreyed", typeof(ToolButtons));

    private static T Made<T>(T button, Control mark, Words tip)
        where T : Button
    {
        button.Classes.Add(StyleClasses.Tool);
        button.Content = mark;
        button.Focusable = false;
        return Tip(button, tip);
    }

    private static T Clicks<T>(T button, Action? run)
        where T : Button
    {
        if (run is not null)
        {
            button.Click += (_, _) => run();
        }
        return button;
    }

    private static PathIcon Icon(string key)
    {
        PathIcon icon = new();
        icon.Bind(PathIcon.DataProperty, icon.GetResourceObservable(key));
        return icon;
    }

    private static PathIcon GlyphOf(string key)
    {
        PathIcon glyph = Icon(key);
        glyph.Classes.Add(StyleClasses.Small);
        return glyph;
    }
}

/// <summary>An icon button's icon with a word after it, which ends in an ellipsis where the button is narrower
/// (<see cref="ToolButtons.Word"/>); of several it says in turn, the button as wide as the widest, so it never moves what is
/// beside it.</summary>
public sealed class WordedIcon : DockPanel
{
    private readonly Decorator holder = new() { [DockProperty] = Dock.Left, VerticalAlignment = VerticalAlignment.Center };

    private readonly TextBlock[] said;

    public WordedIcon(Control icon, Words word, IReadOnlyList<Words> inTurn)
    {
        holder.Child = icon;
        Children.Add(holder);
        said = [.. (inTurn.Count > 0 ? inTurn : [word]).Select(each => new TextBlock
        {
            [ShownWords.TextProperty] = each, Margin = new Thickness(Gaps.Small, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis,
        })];
        Panel over = new();
        over.Children.AddRange(said);
        Children.Add(over);
        Say(word);
    }

    /// <summary>Shows one of its words, the others only keeping their room.</summary>
    public void Say(Words word)
    {
        foreach (TextBlock each in said)
        {
            bool shown = said.Length == 1 || Equals(ShownWords.Of(each, TextBlock.TextProperty), word);
            each.Opacity = shown ? 1 : 0;
            AutomationProperties.SetAccessibilityView(each, shown ? AccessibilityView.Default : AccessibilityView.Raw);
        }
    }

    /// <summary>The icon, or the ring round it while its action works (<see cref="ActionButtons.Ring"/>).</summary>
    public Control? Icon
    {
        get => holder.Child;
        set => holder.Child = value;
    }

    /// <summary>Styled as the panel it is.</summary>
    protected override Type StyleKeyOverride => typeof(DockPanel);
}

/// <summary>Words of less weight beside what a row or a page says (a count, a hint, where something is): the muted
/// text's colour, centred in its row, ending in an ellipsis where it has no room. Its page sets what it needs beyond that
/// (a width, a margin, a caption's smaller size).</summary>
public static class MutedText
{
    public static TextBlock Of(Words text) =>
        new() { Classes = { StyleClasses.Muted }, [ShownWords.TextProperty] = text, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };

    /// <summary>A muted note that wraps to its column, as a page's explanations do (<see cref="WrappingWords"/>).</summary>
    public static TextBlock Wrapped(Words text) =>
        new WrappingWords { Classes = { StyleClasses.Muted }, [ShownWords.TextProperty] = text, VerticalAlignment = VerticalAlignment.Center };

    /// <summary>A muted note at the caption's step: a field's note, a row's detail.</summary>
    public static TextBlock Caption(Words text)
    {
        TextBlock note = Of(text);
        note.Classes.Add(StyleClasses.Caption);
        return note;
    }

    /// <summary>A muted note at the caption's step that wraps to its column, as a field's note under it does.</summary>
    public static TextBlock CaptionWrapped(Words text)
    {
        TextBlock note = Wrapped(text);
        note.Classes.Add(StyleClasses.Caption);
        return note;
    }

    /// <summary>What a list or a page of rows comes to (coverage's shares, the bytes shown, a table's page and its changes),
    /// said at its top under its bars, wrapping in a narrow window: every such summary stands there, never at the foot,
    /// where the status bar tells what work came to. Hidden while it says nothing.</summary>
    public static TextBlock Summary()
    {
        TextBlock summary = CaptionWrapped(Words.Verbatim(string.Empty));
        summary.Margin = new Avalonia.Thickness(Gaps.Normal, Gaps.Small);
        summary.IsVisible = false;
        DockPanel.SetDock(summary, Dock.Top);
        return summary;
    }

    /// <summary>Says a summary made by <see cref="Summary"/>, or hides it for null.</summary>
    public static void Say(TextBlock summary, Words? said)
    {
        ShownWords.Set(summary, TextBlock.TextProperty, said);
        summary.IsVisible = said is { Shown.Length: > 0 };
    }
}
