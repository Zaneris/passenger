using System.Globalization;

namespace Passenger.WindowsForms.SqlServer;

/// <summary>Dates and times as the store holds them, each a whole number in time's order: a date its days since the year 1, a time and a
/// datetime2 their ticks, a datetime the three hundredths of a second since 1900 and a smalldatetime its minutes.</summary>
internal static class Moments
{
    private const long PerDay = 24 * 60 * 60 * 300;
    private const int CenturyTurns = 50;
    private static readonly DateTime Start = new(1900, 1, 1), FirstOfDateTime = new(1753, 1, 1), LastOfDateTime = new(9999, 12, 31, 23, 59, 59, 997);
    private static readonly string[] Months = CultureInfo.InvariantCulture.DateTimeFormat.MonthNames[..12];

    /// <summary>A stored value as a moment; a time is on SQL Server's first day.</summary>
    public static DateTime Read(object value, SqlKind kind)
    {
        long number = (long)value;
        return kind switch
        {
            SqlKind.Date => new DateTime(number * TimeSpan.TicksPerDay),
            SqlKind.Time => Start.AddTicks(number),
            SqlKind.DateTime => Start.AddDays(Math.DivRem(number, PerDay, out long rest) - (rest < 0 ? 1 : 0)).AddTicks(Ticks(rest < 0 ? rest + PerDay : rest)),
            SqlKind.SmallDateTime => Start.AddMinutes(number),
            _ => new DateTime(number),
        };
    }

    private static long Ticks(long threeHundredths) => (threeHundredths * TimeSpan.TicksPerSecond + 150) / 300;

    /// <summary>A moment as the store holds it in a type, rounded as SQL Server does; null where the type has no such day.</summary>
    public static object? Keep(DateTime moment, SqlType type)
    {
        long finest = TimeSpan.TicksPerSecond / (long)Math.Pow(10, type.Scale);
        switch (type.Kind)
        {
            case SqlKind.Date:
                return moment.Ticks / TimeSpan.TicksPerDay;
            case SqlKind.Time:
                long time = (moment.TimeOfDay.Ticks + finest / 2) / finest * finest;
                return time < TimeSpan.TicksPerDay ? time : TimeSpan.TicksPerDay - finest;
            case SqlKind.DateTime2:
                long ticks = finest == 1 ? moment.Ticks : (moment.Ticks + finest / 2) / finest * finest;
                return ticks <= DateTime.MaxValue.Ticks ? ticks : moment.Ticks / finest * finest;
            case SqlKind.SmallDateTime:
                double seconds = Math.Round((moment - Start).Ticks / (double)TimeSpan.TicksPerMillisecond / (1000d / 300), MidpointRounding.AwayFromZero) / 300;
                long minutes = (long)Math.Floor((seconds + 30 + 1e-6) / 60);
                return minutes is >= 0 and <= ushort.MaxValue * 1440L + 1439 ? minutes : null;
            default:
                long days = (moment.Date - Start).Days, parts = (moment.TimeOfDay.Ticks * 300 + TimeSpan.TicksPerSecond / 2) / TimeSpan.TicksPerSecond;
                return moment < FirstOfDateTime || moment.Year == 9999 && moment.DayOfYear == 365 && parts >= PerDay ? null : days * PerDay + parts;
        }
    }

    /// <summary>A moment of a type finer than a datetime, as one of those takes it: a smalldatetime by its very half minutes, a datetime no later
    /// than the last there is.</summary>
    public static DateTime Coarser(DateTime moment, SqlKind to) => to switch
    {
        SqlKind.SmallDateTime when moment.Year < LastOfDateTime.Year => new DateTime((moment.Ticks + TimeSpan.TicksPerMinute / 2) / TimeSpan.TicksPerMinute * TimeSpan.TicksPerMinute),
        SqlKind.DateTime when moment > LastOfDateTime => LastOfDateTime,
        _ => moment,
    };

    /// <summary>Days and their fraction since 1900, as a datetime is in a number.</summary>
    public static double Days(object value, SqlKind kind) => kind == SqlKind.SmallDateTime ? (long)value / 1440d : (long)value / (double)PerDay;

    /// <summary>The datetime so many days after 1900.</summary>
    public static object? OfDays(double days, SqlKind kind)
    {
        double most = (DateTime.MaxValue - Start).TotalDays, least = (FirstOfDateTime - Start).TotalDays;
        if (days < least || days >= most)
        {
            return null;
        }
        long number = (long)Math.Round(days * PerDay, MidpointRounding.AwayFromZero);
        return kind == SqlKind.DateTime ? number : Keep(Read(number, SqlKind.DateTime), new(kind));
    }

