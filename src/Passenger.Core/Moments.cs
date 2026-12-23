using System.Globalization;

namespace Passenger.Core;

/// <summary>How much of a moment is shown.</summary>
public enum MomentParts
{
    /// <summary>Its date: "2026-12-02", "02.12.2026" in German.</summary>
    Day,

    /// <summary>Its time of day to the minute: "15:45".</summary>
    Clock,

    /// <summary>Its time of day to the second: "15:45:07".</summary>
    ClockSeconds,

    /// <summary>Its time of day to the millisecond, a run's moments told apart: "15:45:07.123".</summary>
    ClockMilliseconds,

    /// <summary>Its time of day to the second and the part of a second it holds: a time a database keeps.</summary>
    ClockExact,

    /// <summary>Its date and time of day to the minute: "2026-12-02 15:45".</summary>
    DayAndClock,

    /// <summary>Its date and time of day to the second: "2026-12-02 15:45:07".</summary>
    DayAndClockSeconds,

    /// <summary>Its date and time of day to the second and the part of a second it holds: a value a database keeps.</summary>
    Exact,

    /// <summary>Its date written out with its weekday, and its time of day: "Wednesday, December 2, 2026 15:45".</summary>
    Long,

    /// <summary>Its time of day today or yesterday, said so, else its date and time: "Today 15:45", "2026-11-30 18:02".</summary>
    Recent,

    /// <summary>Its time of day to the second today, else its date too: a container's exit, a health check.</summary>
    Lately,

    /// <summary>Its time of day to the minute today, else its date too, as a sentence names it: "15:45", "2026-11-30 18:02".</summary>
    InSentence,
}

/// <summary>A moment as a person reads it, written one way wherever the IDE shows one: in a carried language by its
/// culture's own patterns (<see cref="UiLanguage.Formats"/>: "02.12.2026 15:45" in German), in English Passenger's own, a
/// date in ISO 8601's order and a 24-hour clock ("2026-12-02 15:45"), which an agent's answer and a log keep too
/// (<see cref="Said"/>). An instant is shown in the machine's time zone; a reading kept with no zone (a database's) as it
/// was read (<see cref="Read(DateTime, MomentParts)"/>).</summary>
public static partial class Moments
{
    /// <summary>The moment in English, as an agent and a log read it.</summary>
    [EnglishOnly("Moments.Words")]
    public static string Said(DateTimeOffset moment, MomentParts parts = MomentParts.DayAndClock) => Written(moment.LocalDateTime, parts, UiLanguage.English);

    /// <summary>The moment as Words, in the machine's time zone, said in each reader's language.</summary>
    public static Words Words(DateTimeOffset moment, MomentParts parts = MomentParts.DayAndClock) => Shown(moment.LocalDateTime, parts);

    /// <summary>A date and time kept with no zone (a database's timestamp), as Words shown as it was read.</summary>
    public static Words Read(DateTime reading, MomentParts parts = MomentParts.Exact) => Shown(DateTime.SpecifyKind(reading, DateTimeKind.Unspecified), parts);

    /// <summary>A date kept alone, as Words.</summary>
    public static Words Read(DateOnly day) => Shown(day.ToDateTime(TimeOnly.MinValue), MomentParts.Day);

    /// <summary>A time of day kept alone, as Words, to the part of a second it holds.</summary>
    public static Words Read(TimeOnly time) => Shown(DateTime.MinValue.Add(time.ToTimeSpan()), MomentParts.ClockExact);

    /// <summary>A local reading as Words.</summary>
    internal static Words Shown(DateTime local, MomentParts parts) => Core.Words.Of(new SaidMoment(local, parts));

    /// <summary>The parts of a reading as <paramref name="language"/> writes them: its culture's patterns where it is
    /// carried, else Passenger's own.</summary>
    [VerbatimWords("a moment written by its language's patterns, the one place a moment becomes text, said as Words above")]
    internal static string Written(DateTime at, MomentParts parts, UiLanguage language)
    {
        CultureInfo culture = language.Formats;
        DateTimeFormatInfo format = culture.DateTimeFormat;
        bool own = language.Reached is null;
        string day = at.ToString(own ? "yyyy-MM-dd" : format.ShortDatePattern, culture);
        string clock = at.ToString(own ? "HH:mm" : format.ShortTimePattern, culture);
        return parts switch
        {
            MomentParts.Day => day,
            MomentParts.Clock => clock,
            MomentParts.ClockSeconds => Seconds(at, culture, own, null),
            MomentParts.ClockMilliseconds => Seconds(at, culture, own, "fff"),
            MomentParts.ClockExact => Seconds(at, culture, own, Fraction(at)),
            MomentParts.DayAndClock => DayAt((Core.Words)day, (Core.Words)clock).Unpadded(language),
            MomentParts.DayAndClockSeconds => DayAt((Core.Words)day, (Core.Words)(Seconds(at, culture, own, null))).Unpadded(language),
            MomentParts.Exact => DayAt((Core.Words)day, (Core.Words)(Seconds(at, culture, own, Fraction(at)))).Unpadded(language),
            MomentParts.Long => DayAt((Core.Words)(at.ToString(own ? "dddd, MMMM d, yyyy" : format.LongDatePattern, culture)), (Core.Words)clock).Unpadded(language),
            MomentParts.Lately when at.Date == DateTime.Today => Seconds(at, culture, own, null),
            MomentParts.Lately => DayAt((Core.Words)day, (Core.Words)(Seconds(at, culture, own, null))).Unpadded(language),
            MomentParts.InSentence => at.Date == DateTime.Today ? clock : Written(at, MomentParts.DayAndClock, language),
            _ => (DateTime.Today - at.Date).Days switch
            {
                0 => TodayAt((Core.Words)clock).Unpadded(language),
                1 => YesterdayAt((Core.Words)clock).Unpadded(language),
                _ => DayAt((Core.Words)day, (Core.Words)clock).Unpadded(language),
            },
        };
    }

    /// <summary>A time of day to the second, and to the fraction <paramref name="fraction"/> writes where it is given, the
    /// language's decimal separator before it.</summary>
    private static string Seconds(DateTime at, CultureInfo culture, bool own, string? fraction)
    {
        string pattern = own ? "HH:mm:ss" : culture.DateTimeFormat.LongTimePattern;
        if (fraction is { Length: > 0 })
        {
            int seconds = pattern.LastIndexOf("ss", StringComparison.Ordinal);
            string point = "'" + culture.NumberFormat.NumberDecimalSeparator + "'" + fraction;
            pattern = seconds < 0 ? pattern + point : pattern.Insert(seconds + 2, point);
        }
        return at.ToString(pattern, culture);
    }

    /// <summary>The digits of the part of a second a reading holds, its last zeros left out; none for a whole second.</summary>
    private static string Fraction(DateTime at)
    {
        long part = at.Ticks % TimeSpan.TicksPerSecond;
        return part == 0 ? string.Empty : new string('f', part.ToString("0000000", CultureInfo.InvariantCulture).TrimEnd('0').Length);
    }

    private sealed record SaidMoment(DateTime At, MomentParts Parts) : ISaid
    {
        public KeptSaid Keep() => new("moment", Places: (int)Parts, Text: At.ToString("O", CultureInfo.InvariantCulture));

        public string In(UiLanguage language) => Written(At, Parts, language);
    }
}
