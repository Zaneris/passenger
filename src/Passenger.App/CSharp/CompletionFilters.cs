using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Passenger.Core;
using Passenger.Lsp;

namespace Passenger.App.CSharp;

/// <summary>The kinds of member a completion list can be narrowed to, an item's kind by what it names
/// (<see cref="MemberKindsOf.Of"/>, or the list's own <see cref="CodeCompletion.Completion.KindOf"/>): a field takes in a
/// constant and an enum's member, a method no extension method, a property no attached property (XAML's).</summary>
[Flags]
internal enum MemberKinds
{
    None = 0,
    Properties = 1,
    Methods = 2,
    ExtensionMethods = 4,
    Fields = 8,
    Events = 16,
    AttachedProperties = 32,
}

internal static class MemberKindsOf
{
    /// <summary>Every kind, in the order the filters stand.</summary>
    public static readonly MemberKinds[] All =
        [MemberKinds.Properties, MemberKinds.AttachedProperties, MemberKinds.Methods, MemberKinds.ExtensionMethods, MemberKinds.Fields, MemberKinds.Events];

    /// <summary>The kind of member an item names; none for what is no member (a keyword, a type, a template).</summary>
    public static MemberKinds Of(CompletionItem item) => item.Names == Roslyn.Extension.CompletionKind.ExtensionMethod
        ? MemberKinds.ExtensionMethods
        : item.Kind switch
        {
            CompletionItemKind.Property => MemberKinds.Properties,
            CompletionItemKind.Method or CompletionItemKind.Function => MemberKinds.Methods,
            CompletionItemKind.Field or CompletionItemKind.Constant or CompletionItemKind.EnumMember => MemberKinds.Fields,
            CompletionItemKind.Event => MemberKinds.Events,
            _ => MemberKinds.None,
        };

    /// <summary>The action that turns the filter of a kind on and off, from the keys too.</summary>
    public static string ActionOf(MemberKinds kind) => kind switch
    {
        MemberKinds.Properties => AppActions.CompletionProperties,
        MemberKinds.AttachedProperties => AppActions.CompletionAttachedProperties,
        MemberKinds.Methods => AppActions.CompletionMethods,
        MemberKinds.ExtensionMethods => AppActions.CompletionExtensionMethods,
        MemberKinds.Fields => AppActions.CompletionFields,
        _ => AppActions.CompletionEvents,
    };

    /// <summary>The kind whose filter an action turns on and off; none for another action.</summary>
    public static MemberKinds OfAction(string action) => All.FirstOrDefault(k => ActionOf(k) == action);

    /// <summary>What the filter of a kind is called, its tip and its name to a screen reader.</summary>
    public static Words Named(MemberKinds kind) => kind switch
    {
        MemberKinds.Properties => AssistWords.FilterProperties,
        MemberKinds.AttachedProperties => AssistWords.FilterAttachedProperties,
        MemberKinds.Methods => AssistWords.FilterMethods,
        MemberKinds.ExtensionMethods => AssistWords.FilterExtensionMethods,
        MemberKinds.Fields => AssistWords.FilterFields,
        _ => AssistWords.FilterEvents,
    };

    /// <summary>The badge's letter and colour a kind's items show, which its filter shows too.</summary>
    public static (string Letter, string Brush) Badge(MemberKinds kind) => KindBadges.Of(kind switch
    {
        MemberKinds.Properties => BadgeKind.Property,
        MemberKinds.AttachedProperties => BadgeKind.AttachedProperty,
        MemberKinds.Methods => BadgeKind.Method,
        MemberKinds.ExtensionMethods => BadgeKind.ExtensionMethod,
        MemberKinds.Fields => BadgeKind.Field,
        _ => BadgeKind.Event,
    });
}

/// <summary>The completion list's filters by the kind of member its items name, under a list of a type's members of more
/// than one kind (after its dot, or XAML's attributes): a toggle a kind, showing the badge its items show, any of them on
/// at once, none on showing every item. They leave the keys with the editor, and each list opens with them off.</summary>
internal sealed class CompletionFilters : StackPanel
{
    private readonly Dictionary<MemberKinds, ToggleButton> toggles = [];

    /// <summary>Whether the toggles are being set by the list rather than the person.</summary>
    private bool setting;

    public CompletionFilters()
    {
        Orientation = Orientation.Horizontal;
        Spacing = Gaps.Tight;
        IsVisible = false;
        foreach (MemberKinds kind in MemberKindsOf.All)
        {
            Border badge = Tags.Kind(out TextBlock letter);
            (letter.Text, string brush) = MemberKindsOf.Badge(kind);
            badge.Bind(Border.BackgroundProperty, badge.GetResourceObservable(brush));
            ToggleButton toggle = ToolButtons.Give(new ToggleButton(), badge, MemberKindsOf.Named(kind));
            // Its tip names its keys as the keymap in force has them.
            ActionTips.Set(toggle, MemberKindsOf.ActionOf(kind), ActionTitles.CompletionFilter(MemberKindsOf.Named(kind)));
            toggle.IsCheckedChanged += (_, _) =>
            {
                if (!setting)
                {
                    Changed?.Invoke(this, EventArgs.Empty);
                }
            };
            toggles[kind] = toggle;
            Children.Add(toggle);
        }
    }

    /// <summary>The person turned a filter on or off.</summary>
    public event EventHandler? Changed;

    /// <summary>The kinds whose filters are on; none for every item.</summary>
    public MemberKinds On => toggles.Where(t => t.Value.IsVisible && t.Value.IsChecked == true).Aggregate(MemberKinds.None, (on, t) => on | t.Key);

    /// <summary>The kinds offered now, each a filter shown.</summary>
    public MemberKinds Offered { get; private set; }

    /// <summary>The filter of a kind, shown or not.</summary>
    public ToggleButton Of(MemberKinds kind) => toggles[kind];

    /// <summary>Turns the filter of a kind offered on or off, as a click does; false for a kind not offered.</summary>
    public bool Toggle(MemberKinds kind)
    {
        if (!IsVisible || !Offered.HasFlag(kind) || kind == MemberKinds.None)
        {
            return false;
        }
        toggles[kind].IsChecked = toggles[kind].IsChecked != true;
        return true;
    }

    /// <summary>Filters for the kinds a list's items are of, where they are more than one, else none; with
    /// <paramref name="fresh"/> (a list opening) each off, else those still offered as they were.</summary>
    public void Offer(MemberKinds offered, bool fresh)
    {
        if (MemberKindsOf.All.Count(k => offered.HasFlag(k)) < 2)
        {
            offered = MemberKinds.None;
        }
        Offered = offered;
        setting = true;
        try
        {
            foreach ((MemberKinds kind, ToggleButton toggle) in toggles)
            {
                toggle.IsVisible = offered.HasFlag(kind);
                if (fresh || !toggle.IsVisible)
                {
                    toggle.IsChecked = false;
                }
            }
        }
        finally
        {
            setting = false;
        }
        IsVisible = offered != MemberKinds.None;
    }
}
