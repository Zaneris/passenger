using System.Globalization;

namespace Passenger.Core;

/// <summary>Words kept to be said again in a later session (a state file's why), as what they say rather than a sentence
/// in one language: a resource's words by their resources' name, their key and their arguments, each argument kept as
/// it was given; verbatim words as written. <see cref="English"/> is what a later session says where the key or its
/// arguments are no longer the resource's. Made by <see cref="Words.Keep"/>, said again by <see cref="Words.Of(KeptWords, System.Reflection.Assembly)"/>.</summary>
public sealed record KeptWords(string English, string? Resources = null, string? Key = null, IReadOnlyList<KeptArgument>? Arguments = null);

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
