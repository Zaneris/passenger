using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace Passenger.App;

public abstract partial class IdeWindow
{
    /// <summary>Whether the keys still follow the rule: from the dialog's opening until the person presses, clicks or types
    /// in it, or the keys are moved otherwise than by the rule.</summary>
    private bool keysFollow;

    /// <summary>Whether the rule is giving the keys now, so their coming is its own.</summary>
    private bool givingKeys;

    /// <summary>What the rule last gave the keys to (a list's row where it named the list).</summary>
    private Control? keysGiven;

    /// <summary>Whether they last came to it as by Tab, its ring showing.</summary>
    private bool keysRinged;

    private bool readsAsItOpens;

    /// <summary>Whether the dialog is still reading what it shows as it opens (a profile, a list): until it has, the keys wait,
    /// given to nothing, so no key pressed meanwhile answers it or is caught as they land; set false as the read lands,
    /// they go by the rule.</summary>
    protected bool ReadsAsItOpens
    {
        get => readsAsItOpens;
        set
        {
            readsAsItOpens = value;
            if (!value)
            {
                FollowKeys(this, EventArgs.Empty);
            }
        }
    }

    /// <summary>Whether the window is a dialog, which takes the keys as it opens by one rule (<see cref="GiveKeysAsItOpens"/>);
    /// the IDE's own windows (the main window, a diff's, a merge's, a test's frames, a tool window's) give them otherwise.</summary>
    public virtual bool GivesKeysAsItOpens => true;

    /// <summary>What takes the keys as the dialog opens where it names one: a search, a list, a field other than its first,
    /// its default button where its fields come filled as most people take them, its Cancel where Enter must not agree;
    /// null for its first field, else its default button, else its first tab stop.</summary>
    public Control? FirstKeys { get; protected set; }

    /// <summary>What the dialog does once <paramref name="taken"/> has the keys it gave as it opened.</summary>
    protected virtual void KeysTaken(Control taken)
    {
    }

    /// <summary>The one rule for a dialog's keys as it opens: to what it names (<see cref="FirstKeys"/>), else its first field,
    /// else its default button, else its first tab stop, never an answer that agrees where it has no default; given as by
    /// Tab, so the ring shows what Enter, Space and Tab act on. Until the person acts in it the keys follow the rule as what
    /// the dialog reads lands (a button no longer greyed, a list filled), come back with their ring where the system gave
    /// them back without it, and come back from its owner. A dialog shown without the keys takes none.</summary>
    private void GiveKeysAsItOpens()
    {
        if (!GivesKeysAsItOpens || !ShowActivated)
        {
            return;
        }
        keysFollow = true;
        AddHandler(KeyDownEvent, PersonActs, RoutingStrategies.Tunnel, handledEventsToo: true);
        AddHandler(PointerPressedEvent, PersonActs, RoutingStrategies.Tunnel, handledEventsToo: true);
        AddHandler(TextInputEvent, PersonActs, RoutingStrategies.Tunnel, handledEventsToo: true);
        AddHandler(GotFocusEvent, KeysCame, RoutingStrategies.Bubble, handledEventsToo: true);
        AddHandler(LostFocusEvent, KeysWent, RoutingStrategies.Bubble, handledEventsToo: true);
        LayoutUpdated += FollowKeys;
        if (FirstKeys is { } named)
        {
            // What it names greys and comes back with no layout (a button that can act once a key is given).
            named.PropertyChanged += (_, change) =>
            {
                if (change.Property == IsEffectivelyEnabledProperty || change.Property == IsVisibleProperty)
                {
                    FollowKeys(this, EventArgs.Empty);
                }
            };
        }
        Closing += (_, _) => StopFollowing();
        GiveFirstKeys();
    }

    /// <summary>A key pressed while the keys wait for the dialog's read acts on nothing, so they still follow the rule.</summary>
    private void PersonActs(object? sender, RoutedEventArgs e)
    {
        if (!readsAsItOpens)
        {
            StopFollowing();
        }
    }

    private void StopFollowing()
    {
        if (keysFollow)
        {
            keysFollow = false;
            LayoutUpdated -= FollowKeys;
        }
    }

    /// <summary>The keys given again where the rule now names something else than what has them, while they are in the
    /// dialog, or in its owner while it is a modal dialog the owner can take none from the person.</summary>
    private void FollowKeys(object? sender, EventArgs e)
    {
        if (keysFollow && IsVisible && HoldsKeys())
        {
            GiveFirstKeys();
        }
    }

    private bool HoldsKeys() => FocusManager?.GetFocusedElement() is not Visual focused || TopLevel.GetTopLevel(focused) is not { } top
        || ReferenceEquals(top, this) || IsDialog && ReferenceEquals(top, Owner);

