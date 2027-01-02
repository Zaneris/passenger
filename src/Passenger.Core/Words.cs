using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Resources;
using System.Text;

namespace Passenger.Core;

/// <summary>Words a person or an agent reads, kept as what they say (a resource's key and its arguments) until they are said
/// in a language: <see cref="Shown"/> in the person's (<see cref="UiLanguage.InForce"/>), <see cref="English"/> for an
/// agent and a log, so one refusal reads in both. Each resource's words are a message as ICU's MessageFormat writes it
/// (<see cref="MessagePattern"/>): its arguments named, a count choosing its words by the language's CLDR plural rules,
/// numbers and dates written in the asked culture. A translation is read from the nearest carried culture of the chain that
/// gives the key, and passed over where its arguments are not the English's. A string converts into verbatim words: a
/// name, said as it is in every language. A while, a size, a number or a list is said by each language's own patterns
/// (<see cref="LanguagePatterns"/>), Passenger's own in English.</summary>
public sealed class Words : IEquatable<Words>
{
    /// <summary>Where Core's own resources are named, which every process reads from Core.</summary>
    private const string CoreNamespace = "Passenger.Core.";

    private static readonly ConcurrentDictionary<(ResourceManager Resources, string Culture), ResourceSet?> Sets = new();
    private static readonly ConcurrentDictionary<string, MessagePattern?> Patterns = new(StringComparer.Ordinal);
    private static readonly ConcurrentDictionary<(ResourceManager Resources, string Key, string Culture), bool> Fits = new();
    private static readonly ConcurrentDictionary<(System.Reflection.Assembly Home, string Name), ResourceManager> Kept = new();

    /// <summary>The widest kept words are padded to again: a column's, so no width another process sends fills memory.</summary>
    private const int MostPadded = 64;

    private readonly ResourceManager? resources;
    private readonly string name;
    private readonly (string Name, object? Value)[] arguments;
    private readonly ISaid? patterned;

    /// <summary>A resource's words with its arguments by name, as the generated members make them.</summary>
    public Words(ResourceManager resources, string name, params (string Name, object? Value)[] arguments)
    {
        this.resources = resources;
        this.name = name;
        this.arguments = arguments;
    }

    private Words(string verbatim)
    {
        name = verbatim;
        arguments = [];
    }

    private Words(ISaid said)
    {
        name = string.Empty;
        arguments = [];
        patterned = said;
    }

    /// <summary>Words said by each language's own patterns rather than a resource's message.</summary>
    internal static Words Of(ISaid said) => new(said);

    /// <summary>Names as verbatim words each, for a list said in the person's language
    /// (<see cref="Plural.Listed(IReadOnlyList{Words})"/>).</summary>
    public static IReadOnlyList<Words> Names(IEnumerable<string> names) => [.. names.Select(Verbatim)];

    /// <summary>Verbatim words: a name, a path, a program's message, said as written in every language.</summary>
    public static Words Verbatim(string text) => new(text);

    /// <summary>Code shown as code (an attribute as C# writes it, a call), said as written in every language, its names and
    /// keywords the language's own.</summary>
    public static Words Code([VerbatimWords("code, as its language writes it in every language")] string code) => new(code);

    /// <summary>An enum's value by the name code gives it (a processor's, a Godot type's, an IL operand's), said as written in
    /// every language, as its documentation names it: never words a person reads as English.</summary>
    public static Words Named<T>(T value)
        where T : struct, Enum => new(value.ToString());

    /// <summary>Verbatim words, as <see cref="Verbatim"/> makes them; none from none.</summary>
    [return: NotNullIfNotNull(nameof(verbatim))]
    public static implicit operator Words?(string? verbatim) => verbatim is null ? null : new(verbatim);

    /// <summary>Whether these are verbatim words rather than a resource's or a language's patterns'.</summary>
    public bool IsVerbatim => resources is null && patterned is null;

    /// <summary>Whether these are a resource's words with nothing put in them, so only ever as long as they are written in
    /// each language: no name, which may be of any length.</summary>
    public bool IsFixed => resources is not null && arguments.Length == 0;

    /// <summary>Whether these are verbatim words with nothing in them: nothing to say.</summary>
    public bool IsEmpty => IsVerbatim && name.Length == 0;