    /// <summary>What a text says, by SQL Server's own reading of it in American order: a date, a time or both. Null where it is none; a
    /// day no month has is <paramref name="isOff"/>.</summary>
    public static DateTime? Parse(string text, SqlKind into, int style, out bool isOff)
    {
        isOff = false;
        string rest = text.Trim(' ');
        if (rest.Length == 0)
        {
            return Start;
        }
        const int Plain = 120, Whole = 126, Zoned = 127;
        bool isOld = into is SqlKind.DateTime or SqlKind.SmallDateTime;
        if (rest.Length > 10 && rest[10] == 'T' && char.IsAsciiDigit(rest[0]))
        {
            // With a T between them, all of the time stands there, and only the newer types take it in another's style.
            if (rest.Length < 19 || rest[4] != '-' || rest[7] != '-' || isOld && style is not (0 or Whole or Zoned))
            {
                return null;
            }
            style = Plain;
            rest = $"{rest[..10]} {rest[11..].TrimEnd('Z')}";
        }
        const int Offset = 6;
        if (!isOld && rest.Length > Offset && rest[^Offset] is '+' or '-' && rest[^3] == ':' && rest.Contains(':', StringComparison.Ordinal) && rest.IndexOf(':', StringComparison.Ordinal) < rest.Length - Offset)
        {
            // How far its clock is from the world's is passed over by a type that has no place for it.
            rest = rest[..^Offset].TrimEnd(' ');
        }
        List<string> words = [.. rest.Replace(',', ' ').Split(' ', StringSplitOptions.RemoveEmptyEntries).SelectMany(each => Dashed(each, isOld))];
        TimeSpan time = TimeSpan.Zero;
        int at = Enumerable.Range(0, words.Count).FirstOrDefault(i => words[i].Contains(':', StringComparison.Ordinal) || Half(words[i]) is not null && words[i].Length > 2
            || i + 1 < words.Count && Half(words[i + 1]) is not null && words[i + 1].Length == 2, -1);
        if (at >= 0)
        {
            string clock = words[at];
            words.RemoveAt(at);
            if (at < words.Count && words[at].Length == 2 && Half(words[at]) is not null)
            {
                clock += words[at];
                words.RemoveAt(at);
            }
            if (Clock(clock, into) is not { } read)
            {
                return null;
            }
            time = read;
        }
        if (words.Count == 0)
        {
            if (rest.Contains(',', StringComparison.Ordinal))
            {
                return null;
            }
            return Start + time;
        }
        if (isOld && style is Whole or Zoned)
        {
            bool isDashed = words is [{ Length: 10 } only] && only[4] == '-';
            if (style == Zoned && !isDashed || isDashed && at >= 0)
            {
                return null;
            }
            style = Plain;
        }
        if (Day(words, style, isOld, at >= 0) is not var (year, month, day))
        {
            return null;
        }
        isOff = year is < 1 or > 9999 || month is < 1 or > 12 || day < 1 || day > DateTime.DaysInMonth(year, month);
        return isOff ? null : new DateTime(year, month, day) + time;
    }

    /// <summary>The parts of a day with a month's name between dashes, as 2-Jan-2024; 2-Jan 2024 is one to the older types alone.</summary>
    private static string[] Dashed(string word, bool isOld) => word.Split('-') is { Length: 2 or 3 } parts && parts.All(each => each.Length > 0) && parts[1].All(char.IsLetter) && (parts.Length == 3 || isOld) ? parts : [word];

    private static bool? Half(string word) => word.EndsWith("AM", StringComparison.OrdinalIgnoreCase) ? false : word.EndsWith("PM", StringComparison.OrdinalIgnoreCase) ? true : null;

