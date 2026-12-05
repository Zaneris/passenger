using System.Globalization;

namespace Passenger.Core;

/// <summary>Words kept to be said again in a later session (a state file's why) or by another process (the debugger's
/// answer), as what they say rather than a sentence in one language: a resource's words by their resources' name, their key
/// and their arguments, each argument kept as it was given; words a language's own patterns say by what they say
/// (<see cref="Said"/>); verbatim words as written. <see cref="English"/> is what is said where the key or its arguments
/// are no longer the resource's. Made by <see cref="Words.Keep"/>, said again by <see cref="Words.Of(KeptWords, System.Reflection.Assembly)"/>.</summary>
public sealed record KeptWords(string English, string? Resources = null, string? Key = null, IReadOnlyList<KeptArgument>? Arguments = null, KeptSaid? Said = null);

/// <summary>Words a language's own patterns say, kept as what they say: a while (<c>while</c>, its milliseconds), a size
/// (<c>size</c>, its bytes), a number (<c>number</c>, with its places; <c>column</c> and <c>percent</c> to exactly them), words
/// padded to a width (<c>padded</c>, the width its places), said in English as another program wrote them (<c>english</c>,
/// that English its <see cref="Text"/>), listed or offered as a choice (<c>list</c>, <c>either</c>, each item kept), joined
/// by a separator (<c>joined</c>, the separator its <see cref="Text"/>), words with their last character taken off or their
/// first made upper or lower case (<c>trimmed</c>, its <see cref="Ending"/>, <c>capitalized</c> and <c>uncapitalized</c>, the
/// words their one item), and a culture's language (<c>language</c>, its tag the one item, as written), and a moment
/// (<c>moment</c>, its local reading as ISO 8601 writes it its <see cref="Text"/>, how much of it is shown,
/// <see cref="MomentParts"/>, its places).</summary>
public sealed record KeptSaid(string Kind, double? Value = null, int? Places = null, IReadOnlyList<KeptWords>? Items = null, string? Ending = null,
    string? Text = null);

/// <summary>An argument of <see cref="KeptWords"/>: words kept in turn, a number, a moment, or text as written.</summary>
public sealed record KeptArgument(string Name, string? Text = null, double? Number = null, DateTimeOffset? Moment = null, KeptWords? Words = null)
{
    /// <summary>An argument's value as it is kept.</summary>
    internal static KeptArgument Of(string name, object? value) => value switch
    {
        null => new(name),
        Words words => new(name, Words: words.Keep()),
        string text => new(name, Text: text),
        DateTimeOffset moment => new(name, Moment: moment),
        DateTime time => new(name, Moment: new DateTimeOffset(time)),
        IConvertible number when number.GetTypeCode() is >= TypeCode.SByte and <= TypeCode.Decimal => new(name, Number: number.ToDouble(CultureInfo.InvariantCulture)),
        _ => new(name, Text: Convert.ToString(value, CultureInfo.InvariantCulture)),
    };

    /// <summary>The value as words are given it again.</summary>
    internal object? Value(System.Reflection.Assembly home) => Words is { } words ? Passenger.Core.Words.Of(words, home) : Text ?? (object?)Number ?? Moment;
}