    /// <summary>The resource's key, or the verbatim text.</summary>
    public string Key => name;

    /// <summary>The words in the person's language.</summary>
    public string Shown => In(UiLanguage.InForce);

    /// <summary>The words in English, as an agent's answer and a log say them.</summary>
    public string English => In(UiLanguage.English);

    /// <summary>The words in <paramref name="language"/>.</summary>
    public string In(UiLanguage language) => IsVerbatim ? name : language.Pseudo is null ? Unpadded(language) : PseudoWords.Padded(Unpadded(language));

    /// <summary>Where the longest name put in these words (a test's, a file's, a branch's) stands in them as <see cref="In"/>
    /// says them, known by the argument it is, whatever quotes the language writes round it and whichever side of it its
    /// words stand. Null where they are no resource's words, or hold no name.</summary>
    public (int Start, int Length)? NameIn(UiLanguage language)
    {
        if (resources is null)
        {
            return null;
        }
        List<(int Start, int Length)> names = [];
        (MessagePattern pattern, CultureInfo written) = Pattern(language);
        Write(new StringBuilder(), pattern.Parts, language, written, null, names);
        if (names.Count == 0)
        {
            return null;
        }
        (int start, int length) = names.MaxBy(n => n.Length);
        return (language.Pseudo is null ? start : start + PseudoWords.Before, length);
    }

    /// <summary>These words without <paramref name="ending"/> where they end in it, in every language: an action's title
    /// without the "…" that says it asks more, as the popup it opens is titled.</summary>
    public Words TrimmedEnd(char ending) => WithoutEnd(ending.ToString());

    /// <summary>What ends a sentence in the languages Passenger speaks: Japanese and Chinese, and Hindi and Punjabi, have marks of their own.</summary>
    private const string FullStops = ".。।";

    /// <summary>These words without the full stop they end in, as each language writes one: a sentence to be said before another, by words that end it themselves.</summary>
    public Words WithoutFullStop() => WithoutEnd(FullStops);

    private Words WithoutEnd(string endings) => IsVerbatim ? new(name.TrimEnd(endings.ToCharArray())) : new(new SaidTrimmed(this, endings));

    /// <summary>These words with their first letter in upper case as each language writes it: a clause said as a sentence
    /// of its own (a failure's reason as its message).</summary>
    public Words Capitalized() => IsVerbatim ? new(Upper(name, CultureInfo.InvariantCulture)) : new(new SaidCapitalized(this));

    /// <summary>These words padded on the left with spaces to <paramref name="width"/> characters in every language: a
    /// number in a column of them, its last digits lined up under the others'.</summary>
    public Words PaddedLeft(int width) => IsVerbatim ? new(name.PadLeft(width)) : new(new SaidPadded(this, width));

    /// <summary>These words in every language but English, where <paramref name="english"/> is said as written: another
    /// program's message, which a log and an agent read as it wrote it, said in Passenger's words to a person who reads
    /// another language (<see cref="SystemFailures"/>).</summary>
    public Words InEnglishAs(string english) => new(new SaidInEnglishAs(this, english));

    /// <summary>One thing named two ways: <paramref name="both"/>, made of <paramref name="first"/> and <paramref
    /// name="second"/>, in each language where those say otherwise, and <paramref name="first"/> alone where they say the
    /// same or <paramref name="second"/> says nothing: a language's own name and its name in the reader's ("Deutsch —
    /// German"), its own alone in itself.</summary>
    public static Words Unrepeated(Words both, Words first, Words second) => new(new SaidUnrepeated(both, first, second));

    /// <summary>Words said one after another with <paramref name="separator"/> between them, written the same in every
    /// language: a shortcut's keys ("Ctrl+S", "Strg+S"), each said in the language; verbatim where every part is.</summary>
    public static Words Joined(string separator, params IReadOnlyList<Words> parts) =>
        parts.All(p => p.IsVerbatim) ? new(string.Join(separator, parts.Select(p => p.name))) : new(new SaidJoined([.. parts], separator));

    private static string Upper(string text, CultureInfo culture) => text.Length == 0 ? text : string.Concat(text[..1].ToUpper(culture), text[1..]);

