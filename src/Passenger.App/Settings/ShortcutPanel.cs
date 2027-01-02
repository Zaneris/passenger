using System.Diagnostics;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Passenger.Core;
using Passenger.Editor;

namespace Passenger.App.Settings;

/// <summary>The keyboard shortcut panel of the Keyboard Shortcut dialog and the Find Shortcut popup: a field the first
/// keystroke (or a modifier's double tap) is pressed into, the Second stroke check box, and the second keystroke's field,
/// which takes keys only while the box is checked. The keys go on to the second field once the first holds a keystroke
/// and the box is checked.</summary>
public sealed class ShortcutPanel : StackPanel
{
    public ShortcutPanel(Words secondLabel)
    {
        Spacing = Gaps.Small;
        First = new StrokeField(passesDialogKeys: true);
        Second = new StrokeField(passesDialogKeys: false);
        ToolButtons.Grey(Second, SettingsWords.SecondStrokeOff);
        ShownWords.Set(First, TextBox.PlaceholderTextProperty, SettingsWords.PressTheKeys);
        SecondStroke = new CheckBox { [ShownWords.ContentProperty] = secondLabel, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, Gaps.Normal, 0) };
        ShownWords.SetName(First, SettingsWords.KeyboardShortcutTitle);
        AutomationProperties.SetLabeledBy(Second, SecondStroke);
        DockPanel second = new();
        DockPanel.SetDock(SecondStroke, Dock.Left);
        second.Children.Add(SecondStroke);
        second.Children.Add(Second);
        Children.Add(First);
        Children.Add(second);

        First.StrokeChanged += (_, _) =>
        {
            if (SecondStroke.IsChecked == true && First.Stroke is not null)
            {
                Second.Focus();
            }
            Changed?.Invoke(this, EventArgs.Empty);
        };
        Second.StrokeChanged += (_, _) => Changed?.Invoke(this, EventArgs.Empty);
        SecondStroke.IsCheckedChanged += (_, _) =>
        {
            bool on = SecondStroke.IsChecked == true;
            ToolButtons.Grey(Second, on ? null : SettingsWords.SecondStrokeOff);
            ShownWords.Set(Second, TextBox.PlaceholderTextProperty, on ? SettingsWords.PressTheKeys : null);
            (on && First.Stroke is not null ? Second : First).Focus();
            Changed?.Invoke(this, EventArgs.Empty);
        };
    }

    /// <summary>The first keystroke's field.</summary>
    public StrokeField First { get; }

    /// <summary>The "Second stroke" box, which makes the shortcut a chord.</summary>
    public CheckBox SecondStroke { get; }

    /// <summary>The second keystroke's field, which takes every key, Escape, Enter and Tab too.</summary>
    public StrokeField Second { get; }

    /// <summary>The shortcut the fields hold: none until the first has a keystroke, a double tap where it holds a modifier
    /// alone, and that keystroke alone while the box is clear or the second field is empty.</summary>
    public Shortcut? Shortcut => First.Stroke is not { } first ? null
        : first.IsModifierAlone ? new Shortcut(first, first)
        : new Shortcut(first, SecondStroke.IsChecked == true ? Second.Stroke : null);

    /// <summary>A keystroke was pressed into a field, or the box changed.</summary>
    public event EventHandler? Changed;
}

/// <summary>A shortcut's text field: a key pressed in it, with the modifiers held, is the keystroke it shows, never
/// typing. The first stroke's field lets Tab and Shift+Tab move on, plain Escape cancel and plain Enter confirm once it
/// holds a keystroke, and its + sets those keys instead, and it takes a modifier tapped alone twice in quick succession
/// as that modifier's double tap; the second's takes every key.</summary>
public sealed class StrokeField : TextBox
{
    private readonly bool passesDialogKeys;
    private Keystroke? stroke;

    /// <summary>A modifier pressed alone and not yet let go, nothing pressed since.</summary>
    private Keystroke? held;

    /// <summary>A modifier pressed alone and let go, nothing pressed since, and when (a timestamp of
    /// <see cref="Stopwatch.GetTimestamp"/>'s), a double tap's first.</summary>
    private (Keystroke Stroke, long At)? tapped;

