using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.VisualTree;
using Passenger.App.ToolWindows;
using Passenger.Core;
using Passenger.Editor;

namespace Passenger.App;

/// <summary>Every search field, made here alike: a tool window's filter, a dialog's or a page's search, the Welcome
/// screen's, each with a magnifier before its words, a name a screen reader says, its words at the dense step
/// (Shell.axaml's <c>TextBox.search</c>), and in a tool window's bar the room the bar gives it (<see cref="InBar"/>). A
/// popup that is itself a search (Go to File, Find in Files) takes its field from <see cref="InPopup"/>, with no
/// magnifier; a list's Sort and Filter goes inside at its end (<see cref="FilterMenu.Inside"/>).</summary>
public static class SearchBox
{
    /// <summary>Whether a field Find's keys go to is a search (<see cref="Searching"/>) rather than a filter.</summary>
    private static readonly AttachedProperty<bool> SearchesProperty = AvaloniaProperty.RegisterAttached<TextBox, bool>("Searches", typeof(SearchBox));
    /// <summary>The room a search takes in a tool window's bar (<see cref="ToolFlow"/>): this least beside the bar's other
    /// parts, up to this most of what its row leaves.</summary>
    public static readonly ToolLayout.Fills InBar = new(140, 260);

    /// <summary>A search field named <paramref name="name"/> ("Search packages", "Filter properties"), which its
    /// placeholder says too unless it is given words of its own. Escape empties it before it does anything else there, in a
    /// dialog too, which it closes only once nothing is typed.</summary>
    public static TextBox Of(Words name, Words? placeholder = null)
    {
        // Where a field's words start, so what lines up with a field's words lines up with a search's magnifier.
        PathIcon magnifier = new() { Width = 14, Height = 14, Margin = new Thickness(FieldInsets.Padding.Left, 0, 0, 0) };
        magnifier.Bind(PathIcon.DataProperty, magnifier.GetResourceObservable(IconKeys.Search));
        TextBox box = InPopup(name, placeholder ?? name);
        box.InnerLeftContent = magnifier;
        ToolFlow.SetFills(box, InBar);
        // Heard last, so what its list does with the emptied words comes first (ListFilter) and what holds it closes only without any.
        box.KeyDown += (_, e) =>
        {
            if (!e.Handled && e is { Key: Key.Escape, KeyModifiers: KeyModifiers.None } && box.Text is { Length: > 0 })
            {
                box.Text = string.Empty;
                e.Handled = true;
            }
        };
        return box;
    }

    /// <summary>A tool window's filter, which Find's keys give the keys to while its window has them: its placeholder names
    /// those keys as the keymap in force gives them ("⌘F to filter"), or its name while no key runs Find; "Filter", the keys
    /// in its tip, where those words would end in an ellipsis.</summary>
    public static TextBox Finding(Words name)
    {
        TextBox box = Of(name);
        Rename(box, name);
        return box;
    }

    /// <summary>A tool window's search, which finds rather than narrows a list (NuGet's packages on the feeds, Local History's
    /// changes by a file's content or name), and which Find's keys give the keys to as they do a filter's: its placeholder
    /// says what it searches with Find's keys after it, as a tip names an action's ("Search packages (⌘F)"), or what it
    /// searches alone, the keys in its tip, where those words would end in an ellipsis.</summary>
    public static TextBox Searching(Words name)
    {
        TextBox box = Of(name);
        box.SetValue(SearchesProperty, true);
        ActionTips.SetWords(box, AppActions.Find, keys => ActionTips.Named(name, keys), _ => name);
        return box;
    }

    /// <summary>Whether a field Find's keys go to (<see cref="FindingIn"/>) is a search (<see cref="Searching"/>), whose
    /// window has no text to replace, rather than a filter of its list.</summary>
    public static bool Searches(TextBox box) => box.GetValue(SearchesProperty);

    /// <summary>A filter of Find's keys (<see cref="Finding"/>) named anew where it filters another list (the Timeline's
    /// calls or moments): its name and, while no key runs Find, its placeholder; the one writer of both.</summary>
    public static void Rename(TextBox filter, Words name)
    {
        filter[ShownWords.NameProperty] = name;
        ActionTips.SetWords(filter, AppActions.Find, keys => keys is null ? name : SharedWords.KeysToFilter(keys), _ => SharedWords.ToFilter);
    }

    /// <summary>The filter or search of Find's keys (<see cref="Finding"/>, <see cref="Searching"/>) showing in
    /// <paramref name="view"/> (a tool window's) that the part of it with the keys (<paramref name="keys"/>) is in, as a
    /// side panel's is (the Git log's branches); else its first, a side panel's after the view's own
    /// (<see cref="PaneSplit.MainFirst"/>): null where none shows, so Find's keys go elsewhere.</summary>
    public static TextBox? FindingIn(Visual view, Visual? keys = null)
    {
        List<TextBox> showing = [.. PaneSplit.MainFirst(view.GetVisualDescendants().OfType<TextBox>()
            .Where(box => ActionTips.ActionOf(box) == AppActions.Find && box.IsEffectivelyVisible && box.IsEffectivelyEnabled))];
        for (Visual? part = showing.Count > 1 ? keys : null; part is not null && part != view; part = part.GetVisualParent())
        {
            if (showing.FirstOrDefault(box => box == part || part.IsVisualAncestorOf(box)) is { } near)
            {
                return near;
            }
        }
        return showing.FirstOrDefault();
    }

    /// <summary>Gives the filter of Find's keys the keys, its text chosen, so what is typed next filters anew.</summary>
    public static void TakeKeys(TextBox filter)
    {
        filter.Focus();
        filter.SelectAll();
    }

    /// <summary>The field of a popup that is a search, named <paramref name="name"/> (its title), its placeholder saying
    /// what it finds.</summary>
    public static TextBox InPopup(Words name, Words placeholder)
    {
        TextBox box = new() { Classes = { StyleClasses.Search }, [ShownWords.PlaceholderTextProperty] = placeholder };
        box[ShownWords.NameProperty] = name;
        return box;
    }
}