    /// <summary>These words with their first letter in lower case as each language writes it: a sentence said as a clause
    /// after another (a note after what a search found).</summary>
    public Words Uncapitalized() => IsVerbatim ? new(Lower(name, CultureInfo.InvariantCulture)) : new(new SaidUncapitalized(this));

    private static string Lower(string text, CultureInfo culture) => text.Length == 0 ? text : string.Concat(text[..1].ToLower(culture), text[1..]);

    /// <summary>The words in <paramref name="language"/>, the pseudo-locale's accented but not yet lengthened and bracketed:
    /// words said inside other words.</summary>
    internal string Unpadded(UiLanguage language)
    {
        if (patterned is not null)
        {
            string text = patterned.In(language);
            return language.Pseudo is null ? text : PseudoWords.Accented(text);
        }
        if (resources is null)
        {
            return name;
        }
        (MessagePattern pattern, CultureInfo written) = Pattern(language);
        StringBuilder said = new();
        Write(said, pattern.Parts, language, written, null);
        return said.ToString();
    }

    private sealed record SaidTrimmed(Words Trimmed, string Endings) : ISaid
    {
        public string In(UiLanguage language) => Trimmed.Unpadded(language).TrimEnd(Endings.ToCharArray());

        public KeptSaid Keep() => new("trimmed", Items: [Trimmed.Keep()], Ending: Endings);
    }

    private sealed record SaidInEnglishAs(Words Translated, string English) : ISaid
    {
        public string In(UiLanguage language) => language.IsEnglish ? English : Translated.Unpadded(language);

        public KeptSaid Keep() => new("english", Items: [Translated.Keep()], Text: English);
    }

    private sealed record SaidUnrepeated(Words Both, Words First, Words Second) : ISaid
    {
        public string In(UiLanguage language) =>
            First.Unpadded(language) is var first && Second.Unpadded(language) is { Length: > 0 } second && second != first ? Both.Unpadded(language) : first;

        public KeptSaid Keep() => new("unrepeated", Items: [Both.Keep(), First.Keep(), Second.Keep()]);
    }

    private sealed record SaidJoined(Words[] Parts, string Separator) : ISaid
    {
        public string In(UiLanguage language) => string.Join(Separator, Parts.Select(p => p.Unpadded(language)));

        public KeptSaid Keep() => new("joined", Items: [.. Parts.Select(p => p.Keep())], Text: Separator);

        public bool Equals(SaidJoined? other) => other is not null && Separator == other.Separator && Parts.SequenceEqual(other.Parts);

        public override int GetHashCode() => HashCode.Combine(Separator, Parts.Length);
    }

    private sealed record SaidPadded(Words Padded, int Width) : ISaid
    {
        public string In(UiLanguage language) => Padded.Unpadded(language).PadLeft(Width);

        public KeptSaid Keep() => new("padded", Places: Width, Items: [Padded.Keep()]);
    }

    private sealed record SaidCapitalized(Words Clause) : ISaid
    {
        public string In(UiLanguage language) => Upper(Clause.Unpadded(language), language.Formats);

        public KeptSaid Keep() => new("capitalized", Items: [Clause.Keep()]);
    }

    private sealed record SaidUncapitalized(Words Sentence) : ISaid
    {
        public string In(UiLanguage language) => Lower(Sentence.Unpadded(language), language.Formats);

        public KeptSaid Keep() => new("uncapitalized", Items: [Sentence.Keep()]);
    }

    public override string ToString() => Shown;

    public bool Equals(Words? other) => other is not null && ReferenceEquals(resources, other.resources) && name == other.name
        && Equals(patterned, other.patterned) && arguments.SequenceEqual(other.arguments);

    public override bool Equals(object? obj) => obj is Words other && Equals(other);

    public override int GetHashCode() => HashCode.Combine(resources, name, patterned, arguments.Length);

    /// <summary>Whether both are the same words (<see cref="Equals(Words?)"/>), as a refusal compared with the one expected is.</summary>
    public static bool operator ==(Words? left, Words? right) => left is null ? right is null : left.Equals(right);

    public static bool operator !=(Words? left, Words? right) => !(left == right);

