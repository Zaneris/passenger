using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using Avalonia;
using Avalonia.VisualTree;
using Passenger.Core;

namespace Passenger.Editor;

/// <summary>The one way a control is given words a person reads: its attached properties (<see cref="TextProperty"/>,
/// <see cref="ContentProperty"/>, <see cref="HeaderProperty"/>, <see cref="TitleProperty"/>, <see cref="PlaceholderTextProperty"/>,
/// <see cref="TipProperty"/>, <see cref="NameProperty"/>, <see cref="HelpTextProperty"/>), set in an initializer as
/// <c>[ShownWords.TextProperty] = words</c> or in XAML as <c>editor:ShownWords.Tip="{x:Static app:WindowWords.Minimize}"</c>,
/// or <see cref="Set"/> for any other, say the words in the language in force into the control's own property of that
/// name and keep them, the control held weakly, so a change of language (<see cref="UiLanguage.Changed"/>, raised on the
/// window's thread) says each again in place, where the control still shows them: at once in a window, and as it is next
/// put in one where it is in none (a view not shown, a closed window's). A name goes through it too, as verbatim words,
/// so whatever a control shows is what it was given here.</summary>
public sealed class ShownWords
{
    private static readonly ConditionalWeakTable<AvaloniaObject, Dictionary<AvaloniaProperty, Given>> Kept = new();
    private static readonly ConcurrentDictionary<(Type Type, string Name), AvaloniaProperty?> Targets = new();

    /// <summary>A TextBlock's or a TextBox's Text.</summary>
    public static readonly AttachedProperty<Words?> TextProperty = AvaloniaProperty.RegisterAttached<ShownWords, AvaloniaObject, Words?>("Text");

    public static void SetText(AvaloniaObject target, Words? words) => target.SetValue(TextProperty, words);

    /// <summary>A ContentControl's Content (a button's words, a check box's).</summary>
    public static readonly AttachedProperty<Words?> ContentProperty = AvaloniaProperty.RegisterAttached<ShownWords, AvaloniaObject, Words?>("Content");

    public static void SetContent(AvaloniaObject target, Words? words) => target.SetValue(ContentProperty, words);

    /// <summary>A menu item's or a headered control's Header.</summary>
    public static readonly AttachedProperty<Words?> HeaderProperty = AvaloniaProperty.RegisterAttached<ShownWords, AvaloniaObject, Words?>("Header");

    public static void SetHeader(AvaloniaObject target, Words? words) => target.SetValue(HeaderProperty, words);

    /// <summary>A window's Title.</summary>
    public static readonly AttachedProperty<Words?> TitleProperty = AvaloniaProperty.RegisterAttached<ShownWords, AvaloniaObject, Words?>("Title");

    public static void SetTitle(AvaloniaObject target, Words? words) => target.SetValue(TitleProperty, words);

    /// <summary>A text box's PlaceholderText, shown while it is empty.</summary>
    public static readonly AttachedProperty<Words?> PlaceholderTextProperty = AvaloniaProperty.RegisterAttached<ShownWords, AvaloniaObject, Words?>("PlaceholderText");

    public static void SetPlaceholderText(AvaloniaObject target, Words? words) => target.SetValue(PlaceholderTextProperty, words);

    /// <summary>A control's tip (ToolTip.Tip).</summary>
    public static readonly AttachedProperty<Words?> TipProperty = AvaloniaProperty.RegisterAttached<ShownWords, AvaloniaObject, Words?>("Tip");

    public static void SetTip(AvaloniaObject target, Words? words) => target.SetValue(TipProperty, words);

    /// <summary>A control's accessible name (AutomationProperties.Name).</summary>
    public static readonly AttachedProperty<Words?> NameProperty = AvaloniaProperty.RegisterAttached<ShownWords, AvaloniaObject, Words?>("Name");

    public static void SetName(AvaloniaObject target, Words? words) => target.SetValue(NameProperty, words);

    /// <summary>A control's accessible help (AutomationProperties.HelpText).</summary>
    public static readonly AttachedProperty<Words?> HelpTextProperty = AvaloniaProperty.RegisterAttached<ShownWords, AvaloniaObject, Words?>("HelpText");

