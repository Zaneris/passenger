using System;
using System.Collections.Generic;
using System.Linq;

// The parts of a page that show one thing at a time (a tab, an expander's content), as every XAML preview chooses them: what
// Passenger and a previewer say of them, and the one way a previewer puts the choices to what it drew. Which controls these
// are is each previewer's own; the App knows none, only places in the text. Linked into the previewers and the inspectors.
namespace Passenger.Core;

/// <summary>Where an element's start tag is in the text sent, from its '&lt;' to its name's end: its line and columns from 1, as
/// XML readers count.</summary>
public sealed record PreviewPlace(int Line, int From, int To)
{
    public bool Holds(PreviewPlace other) => other.Line == Line && From <= other.From && other.From <= To;
}

/// <summary>A part chosen in a preview: the element at a place shown (a tab, an expander opened), or, of one whose tabs the
/// text doesn't write, the tab at an index; <see cref="Closed"/> for an expander closed.</summary>
public sealed record PreviewChoice(PreviewPlace Place, int? Item = null)
{
    public const int Closed = -1;
}

/// <summary>A place in a preview's frame, in its design's units.</summary>
public sealed record PreviewPoint(double X, double Y);

/// <summary>What a frame shows of a page's parts: those chosen that are still there, the places of those it keeps hidden, the
/// part a press was on, if any, whether putting the choices changed what was drawn, whether the page has such parts at all, and
/// where the press it took was, on a part or not.</summary>
public sealed record PreviewShown(IReadOnlyList<PreviewChoice> Chosen, IReadOnlyList<PreviewPlace> Hidden, PreviewPlace? Pressed = null, bool Changed = false, bool Any = false, PreviewPoint? Taken = null);

/// <summary>A part of a drawn page that is shown or not: a tab of <paramref name="Holder"/>, or an expander, which holds
/// itself; its place and its holder's in the text, where it writes them; and what shows it (or, an expander, hides it).</summary>
public sealed record PreviewSwitch(object Holder, int Index, PreviewPlace? Place, PreviewPlace? HolderPlace, bool IsShown, bool Closes, Action<bool> Show)
{
    /// <summary>What names it from one drawing to the next: its own place, else its holder's with its index; null for one of
    /// another file's, which nothing here names.</summary>
    public PreviewChoice? Choice(bool shown) => Place is { } own ? new PreviewChoice(own, shown ? null : PreviewChoice.Closed) : HolderPlace is { } holder ? new PreviewChoice(holder, Index) : null;

    public bool Is(PreviewChoice choice) => choice.Item is null or PreviewChoice.Closed ? Place is { } own && choice.Place.Holds(own)
        : Place is null && HolderPlace is { } holder && choice.Place.Holds(holder) && choice.Item == Index;
}

public static class PreviewSwitches
{
    /// <summary>Puts choices to a drawn page in their order, one inside another's part after it, and then a press.</summary>
    /// <param name="read">The page's parts as it stands, a tab's own read again once it is shown.</param>
    /// <param name="settle">Lets what was shown be made and laid out.</param>
    /// <param name="hit">The part a press is on, as the page stands with the choices put; null for none.</param>
    /// <param name="failed">Hears of a part that would not be shown, which is then left as it was.</param>
    public static PreviewShown Put(IReadOnlyList<PreviewChoice> choices, Func<IReadOnlyList<PreviewSwitch>> read, Action settle, PreviewPoint? pressed, Func<PreviewPoint, PreviewSwitch?> hit, Action<Exception> failed)
    {
        List<(object Holder, PreviewChoice Choice)> chosen = [];
        bool changed = false;
        IReadOnlyList<PreviewSwitch> parts = Named(read());
        foreach (PreviewChoice choice in choices)
        {
            if (parts.FirstOrDefault(part => part.Is(choice)) is { } part)
            {
                Turn(part, choice.Item != PreviewChoice.Closed);
            }
        }
        PreviewPlace? on = null;
        if (pressed is not null && hit(pressed) is { } found && parts.FirstOrDefault(part => part.Holder == found.Holder && part.Index == found.Index) is { } under)
        {
            on = under.Place;
            Turn(under, !under.Closes || !under.IsShown);
        }
        return new PreviewShown([.. chosen.Select(c => c.Choice)], [.. parts.Where(part => !part.IsShown).Select(part => part.Place).OfType<PreviewPlace>()], on, changed, parts.Count > 0, pressed);

        void Turn(PreviewSwitch part, bool shown)
        {
            if (part.Choice(shown) is not { } choice)
            {
                return;
            }
            try
            {
                if (part.IsShown != shown)
                {
                    part.Show(shown);
                    changed = true;
                    settle();
                    parts = Named(read());
                }
            }
            catch (Exception error)
            {
                failed(error);
                return;
            }
            chosen.RemoveAll(c => c.Holder == part.Holder);
            chosen.Add((part.Holder, choice));
        }
    }

    /// <summary>The parts with a place only where it is theirs alone: one a template makes many times names none of them.</summary>
    private static IReadOnlyList<PreviewSwitch> Named(IReadOnlyList<PreviewSwitch> parts)
    {
        HashSet<(object, PreviewPlace)> once = [];
        HashSet<(object, PreviewPlace)> again = [];
        foreach (PreviewSwitch part in parts)
        {
            if (part.Place is { } place && !once.Add((part.Holder, place)))
            {
                again.Add((part.Holder, place));
            }
        }
        return again.Count == 0 ? parts : [.. parts.Select(part => part.Place is { } place && again.Contains((part.Holder, place)) ? part with { Place = null } : part)];
    }
}
