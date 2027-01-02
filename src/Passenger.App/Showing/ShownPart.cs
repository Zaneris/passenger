using Passenger.Core;

namespace Passenger.App.Showing;

/// <summary>A part of a picture as its words tell it: a control of a form, an element of a page. Its box is in the picture's
/// units, from where the picture counts its places.</summary>
public sealed record ShownPart(string Type, LookBox Box)
{
    /// <summary>What its code calls it; none for one with no name.</summary>
    public string? Name { get; init; }

    /// <summary>The line it is written on, from 1.</summary>
    public int? Line { get; init; }

    /// <summary>The file it is written in, where that is another than the one drawn: a diagram's type.</summary>
    public string? File { get; init; }

    /// <summary>What it says, masked; none for one that says nothing.</summary>
    public string? Text { get; init; }

    /// <summary>How it stands where it can stand otherwise: on, chosen, open; none for one that can't.</summary>
    public string? State { get; init; }

    /// <summary>How deep a tree's row stands in its tree; none for anything else.</summary>
    public int? Depth { get; init; }

    /// <summary>The part it lies in, by its place in the picture's list; none for the root.</summary>
    public int? Holder { get; init; }

    public ElementLook Look { get; init; } = new();

    /// <summary>The parts with room in the view, and those nothing holds; one whose holder is left out stands under the nearest around it that isn't.</summary>
    public static IReadOnlyList<ShownPart> InSight(IReadOnlyList<ShownPart> parts, LookBox whole)
    {
        List<ShownPart> kept = [];
        // Where each part is among those kept, or of one left out, where its holder is: a part is told after what holds it.
        int?[] places = new int?[parts.Count];
        for (int i = 0; i < parts.Count; i++)
        {
            int? holder = parts[i].Holder is { } at ? places[at] : null;
            places[i] = holder;
            if (parts[i].Holder is null || parts[i].Box.Shared(whole) is { Width: > 0, Height: > 0 })
            {
                places[i] = kept.Count;
                kept.Add(parts[i] with { Holder = holder });
            }
        }
        return kept;
    }

    /// <summary>How a sentence names it: by its name, else by what it is and says.</summary>
    public string Called => Name ?? (Text is { } text ? $"{Type} \"{TextCuts.To(text, 40)}\"" : Line is { } line ? $"{Type} on line {Numbers.Said(line)}" : Type);
}

/// <summary>What a picture's words point out of a part, a fact of what is drawn and never a judgement of taste.</summary>
public enum ShownFault
{
    /// <summary>Something it lies in cuts it off.</summary>
    CutOff,

    /// <summary>Its words have less room than they ask for.</summary>
    WordsCut,

    /// <summary>Another control or text is drawn over the same place.</summary>
    Overlaps,

    /// <summary>Its words stand out from what is behind them less than WCAG asks (<see cref="ShownFacts.Asked"/>).</summary>
    Faint,
}

/// <summary>One thing pointed out: of which part, by its place in the list, and in words.</summary>
public sealed record ShownFact(ShownFault Fault, int Part, string Said)
{
    /// <summary>The other part it is about: what cuts it off, or what it overlaps.</summary>
    public int? Other { get; init; }
}