    public static void SetHelpText(AvaloniaObject target, Words? words) => target.SetValue(HelpTextProperty, words);

    static ShownWords()
    {
        Forward(TextProperty, "Text");
        Forward(ContentProperty, "Content");
        Forward(HeaderProperty, "Header");
        Forward(TitleProperty, "Title");
        Forward(PlaceholderTextProperty, "PlaceholderText");
        Forward(TipProperty, Avalonia.Controls.ToolTip.TipProperty);
        Forward(NameProperty, Avalonia.Automation.AutomationProperties.NameProperty);
        Forward(HelpTextProperty, Avalonia.Automation.AutomationProperties.HelpTextProperty);
        UiLanguage.Changed += (_, _) => SayAgain();
    }

    private ShownWords()
    {
    }

    /// <summary>Gives <paramref name="target"/>'s <paramref name="property"/> the words, said in the language in force; null
    /// clears it. A property the control has no registration of is refused at once: it would hold words nobody sees. An
    /// attached property of words given the control before (<see cref="TextProperty"/>) takes these words too, as it says
    /// only words other than those it holds.</summary>
    [VerbatimWords("a call made wrongly, which only a bug reaches and a bug report reads")]
    public static void Set(AvaloniaObject target, AvaloniaProperty property, Words? words)
    {
        if (!AvaloniaPropertyRegistry.Instance.IsRegistered(target, property))
        {
            throw new InvalidOperationException($"{target.GetType().Name} has no {property.OwnerType.Name}.{property.Name} for ShownWords to say its words into");
        }
        Dictionary<AvaloniaProperty, Given> given = Kept.GetOrCreateValue(target);
        if (words is null)
        {
            given.Remove(property);
            target.ClearValue(property);
        }
        else
        {
            target.SetValue(property, words.Shown);
            given[property] = new Given(words, TakenAs(target, property, words.Shown));
        }
        Said?.Invoke(target, property);
        if (Attached(target, property) is { } attached && !Equals(target.GetValue(attached), words))
        {
            // Its change comes back here as these same words, said already.
            if (words is null)
            {
                target.ClearValue(attached);
            }
            else
            {
                target.SetValue(attached, words);
            }
        }
    }

    /// <summary>The attached property of words given the control that says them into <paramref name="property"/>; null
    /// where it was given none.</summary>
    private static AttachedProperty<Words?>? Attached(AvaloniaObject target, AvaloniaProperty property)
    {
        AttachedProperty<Words?>? attached = property == Avalonia.Controls.ToolTip.TipProperty ? TipProperty
            : property == Avalonia.Automation.AutomationProperties.NameProperty ? NameProperty
            : property == Avalonia.Automation.AutomationProperties.HelpTextProperty ? HelpTextProperty
            : property.Name switch
            {
                "Text" => TextProperty,
                "Content" => ContentProperty,
                "Header" => HeaderProperty,
                "Title" => TitleProperty,
                "PlaceholderText" => PlaceholderTextProperty,
                _ => null,
            };
        return attached is not null && target.IsSet(attached)
            && (attached == TipProperty || attached == NameProperty || attached == HelpTextProperty || Targets.TryGetValue((target.GetType(), property.Name), out AvaloniaProperty? said) && said == property)
            ? attached : null;
    }

    /// <summary>A control's property given words here, or said again in another language: what lays words over them while
    /// shown (a tip's whole words of a label cut short) lays them again.</summary>
    public static event EventHandler<AvaloniaProperty>? Said;

    /// <summary>The words a control's property was last given here; null where it was given none.</summary>
    public static Words? Of(AvaloniaObject target, AvaloniaProperty property) =>
        Kept.TryGetValue(target, out Dictionary<AvaloniaProperty, Given>? given) && given.TryGetValue(property, out Given? kept) ? kept.Words : null;

    /// <summary>Has an attached property of words say them into the control's own property named <paramref name="target"/>,
    /// found by the control's type.</summary>
    [VerbatimWords("a call made wrongly, which only a bug reaches and a bug report reads")]
    private static void Forward(AttachedProperty<Words?> property, string target) => property.Changed.AddClassHandler<AvaloniaObject>((control, change) =>
        Set(control, Targets.GetOrAdd((control.GetType(), target), key => AvaloniaPropertyRegistry.Instance.FindRegistered(control, key.Name))
            ?? throw new InvalidOperationException($"{control.GetType().Name} has no {target} for ShownWords.{property.Name}"), (Words?)change.NewValue));

