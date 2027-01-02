using System.Globalization;

namespace Passenger.App.Database;

/// <summary>Whether a text fits a column's type, the one answer a cell being left, Submit, an import's preview and the import
/// take. What a type takes is its engine's to say (<see cref="DatabaseEngine.Takes"/>), and only what is surely none of it
/// doesn't fit: a type unknown, a number out of its range or a date in a form a server might read are the database's to judge.</summary>
public sealed partial class ColumnFit
{
    /// <summary>The words a database reads as a date or a time with no digit in them.</summary>
    private static readonly HashSet<string> DatedWords = new(StringComparer.OrdinalIgnoreCase)
        { "now", "today", "tomorrow", "yesterday", "epoch", "infinity", "-infinity", "+infinity", "inf", "-inf", "allballs" };

    /// <summary>The words PostgreSQL reads as true or false, by their beginnings too.</summary>
    private static readonly string[] Truths = ["true", "false", "yes", "no", "on", "off"];

    private readonly DatabaseEngine engine;
    private readonly ColumnTakes? takes;

    /// <param name="type">The column's type as its database names it.</param>
    /// <param name="inFile">Whether the text is a file's, which holds bytes as Base64 or 0x-hex.</param>
    /// <param name="nullable">Whether the column takes NULL.</param>
    public ColumnFit(DatabaseKind kind, string column, string type, bool inFile = false, bool nullable = true)
    {
        engine = kind.Engine;
        Column = column;
        Type = type;
        Nullable = nullable;
        takes = inFile && ImportTypes.IsBinary(typeof(object), type) ? ColumnTakes.Bytes : engine.Takes(type);
    }

    public string Column { get; }

    public string Type { get; }

    public bool Nullable { get; }

    /// <summary>What a cell of it cleared holds: empty text where it holds text, else NULL where it takes that, else empty text,
    /// which may not fit.</summary>
    public string? Cleared => engine.IsText(Type) || !Nullable ? string.Empty : null;

    /// <summary>Whether any text can be told not to fit it.</summary>
    public bool Judges => takes is not null;

    /// <summary>Whether it holds days.</summary>
    public bool IsDated => takes is ColumnTakes.Date or ColumnTakes.DateAndTime;

    /// <summary>Whether a text fits, as NULL (no text) always does.</summary>
    public bool Fits(string? text) => text is null || takes is not { } wanted || Reads(wanted, text);

    private bool Reads(ColumnTakes wanted, string text)
    {
        string value = text.Trim();
        return (value.Length > 0 || wanted == ColumnTakes.Bytes) && wanted switch
        {
            ColumnTakes.WholeNumber => engine.ReadsNumber(text, whole: true),
            ColumnTakes.Number => engine.ReadsNumber(text, whole: false),
            ColumnTakes.TrueOrFalse => ImportTypes.Truth(value) is not null
                || engine.SpeaksPostgres && Truths.Count(t => t.StartsWith(value, StringComparison.OrdinalIgnoreCase)) == 1 || engine.ReadsNumber(text, whole: false),
            ColumnTakes.Guid => Guid.TryParse(value, CultureInfo.InvariantCulture, out _)
                || value.Count(char.IsAsciiHexDigit) == 32 && value.All(c => char.IsAsciiHexDigit(c) || c is '-' or '{' or '}'),
            ColumnTakes.Bytes => ImportTypes.TryConvert(value, typeof(byte[]), out _),
            _ => value.Any(char.IsAsciiDigit) || DatedWords.Contains(value),
        };
    }
}