    /// <summary>Keys that come to what the rule gave them, but not as by Tab (the system giving them back as the dialog comes
    /// in front), are given again with their ring; keys moved anywhere else in the dialog are the person's or its own.</summary>
    private void KeysCame(object? sender, FocusChangedEventArgs e)
    {
        if (!keysFollow || givingKeys || e.Source is not Control came || ReferenceEquals(came, this))
        {
            return;
        }
        if (!ReferenceEquals(came, keysGiven))
        {
            StopFollowing();
            return;
        }
        keysRinged = e.NavigationMethod is NavigationMethod.Tab or NavigationMethod.Directional;
        if (!keysRinged)
        {
            Dispatcher.UIThread.Post(() =>
            {
                if (keysFollow && !keysRinged && keysGiven is { } given && ReferenceEquals(FocusManager?.GetFocusedElement(), given))
                {
                    Give(given, again: true);
                }
            }, DispatcherPriority.Loaded);
        }
    }

    /// <summary>Keys taken from the dialog while it holds them come back: its owner, shown before it but coming in front
    /// after it opened, clears them as it is activated, and its own work may take them.</summary>
    private void KeysWent(object? sender, RoutedEventArgs e) => Dispatcher.UIThread.Post(() =>
    {
        if (keysFollow && IsVisible && HoldsKeys() && !(FocusManager?.GetFocusedElement() is Visual focused && ReferenceEquals(TopLevel.GetTopLevel(focused), this)))
        {
            keysGiven = null;
            GiveFirstKeys();
        }
    }, DispatcherPriority.Loaded);

    private void GiveFirstKeys()
    {
        if (readsAsItOpens)
        {
            return;
        }
        Control? named = FirstKeys;
        Control? focused = FocusManager?.GetFocusedElement() as Control;
        if (named is ListBox { ItemCount: > 0, IsEffectivelyVisible: true, IsEffectivelyEnabled: true } list)
        {
            if (focused?.FindAncestorOfType<ListBox>(includeSelf: true) != list)
            {
                givingKeys = true;
                bool held = ListKeys.Hold(list, chooseFirst: true, NavigationMethod.Tab);
                givingKeys = false;
                keysRinged = held;
                keysGiven = held ? FocusManager?.GetFocusedElement() as Control : keysGiven;
            }
            return;
        }
        Control? keys = named is not null and not ListBox && Takes(named) ? named : FirstField() ?? DefaultButton() ?? FirstTabStop();
        if (keys is not null && !ReferenceEquals(focused, keys))
        {
            Give(keys, again: false);
        }
    }

    /// <summary>Gives a control the keys as by Tab; <paramref name="again"/>, where it has them without the ring, they are let
    /// go of first, as keys given to what has them change nothing.</summary>
    private void Give(Control keys, bool again)
    {
        givingKeys = true;
        keysGiven = keys;
        if (again)
        {
            FocusManager?.Focus(null);
        }
        bool taken = keys.Focus(NavigationMethod.Tab);
        givingKeys = false;
        keysRinged = taken;
        if (taken)
        {
            KeysTaken(keys);
        }
    }

    /// <summary>The first field in reading order that a person types in (a number box's too), or null: never a drop-down,
    /// whose Enter opens its list where the dialog's Enter presses its default button.</summary>
    private Control? FirstField() => First(this.GetVisualDescendants().OfType<TextBox>()
        .Where(box => !box.IsReadOnly && Takes(box) && box.FindAncestorOfType<ComboBox>() is null));

    /// <summary>The button Enter presses, where it shows one it can press.</summary>
    private Button? DefaultButton() => this.GetVisualDescendants().OfType<Button>().FirstOrDefault(b => b.IsDefault && Takes(b));

    /// <summary>The first tab stop the dialog made in reading order, past a scroller and an empty list, among what it says
    /// above its answers, else its Cancel: never an answer that agrees, as one with no default has none on purpose.</summary>
    private Control? FirstTabStop() => First(this.GetVisualDescendants().OfType<Control>()
        .Where(c => Takes(c) && KeyboardNavigation.GetIsTabStop(c) && c.TemplatedParent is null && c is not ScrollViewer and not ItemsControl { ItemCount: 0 }
            && !c.GetVisualAncestors().OfType<Border>().Any(b => b.Classes.Contains(StyleClasses.FooterBar))))
        ?? this.GetVisualDescendants().OfType<Button>().FirstOrDefault(b => b.IsCancel && Takes(b));

    /// <summary>The first of <paramref name="controls"/> as the window's words are read: by line, then along it.</summary>
    private T? First<T>(IEnumerable<T> controls) where T : Control
    {
        double across = FlowDirection == Avalonia.Media.FlowDirection.RightToLeft ? -1 : 1;
        return controls.Select(c => (Control: c, At: c.TranslatePoint(default, this) ?? default))
            .OrderBy(c => Math.Round(c.At.Y)).ThenBy(c => c.At.X * across)
            .Select(c => c.Control).FirstOrDefault();
    }

    /// <summary>Whether a control can take the keys now.</summary>
    private static bool Takes(Control control) => control.IsEffectivelyVisible && control.IsEffectivelyEnabled && control.Focusable;
}