    /// <summary>Has an attached property of words say them into another attached property (a tip, an accessible name).</summary>
    private static void Forward(AttachedProperty<Words?> property, AvaloniaProperty target) =>
        property.Changed.AddClassHandler<AvaloniaObject>((control, change) => Set(control, target, (Words?)change.NewValue));

    /// <summary>Every kept property said again in the language now in force: at once where its control is in a window, or
    /// in no visual tree (a native menu's item); out of every window, only as it is next put in one. A closed window's control
    /// is so never set again: one kept alive only to be finalized has lost its template bindings' targets, and Avalonia
    /// throws as one of them publishes nothing.</summary>
    private static void SayAgain()
    {
        foreach ((AvaloniaObject target, Dictionary<AvaloniaProperty, Given> given) in Kept.ToList())
        {
            if (target is Visual visual && !visual.IsAttachedToVisualTree())
            {
                // Taken off first, so a control out of every window through several changes is said again once.
                visual.AttachedToVisualTree -= SayAsShown;
                visual.AttachedToVisualTree += SayAsShown;
                continue;
            }
            Say(target, given);
        }
    }

    /// <summary>Runs <paramref name="changed"/> as the language in force changes while <paramref name="shown"/> is in a window,
    /// and as it is put in one once the language changed while it was in none (a tool window's tab not shown): what it says
    /// without a property of its own to hold the words (drawn, measured, or made of a row's), drawn or made again.</summary>
    public static void Follow(Visual shown, Action changed)
    {
        UiLanguage said = UiLanguage.InForce;
        void Say(object? sender, EventArgs e)
        {
            if (said != UiLanguage.InForce)
            {
                said = UiLanguage.InForce;
                changed();
            }
        }
        shown.AttachedToVisualTree += (_, _) =>
        {
            UiLanguage.Changed += Say;
            Say(null, EventArgs.Empty);
        };
        shown.DetachedFromVisualTree += (_, _) => UiLanguage.Changed -= Say;
        if (shown.IsAttachedToVisualTree())
        {
            UiLanguage.Changed += Say;
        }
    }

    /// <summary>The control's kept words said in the language now in force, though it is in no window: a drop-down's choice
    /// in a list not open, whose words its closed box and a screen reader read where it stands.</summary>
    public static void SayNow(AvaloniaObject target)
    {
        if (Kept.TryGetValue(target, out Dictionary<AvaloniaProperty, Given>? given))
        {
            Say(target, given);
        }
    }

    /// <summary>A control out of every window as the language changed, said again as it is put in one.</summary>
    private static void SayAsShown(object? sender, VisualTreeAttachmentEventArgs e)
    {
        Visual shown = (Visual)sender!;
        shown.AttachedToVisualTree -= SayAsShown;
        if (Kept.TryGetValue(shown, out Dictionary<AvaloniaProperty, Given>? given))
        {
            Say(shown, given);
        }
    }

    /// <summary>The control's kept words said again, each where it still shows them as last said: words its code or the
    /// person put in their place since (a status, a field's text) stay as they are.</summary>
    private static void Say(AvaloniaObject target, Dictionary<AvaloniaProperty, Given> given)
    {
        foreach ((AvaloniaProperty property, Given kept) in given.ToList())
        {
            // Its own value, under any laid over it while it shows.
            if (Equals(target.GetBaseValue(property), kept.Shown))
            {
                string shown = kept.Words.Shown;
                target.SetValue(property, shown);
                given[property] = kept with { Shown = TakenAs(target, property, shown) };
                Said?.Invoke(target, property);
            }
        }
    }

    /// <summary>Words a property was given here and what they were last said as, as the control took them.</summary>
    private sealed record Given(Words Words, string Shown);

    /// <summary>Words said into a property as the control holds them, which its own rule may have changed (words breaking at
    /// their parts take the breaks), so they are known as its own when said again.</summary>
    private static string TakenAs(AvaloniaObject target, AvaloniaProperty property, string shown) => target.GetBaseValue(property) as string ?? shown;
}