    private static TimeSpan? Clock(string text, SqlKind into)
    {
        bool? isLate = Half(text);
        string[] parts = (isLate is null ? text : text[..^2]).Split(':');
        string fraction = string.Empty;
        if (parts.Length > 2 && parts[2].IndexOf('.', StringComparison.Ordinal) is > 0 and var point)
        {
            (parts[2], fraction) = (parts[2][..point], parts[2][(point + 1)..]);
        }
        if (parts.Length == 4 && fraction.Length == 0)
        {
            // Thousandths of a second after a colon are so many, and no part of a whole.
            (fraction, parts) = (parts[3].PadLeft(3, '0'), parts[..3]);
        }
        // A datetime takes three figures of a second's parts and no more.
        if (parts.Length > 3 || fraction.Length > (into is SqlKind.DateTime or SqlKind.SmallDateTime ? 3 : 7) || (parts.Length == 1 && isLate is null)
            || !int.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out int hour) || hour > 23 || (isLate == false && hour > 12))
        {
            return null;
        }
        int[] rest = new int[2];
        for (int i = 1; i < parts.Length; i++)
        {
            if (!int.TryParse(parts[i], NumberStyles.None, CultureInfo.InvariantCulture, out rest[i - 1]) || rest[i - 1] > 59)
            {
                return null;
            }
        }
        if (fraction.Length > 0 && !fraction.All(char.IsAsciiDigit))
        {
            return null;
        }
        hour = isLate switch { true when hour < 12 => hour + 12, false when hour == 12 => 0, _ => hour };
        return new TimeSpan(hour, rest[0], rest[1]) + TimeSpan.FromTicks(fraction.Length == 0 ? 0 : long.Parse(fraction.PadRight(7, '0'), CultureInfo.InvariantCulture));
    }

    /// <summary>Year, month and day of what a text names them by; null where it doesn't.</summary>
    private static (int Year, int Month, int Day)? Day(List<string> words, int style, bool isOld, bool hasClock)
    {
        if (words is [{ } only])
        {
            char mark = only.FirstOrDefault(each => each is '-' or '/' or '.');
            string[] parts = mark == default ? [only] : only.Split(mark);
            if (!parts.All(each => each.Length > 0 && each.All(char.IsAsciiDigit)))
            {
                return null;
            }
            const int Longest = 8;
            if (parts.Any(each => each.Length > Longest))
            {
                return null;
            }
            // In which order a style has the three, and whether its year is written whole; the newer types have each style's own place for the year.
            const int MonthFirst = 1, YearFirst = 2, DayFirst = 3;
            int order = style switch { 0 or 1 or 10 or 101 or 110 => MonthFirst, 2 or 11 or 102 or 111 or 20 or 21 or 120 or 121 => YearFirst, 3 or 4 or 5 or 103 or 104 or 105 => DayFirst, 23 or 25 or 126 or 127 when !isOld => YearFirst, _ => 0 };
            bool? isFull = style == 0 ? null : style >= 20;
            bool isLoose = isOld || style == 0;
            int[] numbers = [.. parts.Select(each => int.Parse(each, CultureInfo.InvariantCulture))];
            return parts switch
            {
                [{ Length: 8 }] => (numbers[0] / 10000, numbers[0] / 100 % 100, numbers[0] % 100),
                [{ Length: 6 }] => (Whole(numbers[0] / 10000), numbers[0] / 100 % 100, numbers[0] % 100),
                [{ Length: 4 }] => (numbers[0], 1, 1),
                _ when parts.Length == 3 && order == 0 => null,
                [{ Length: 4 }, { Length: <= 2 }, { Length: <= 2 }] when isFull != false && (isLoose || order == YearFirst) => order == DayFirst ? (numbers[0], numbers[2], numbers[1]) : (numbers[0], numbers[1], numbers[2]),
                [{ Length: <= 2 }, { Length: <= 2 }, { Length: 4 }] when isFull != false && (isLoose || order != YearFirst) => order == DayFirst ? (numbers[2], numbers[1], numbers[0]) : (numbers[2], numbers[0], numbers[1]),
                [{ Length: <= 2 }, { Length: <= 2 }, { Length: <= 2 }] when isFull != true => order == YearFirst ? (Whole(numbers[0]), numbers[1], numbers[2]) : order == DayFirst ? (Whole(numbers[2]), numbers[1], numbers[0]) : (Whole(numbers[2]), numbers[0], numbers[1]),
                _ => null,
            };
        }
        int named = words.FindIndex(each => each.Length >= 3 && Month(each) > 0);
        if (named < 0)
        {
            return null;
        }
        int month = Month(words[named]);
        List<string> others = [.. words.Where((_, i) => i != named)];
        if (others.Count is 0 or > 2 || !others.All(each => each.Length is 4 or <= 2 && each.All(char.IsAsciiDigit)))
        {
            return null;
        }
        string? year = others.Find(each => each.Length == 4) ?? (others.Count == 2 ? others[1] : hasClock && !isOld && others[0].Length == 2 ? others[0] : null);
        return year is null ? null : (Year(year), month, others.Count == 1 ? 1 : int.Parse(others.First(each => !ReferenceEquals(each, year)), CultureInfo.InvariantCulture));

        static int Whole(int two) => two < CenturyTurns ? 2000 + two : 1900 + two;

        static int Year(string figures) => int.Parse(figures, CultureInfo.InvariantCulture) is var number && figures.Length == 4 ? number : Whole(number);

        static int Month(string word) => Array.FindIndex(Months, each => each.Equals(word, StringComparison.OrdinalIgnoreCase) || word.Length == 3 && each.StartsWith(word, StringComparison.OrdinalIgnoreCase)) + 1;
    }

    /// <summary>The style a moment has where CONVERT is given 0: that of a cast is another for the newer types.</summary>
    public const int Usual = 100;

    /// <summary>A stored value written in one of CONVERT's styles, 0 that of a cast: its day and its clock, as far as the style and the type have each.</summary>
    public static string Text(object value, SqlType type, SqlType to, int style)
    {
        const string Day = "yyyy-MM-dd", Clock = "HH:mm:ss";
        DateTime moment = Read(value, type.Kind);
        bool isNew = type.Kind is SqlKind.DateTime2 or SqlKind.Date or SqlKind.Time, hasDay = type.Kind != SqlKind.Time, hasClock = type.Kind != SqlKind.Date;
        string parts = type.Kind is SqlKind.DateTime or SqlKind.SmallDateTime ? (((long)value % 300 + 300) % 300 * 10 / 3d) is var thousandths && type.Kind == SqlKind.DateTime ? ((int)Math.Round(thousandths, MidpointRounding.AwayFromZero)).ToString("000", CultureInfo.InvariantCulture) : "000"
            : moment.ToString("fffffff", CultureInfo.InvariantCulture)[..type.Scale];
        string point = parts.Length > 0 ? $"'.{parts}'" : string.Empty, old = isNew ? point : $"':{parts}'", half = hasDay ? Spaced(Hour(moment)) : $"'{Hour(moment)}'";
        (string? day, string? clock) = (style == 0 && isNew ? 121 : style) switch
        {
            0 or Usual => ($"MMM {Spaced(moment.Day)} yyyy", $"{half}:mmtt"),
            1 => ("MM/dd/yy", null), 101 => ("MM/dd/yyyy", null), 2 => ("yy.MM.dd", null), 102 => ("yyyy.MM.dd", null), 3 => ("dd/MM/yy", null), 103 => ("dd/MM/yyyy", null), 4 => ("dd.MM.yy", null), 104 => ("dd.MM.yyyy", null), 5 => ("dd-MM-yy", null), 105 => ("dd-MM-yyyy", null),
            6 => ("dd MMM yy", null), 106 => ("dd MMM yyyy", null), 7 => ("MMM dd, yy", null), 107 => ("MMM dd, yyyy", null), 10 => ("MM-dd-yy", null), 110 => ("MM-dd-yyyy", null), 11 => ("yy/MM/dd", null), 111 => ("yyyy/MM/dd", null), 12 => ("yyMMdd", null), 112 => ("yyyyMMdd", null), 23 => (Day, null),
            8 or 24 or 108 => (null, Clock), 14 or 114 => hasClock ? (null, Clock + old) : throw NoStyle(),
            9 or 109 => ($"MMM {Spaced(moment.Day)} yyyy", $"{half}:mm:ss{old}tt"), 13 or 113 => ("dd MMM yyyy", Clock + old), 20 or 120 => (Day, Clock), 21 or 25 or 121 => (Day, Clock + point), 22 => ("MM/dd/yy", $"{Spaced(Hour(moment))}:mm:ss tt"),
            126 or 127 => (Day, Clock + (point.Trim('.', '0', '\'').Length == 0 ? string.Empty : point)),
            130 or 131 => throw Refusals.Unanswered($"CONVERT({style.ToString(CultureInfo.InvariantCulture)})"),
            _ => throw NoStyle(),
        };
        string?[] said = [hasDay ? day : null, hasClock ? clock : null];
        return said.Any(each => each is not null) ? moment.ToString(string.Join(style is 126 or 127 ? "T" : " ", said.OfType<string>()), CultureInfo.InvariantCulture) : throw Conversions.Unread(type, to);

        SqlFault NoStyle() => new(281, $"{style.ToString(CultureInfo.InvariantCulture)} is not a valid style number when converting from {type.Name} to a character string.");

        static int Hour(DateTime moment) => moment.Hour % 12 is var hour && hour == 0 ? 12 : hour;

        static string Spaced(int number) => $"'{number.ToString(CultureInfo.InvariantCulture),2}'";
    }

    /// <summary>A moment some parts later; null where there is no such day.</summary>
    public static DateTime? Add(string part, long count, DateTime to)
    {
        try
        {
            return part switch
            {
                "year" => to.AddYears(checked((int)count)),
                "quarter" => to.AddMonths(checked((int)(count * 3))),
                "month" => to.AddMonths(checked((int)count)),
                "day" or "dayofyear" or "weekday" => to.AddDays(count),
                "week" => to.AddDays(count * 7),
                "hour" => to.AddHours(count),
                "minute" => to.AddMinutes(count),
                "second" => to.AddSeconds(count),
                "millisecond" => to.AddMilliseconds(count),
                "microsecond" => to.AddTicks(count * 10),
                _ => to.AddTicks(count / 100),
            };
        }
        catch (Exception e) when (e is ArgumentOutOfRangeException or OverflowException)
        {
            return null;
        }
    }

    /// <summary>How many of a part's boundaries lie between two moments.</summary>
    public static long Between(string part, DateTime from, DateTime to) => part switch
    {
        "year" => to.Year - from.Year,
        "quarter" => (to.Year - from.Year) * 4 + (to.Month - 1) / 3 - (from.Month - 1) / 3,
        "month" => (to.Year - from.Year) * 12 + to.Month - from.Month,
        "day" or "dayofyear" or "weekday" => (to.Date - from.Date).Days,
        "week" => Weeks(to) - Weeks(from),
        "hour" => to.Ticks / TimeSpan.TicksPerHour - from.Ticks / TimeSpan.TicksPerHour,
        "minute" => to.Ticks / TimeSpan.TicksPerMinute - from.Ticks / TimeSpan.TicksPerMinute,
        "second" => to.Ticks / TimeSpan.TicksPerSecond - from.Ticks / TimeSpan.TicksPerSecond,
        "millisecond" => to.Ticks / TimeSpan.TicksPerMillisecond - from.Ticks / TimeSpan.TicksPerMillisecond,
        "microsecond" => to.Ticks / 10 - from.Ticks / 10,
        _ => (to.Ticks - from.Ticks) * 100,
    };

    /// <summary>Weeks begin on a Sunday, and so did the year 1's first but one day before it.</summary>
    private static long Weeks(DateTime moment) => (moment.Ticks / TimeSpan.TicksPerDay + 1) / 7;

    public static long Part(string part, DateTime moment) => part switch
    {
        "year" => moment.Year, "quarter" => (moment.Month + 2) / 3, "month" => moment.Month, "dayofyear" => moment.DayOfYear, "day" => moment.Day,
        "week" => (moment.DayOfYear + (int)new DateTime(moment.Year, 1, 1).DayOfWeek - 1) / 7 + 1, "iso_week" => ISOWeek.GetWeekOfYear(moment), "weekday" => (int)moment.DayOfWeek + 1,
        "hour" => moment.Hour, "minute" => moment.Minute, "second" => moment.Second, "millisecond" => moment.Ticks % TimeSpan.TicksPerSecond / TimeSpan.TicksPerMillisecond,
        "microsecond" => moment.Ticks % TimeSpan.TicksPerSecond / 10, _ => moment.Ticks % TimeSpan.TicksPerSecond * 100,
    };

    /// <summary>A part by any name DATEADD and its like take; null for none.</summary>
    public static string? PartOf(string name) => name.ToLowerInvariant() switch
    {
        "year" or "yy" or "yyyy" => "year", "quarter" or "qq" or "q" => "quarter", "month" or "mm" or "m" => "month", "dayofyear" or "dy" or "y" => "dayofyear", "day" or "dd" or "d" => "day", "week" or "wk" or "ww" => "week",
        "iso_week" or "isowk" or "isoww" => "iso_week", "weekday" or "dw" or "w" => "weekday", "hour" or "hh" => "hour", "minute" or "mi" or "n" => "minute", "second" or "ss" or "s" => "second", "millisecond" or "ms" => "millisecond",
        "microsecond" or "mcs" => "microsecond", "nanosecond" or "ns" => "nanosecond", _ => null,
    };
}
