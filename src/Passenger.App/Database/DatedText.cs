using System.Globalization;
using System.Text.RegularExpressions;

namespace Passenger.App.Database;

/// <summary>A date or a time as a file or a cell writes it, and whether it can be read one way alone. With its day and its month both in figures before
/// the year (<c>03.04.2025</c>) it can't: a file's are read in one order for a whole column (<see cref="DateOrder"/>), and a cell's by the database.</summary>
public static partial class DatedText
{
    /// <summary>Whether a text is a day that reads one way: its year first, or its month a word and its year in four digits, whatever time follows.</summary>
    public static bool IsOneWay(string text) => YearFirst().IsMatch(text) || MonthNamed().IsMatch(text);

    /// <summary>Whether a text is a time of day, its hour and minutes at least, as a column of a length of time takes it too: a number alone is whatever
    /// its database reads in it, and more than a day is none.</summary>
    public static bool IsClock(string text) => Clock().IsMatch(text);

    /// <summary>The figures of a day written with its year last, in the order they stand, and the time after them; null for any other text.</summary>
    public static (int First, int Second, int Year, string Time)? Figures(string? text) =>
        text is not null && YearLast().Match(text.Trim()) is { Success: true } read && read.Groups[2].Value == read.Groups[4].Value
            ? (Number(read.Groups[1]), Number(read.Groups[3]), Number(read.Groups[5]), read.Groups[6].Value.Trim(' ', 'T', ',')) : null;

    /// <summary>A day written with its year last as <c>yyyy-MM-dd</c>, its time as it stands; null where it is none in that order.</summary>
    public static string? YearBefore(string? text, bool dayFirst)
    {
        if (Figures(text) is not (int first, int second, int year, string time))
        {
            return null;
        }
        (int month, int day) = dayFirst ? (second, first) : (first, second);
        if (month is < 1 or > 12 || year < 1 || day < 1 || day > DateTime.DaysInMonth(year, month))
        {
            return null;
        }
        string date = new DateOnly(year, month, day).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        return time.Length == 0 ? date : $"{date} {time}";
    }

    private static int Number(Group digits) => int.Parse(digits.ValueSpan, NumberStyles.None, CultureInfo.InvariantCulture);

    [GeneratedRegex(@"^\d{4}[-/.]\d{1,2}[-/.]\d{1,2}($|[ T])", RegexOptions.CultureInvariant | RegexOptions.NonBacktracking)]
    private static partial Regex YearFirst();

    [GeneratedRegex(@"^(\d{1,2}[ -]+(jan|feb|mar|apr|may|jun|jul|aug|sep|oct|nov|dec)[a-z]*\.?[ ,-]+\d{4}|(jan|feb|mar|apr|may|jun|jul|aug|sep|oct|nov|dec)[a-z]*\.? +\d{1,2},? +\d{4})($|[ T,])",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking)]
    private static partial Regex MonthNamed();

    [GeneratedRegex(@"^(\d{1,2})([-/.])(\d{1,2})([-/.])(\d{4})($|[ T,].*$)", RegexOptions.CultureInvariant | RegexOptions.NonBacktracking)]
    private static partial Regex YearLast();

    [GeneratedRegex(@"^([01]?\d|2[0-3]):[0-5]\d(:[0-5]\d(\.\d{1,7})?)?$", RegexOptions.CultureInvariant | RegexOptions.NonBacktracking)]
    private static partial Regex Clock();
}

/// <summary>The order a file's column writes its days and months in, where its figures stand before the year: told by any past 12, which is a day, by all
/// of the file's rows, and the person's to say where there is none.</summary>
public sealed class DateOrder
{
    private bool first;
    private bool second;

    /// <summary>The first day that reads two ways, as the file writes it; null for none.</summary>
    public string? TwoWays { get; private set; }

    /// <summary>Whether its days come first, or its months (false); null where nothing tells, or rows tell both, which no one order reads.</summary>
    public bool? DayFirst => first == second ? null : first;

    /// <summary>Whether the file's rows tell both orders, so that none reads them all.</summary>
    public bool IsMixed => first && second;

    /// <summary>Whether the person is to say which it is.</summary>
    public bool IsAsked => !first && !second && TwoWays is not null;

    public void See(string? text)
    {
        if (DatedText.Figures(text) is not (int one, int two, _, _))
        {
            return;
        }
        first |= one > 12;
        second |= two > 12;
        // One that is no day, as 00.05.2025, is no question either.
        if (one != two && DatedText.YearBefore(text, dayFirst: true) is not null && DatedText.YearBefore(text, dayFirst: false) is not null)
        {
            TwoWays ??= text!.Trim();
        }
    }
}