    /// <summary>These words as a later session or another process says them again (<see cref="KeptWords"/>): a resource's by
    /// its resources' name, its key and its arguments, each kept in turn; words a language's own patterns say by what they
    /// say (<see cref="KeptSaid"/>); verbatim words as written.</summary>
    public KeptWords Keep() => resources is { } own
        ? new KeptWords(English, own.BaseName, name, [.. arguments.Select(a => KeptArgument.Of(a.Name, a.Value))])
        : new KeptWords(IsVerbatim ? name : English, Said: patterned?.Keep());

    /// <summary>Words <see cref="Keep"/> kept, said again: their resources read from <paramref name="home"/>, the assembly
    /// that carries them; their English as kept where the key is no longer there or takes other arguments.</summary>
    public static Words Of(KeptWords kept, System.Reflection.Assembly home)
    {
        if (kept.Said is { } said)
        {
            return Remade(said, home) ?? Verbatim(kept.English);
        }
        if (kept is not { Resources: { } named, Key: { } key })
        {
            return Verbatim(kept.English);
        }
        // Core's own words are carried by every process, so whichever home is given reads them from Core.
        ResourceManager resources = Kept.GetOrAdd((named.StartsWith(CoreNamespace, StringComparison.Ordinal) ? typeof(Words).Assembly : home, named),
            at => new ResourceManager(at.Name, at.Home));
        string? english;
        try
        {
            english = resources.GetString(key, CultureInfo.InvariantCulture);
        }
        catch (MissingManifestResourceException)
        {
            english = null;
        }
        (string Name, object? Value)[] given = [.. (kept.Arguments ?? []).Select(a => (a.Name, a.Value(home)))];
        return english is not null && Parsed(english) is { } pattern
            && pattern.Arguments.Select(a => a.Name).Order(StringComparer.Ordinal).SequenceEqual(given.Select(g => g.Name).Order(StringComparer.Ordinal))
            ? new Words(resources, key, given) : Verbatim(kept.English);
    }

    /// <summary>Words a language's own patterns say, made again as they were kept; null for a kind this build does not know,
    /// or for a value no pattern takes (a while past a TimeSpan's, places past a number's), as another process may keep.</summary>
    private static Words? Remade(KeptSaid said, System.Reflection.Assembly home)
    {
        IReadOnlyList<Words> items = [.. (said.Items ?? []).Select(i => Of(i, home))];
        bool places = said.Places is null or (>= 0 and <= Numbers.MostPlaces);
        return (said.Kind, said.Value) switch
        {
            ("while", double milliseconds) when Math.Abs(milliseconds) < TimeSpan.MaxValue.TotalMilliseconds => Durations.Words(TimeSpan.FromMilliseconds(milliseconds)),
            ("size", double bytes) when Math.Abs(bytes) < long.MaxValue => Sizes.Words((long)bytes),
            ("number", double value) when places => Numbers.Words(value, said.Places ?? 0),
            ("column", double value) when places => Numbers.Column(value, said.Places ?? 0),
            ("percent", double value) when places => Numbers.Percent(value, said.Places ?? 0),
            ("padded", _) when items.Count == 1 && said.Places is { } width and >= 0 and <= MostPadded => items[0].PaddedLeft(width),
            ("english", _) when items.Count == 1 && said.Text is { } english => items[0].InEnglishAs(english),
            ("unrepeated", _) when items.Count == 3 => Unrepeated(items[0], items[1], items[2]),
            ("joined", _) when said.Text is { } separator => Joined(separator, items),
            ("list", _) => Plural.Listed(items),
            ("either", _) => Plural.Either(items),
            ("trimmed", _) when items.Count == 1 && said.Ending is { Length: > 0 } endings => items[0].WithoutEnd(endings),
            ("capitalized", _) when items.Count == 1 => items[0].Capitalized(),
            ("uncapitalized", _) when items.Count == 1 => items[0].Uncapitalized(),
            ("language", _) when items is [{ IsVerbatim: true } culture] => CultureNames.Words(culture.Key),
            ("moment", _) when said.Text is { } written && DateTime.TryParse(written, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out DateTime at)
                && Enum.IsDefined((MomentParts)(said.Places ?? 0)) => Moments.Shown(at, (MomentParts)(said.Places ?? 0)),
            _ => null,
        };
    }