    public StrokeField(bool passesDialogKeys)
    {
        this.passesDialogKeys = passesDialogKeys;
        IsReadOnly = true;
        if (passesDialogKeys)
        {
            InnerRightContent = SpecialKeys();
        }
    }

    /// <summary>The keystroke pressed into it, or null before one is.</summary>
    public Keystroke? Stroke
    {
        get => stroke;
        set
        {
            stroke = value;
            ShownWords.Set(this, TextProperty, value is { IsModifierAlone: true } alone ? KeyWords.Of(new Shortcut(alone, alone)) : value is { } pressed ? KeyWords.Of(pressed) : null);
            CaretIndex = Text?.Length ?? 0;
            StrokeChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    public event EventHandler? StrokeChanged;

    protected override Type StyleKeyOverride => typeof(TextBox);

    /// <summary>The key is the keystroke, not an edit of the text: the text box's own handling never sees it.</summary>
    protected override void OnKeyDown(KeyEventArgs e)
    {
        bool plain = e.KeyModifiers == KeyModifiers.None;
        if (passesDialogKeys && ((plain && (e.Key == Key.Escape || e.Key == Key.Tab || (e.Key == Key.Enter && stroke is not null)))
            || (e.Key == Key.Tab && e.KeyModifiers == KeyModifiers.Shift)))
        {
            return;
        }
        e.Handled = true;
        if (e.Key is Key.LeftShift or Key.RightShift or Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt or Key.LWin or Key.RWin
            or Key.None)
        {
            Tap(e);
            return;
        }
        held = null;
        tapped = null;
        Stroke = Keystroke.From(e);
    }

    /// <summary>A modifier let go with nothing pressed since its press: a tap, a double tap's first.</summary>
    protected override void OnKeyUp(KeyEventArgs e)
    {
        base.OnKeyUp(e);
        if (held is { } alone && Keystroke.Alone(e.Key, KeyModifiers.None) == alone)
        {
            tapped = (alone, Stopwatch.GetTimestamp());
        }
        held = null;
    }

    /// <summary>A modifier's key pressed in the first field: its double tap once it follows that modifier's tap in time,
    /// else the start of a tap; a key held down repeats its press, which starts nothing.</summary>
    private void Tap(KeyEventArgs e)
    {
        if (!passesDialogKeys || Keystroke.Alone(e.Key, e.KeyModifiers) is not { } alone)
        {
            held = null;
            tapped = null;
            return;
        }
        if (held == alone)
        {
            return;
        }
        if (tapped is { } tap && tap.Stroke == alone && Stopwatch.GetElapsedTime(tap.At) <= KeymapDispatcher.DoubleTap)
        {
            tapped = null;
            Stroke = alone;
            return;
        }
        tapped = null;
        held = alone;
    }

    protected override void OnTextInput(TextInputEventArgs e) => e.Handled = true;

    /// <summary>The + in the field: "Set ⏎" and the rest, for the keys the field passes on rather than takes.</summary>
    private Button SpecialKeys()
    {
        Keystroke[] keys = [new(Key.Enter, KeyModifiers.None), new(Key.Escape, KeyModifiers.None), new(Key.Tab, KeyModifiers.None), new(Key.Tab, KeyModifiers.Shift)];
        Button set = ToolButtons.Small(IconKeys.Add, SettingsWords.SetSpecialKeys(KeyWords.Either(keys.Where(k => k.Modifiers == KeyModifiers.None))));
        // The field takes every key, so its + never takes them from it.
        set.Focusable = false;
        set.Margin = new Thickness(0, 0, Gaps.Small, 0);
        List<MenuItem> items = [];
        foreach (Keystroke key in keys)
        {
            items.Add(ToolWindows.ListMenus.Item(SettingsWords.SetKey(KeyWords.Of(key)), () =>
            {
                Stroke = key;
                Focus();
            }));
        }
        ContextMenu menu = new() { ItemsSource = items };
        set.Click += (_, _) => menu.Open(set);
        return set;
    }
}
