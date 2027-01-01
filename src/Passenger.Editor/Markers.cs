using Passenger.Core;
using Passenger.Text;

namespace Passenger.Editor;

/// <summary>How a marked range is drawn: a wavy underline in the severity's colour, or for code the compiler calls
/// unnecessary (an unused using, a dead assignment) the text faded instead.</summary>
public enum MarkerKind
{
    Error,
    Warning,
    Info,
    Unnecessary,
}

/// <summary>A range the language service has something to say about, and what it says; <see cref="Link"/> is a page that
/// explains it (an ESLint rule's), which the words <see cref="LinkText"/> of the message stand for.</summary>
public readonly record struct Marker(TextRange Range, MarkerKind Kind, string Message)
{
    /// <summary>A marker whose message begins with the name its checker gives what it found (CS0168, UNUSED_VARIABLE), where
    /// it gives one.</summary>
    public static Marker Coded(TextRange range, MarkerKind kind, string? code, string said) =>
        code is { Length: > 0 } ? new Marker(range, kind, $"{code}: {said}") { Code = code } : new Marker(range, kind, said);

    /// <summary>The name its checker gives what it found, which its message begins with (<see cref="Coded"/>); null for none.</summary>
    public string? Code { get; init; }

    /// <summary>What it says in each reader's language, where Passenger's own check said it (a XAML file's, a feature's);
    /// <see cref="Message"/> is then its English. Null for a checker's own words, which read as written.</summary>
    public Words? Worded { get; init; }

    /// <summary>What it says as Words: <see cref="Worded"/> after its code as <see cref="Message"/> writes it, else its message
    /// as written; what a card, the error stripe or Problems shows of it.</summary>
    public Words Told => Worded is not { } worded ? Words.Verbatim(Message) : Code is { Length: > 0 } code ? MarkerWords.Coded(code, worded) : worded;

    /// <summary>What it says in the person's language (<see cref="Told"/>).</summary>
    public string Shown => Worded is null ? Message : Told.Shown;

    /// <summary>Whether it is shown shorter than its checker wrote it, types without their namespaces; <see cref="Message"/> is whole.</summary>
    public bool IsShort => Worded is { IsVerbatim: true } said && !Says(said.English);

    /// <summary>What it says with its kind and where it starts, a line and a column counted from 1, as the words of a card at
    /// the caret read it.</summary>
    public Words ToldAt(int line, int column) => MarkerWords.ToldAt(Kind switch
    {
        MarkerKind.Error => "error",
        MarkerKind.Warning => "warning",
        MarkerKind.Unnecessary => "unnecessary",
        _ => "other",
    }, line.ToString(System.Globalization.CultureInfo.InvariantCulture), column.ToString(System.Globalization.CultureInfo.InvariantCulture), Told);

    /// <summary>What it says without its code, written anew at each read where its message begins with one.</summary>
    public string Said => Message[SaidFrom..];

    /// <summary>Whether what it says without its code (<see cref="Said"/>) is <paramref name="words"/>, compared in its message
    /// as it stands, so looking through thousands of markers writes none of their words.</summary>
    public bool Says(string words) => Message.AsSpan(SaidFrom).SequenceEqual(words);

    /// <summary>Where in its message what it says begins, after its code.</summary>
    private int SaidFrom => Code is { } code && Message.StartsWith(code, StringComparison.Ordinal) && Message.AsSpan(code.Length).StartsWith(": ") ? code.Length + 2 : 0;

    public Uri? Link { get; init; }

    /// <summary>Whether its text is faded beside its line, as unnecessary code is: code its checker warns is never used.</summary>
    public bool Faded { get; init; }

    public string? LinkText { get; init; }

    /// <summary>Where its start goes when text is typed at it while it holds text: <see cref="AnchorGravity.Before"/> takes
    /// the text in, as a squiggle under a word takes what is typed onto that word; <see cref="AnchorGravity.After"/> leaves
    /// the text before it.</summary>
    public AnchorGravity StartGravity { get; init; }
}