    /// <summary>The message read in the nearest culture of <paramref name="language"/>'s chain that gives the key with the
    /// English's arguments, else the English, and the culture it is written in (the invariant one for English).</summary>
    [VerbatimWords("a message pattern written wrongly in a .resx, which the build refuses before any reader meets it")]
    private (MessagePattern Pattern, CultureInfo Written) Pattern(UiLanguage language)
    {
        MessagePattern english = Parsed(Set(CultureInfo.InvariantCulture)?.GetString(name)
            ?? throw new MissingManifestResourceException($"{resources!.BaseName} has no words named {name}"))
            ?? throw new FormatException($"{resources!.BaseName}'s {name} is no message");
        if (language.Reached is null)
        {
            return (english, CultureInfo.InvariantCulture);
        }
        foreach (CultureInfo step in UiLanguage.Chain(language.Asked))
        {
            if (Set(step)?.GetString(name) is { } translated && Parsed(translated) is { } pattern && Fit(step, english, pattern))
            {
                return (pattern, step);
            }
        }
        return (english, CultureInfo.InvariantCulture);
    }

    /// <summary>The culture's own set of the resource's words, without its parents', kept once looked for.</summary>
    private ResourceSet? Set(CultureInfo culture) =>
        Sets.GetOrAdd((resources!, culture.Name), static (key, culture) => key.Resources.GetResourceSet(culture, true, false), culture);

    private static MessagePattern? Parsed(string text) => Patterns.GetOrAdd(text, read =>
    {
        try
        {
            return MessagePattern.Parse(read);
        }
        catch (FormatException)
        {
            return null;
        }
    });

    /// <summary>Whether a translation names the English's arguments, no more and no fewer.</summary>
    private bool Fit(CultureInfo culture, MessagePattern english, MessagePattern translated) => Fits.GetOrAdd((resources!, name, culture.Name), static (_, read) =>
        read.English.Arguments.Select(a => a.Name).Order(StringComparer.Ordinal).SequenceEqual(read.Translated.Arguments.Select(a => a.Name).Order(StringComparer.Ordinal)),
        (English: english, Translated: translated));

    /// <param name="names">Where each name said stands, told here as it is written; null where nobody asks.</param>
    private void Write(StringBuilder said, IReadOnlyList<MessagePart> parts, UiLanguage language, CultureInfo written, string? count, List<(int Start, int Length)>? names = null)
    {
        foreach (MessagePart part in parts)
        {
            switch (part)
            {
                case TextPart text:
                    said.Append(language.Pseudo is null ? text.Text : PseudoWords.Accented(text.Text));
                    break;
                case CountPart:
                    said.Append(count);
                    break;
                case ArgumentPart argument:
                    WriteArgument(said, argument, Value(argument.Name), language, written, names);
                    break;
            }
        }
    }

    private void WriteArgument(StringBuilder said, ArgumentPart argument, object? value, UiLanguage language, CultureInfo written, List<(int Start, int Length)>? names)
    {
        switch (argument.Kind)
        {
            case ArgumentKind.Plural:
                double number = Number(value);
                string exactly = "=" + number.ToString("0.###", CultureInfo.InvariantCulture);
                string category = PluralRules.Of(written, number, Places(number));
                MessageCase chosen = argument.Cases.FirstOrDefault(c => c.Key == exactly)
                    ?? argument.Cases.FirstOrDefault(c => c.Key == category) ?? argument.Cases.First(c => c.Key == "other");
                Write(said, chosen.Parts, language, written, Number(number, language, argument.Style), names);
                break;
            case ArgumentKind.Select:
                string choice = value?.ToString() ?? string.Empty;
                Write(said, (argument.Cases.FirstOrDefault(c => c.Key == choice) ?? argument.Cases.First(c => c.Key == "other")).Parts, language, written, null, names);
                break;
            case ArgumentKind.Number:
                said.Append(Number(Number(value), language, argument.Style));
                break;
            case ArgumentKind.Date or ArgumentKind.Time:
                said.Append(Moment(value, argument.Kind, argument.Style, language));
                break;
            default:
                int start = said.Length;
                said.Append(value switch
                {
                    null => string.Empty,
                    Words words => words.In(language),
                    string text => text,
                    DateTimeOffset or DateTime => Moment(value, ArgumentKind.Date, "short", language),
                    IConvertible convertible when convertible.GetTypeCode() is >= TypeCode.SByte and <= TypeCode.Decimal => Number(Number(value), language, string.Empty),
                    _ => Convert.ToString(value, CultureInfo.InvariantCulture),
                });
                if (names is not null && said.Length > start && value is string or Words { IsFixed: false })
                {
                    (int inside, int length) = (value as Words)?.NameIn(language) ?? (0, said.Length - start);
                    names.Add((start + inside, length));
                }
                break;
        }
    }

    private object? Value(string argument)
    {
        foreach ((string named, object? value) in arguments)
        {
            if (named == argument)
            {
                return value;
            }
        }
        throw new ArgumentException($"{resources!.BaseName}'s {name} takes {{{argument}}}, which it was not given");
    }

    private static double Number(object? value) => value is IConvertible convertible ? convertible.ToDouble(CultureInfo.InvariantCulture) : 0;

    /// <summary>The digits after the point a number is written with, at most three.</summary>
    private static int Places(double number)
    {
        string written = number.ToString("0.###", CultureInfo.InvariantCulture);
        int point = written.IndexOf('.', StringComparison.Ordinal);
        return point < 0 ? 0 : written.Length - point - 1;
    }

    /// <summary>A number as the language writes it: Passenger's own digits for English (<see cref="Numbers"/>), else the
    /// asked culture's, a whole number for the integer style.</summary>
    private static string Number(double number, UiLanguage language, string style)
    {
        double shown = style == "integer" ? Math.Round(number, MidpointRounding.AwayFromZero) : number;
        return language.Reached is null ? Numbers.Said(shown, 3) : shown.ToString("#,0.###", language.Formats);
    }

    /// <summary>A message's date or time argument as <see cref="Moments"/> writes it: a date's day, a time's clock to the
    /// minute in the short style, else to the second.</summary>
    private static string Moment(object? value, ArgumentKind kind, string style, UiLanguage language)
    {
        DateTime at = value switch
        {
            DateTimeOffset offset => offset.LocalDateTime,
            DateTime time => time,
            _ => default,
        };
        MomentParts parts = (kind, style) switch
        {
            (ArgumentKind.Date, _) => MomentParts.Day,
            (_, "short" or "") => MomentParts.Clock,
            _ => MomentParts.ClockSeconds,
        };
        return Moments.Written(at, parts, language);
    }
}

/// <summary>What words say by a language's own patterns rather than a resource's message (a while, a size, a number, a list),
/// equal to another saying the same.</summary>
internal interface ISaid
{
    /// <summary>What it says in <paramref name="language"/>: Passenger's own English where no carried language is reached.</summary>
    string In(UiLanguage language);

    /// <summary>What it says, kept to be said again (<see cref="KeptSaid"/>).</summary>
    KeptSaid Keep();
}

/// <summary>The pseudo-locale's words: each letter accented, the whole made 40% longer and bracketed, so words that are
/// not a resource's, or that a layout cuts short, show themselves.</summary>
internal static class PseudoWords
{
    private const string Plain = "abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ";
    private const string Marked = "åƀçđéƒĝĥîĵķļɱñöþǫŕšţûṽŵẋýžÅƁÇĐÉƑĜĤÎĴĶĻṀÑÖÞǪŔŠŢÛṼŴẊÝŽ";

    /// <summary>How far into the padded text its words stand, past the bracket before them.</summary>
    public const int Before = 1;

    public static string Accented(string text) => string.Create(text.Length, text, (into, from) =>
    {
        for (int i = 0; i < from.Length; i++)
        {
            int at = Plain.IndexOf(from[i], StringComparison.Ordinal);
            into[i] = at < 0 ? from[i] : Marked[at];
        }
    });

    public static string Padded(string text)
    {
        int more = (int)Math.Ceiling(text.Length * 0.4);
        StringBuilder padded = new("[");
        padded.Append(text);
        if (more > 0)
        {
            padded.Append('·');
            for (int i = 0; i < more - 1; i++)
            {
                padded.Append(text.Length > 0 && !char.IsWhiteSpace(text[i % text.Length]) ? text[i % text.Length] : '·');
            }
        }
        return padded.Append(']').ToString();
    }
}
