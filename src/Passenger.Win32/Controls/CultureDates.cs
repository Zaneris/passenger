using System.Globalization;

namespace Passenger.Win32;

/// <summary>Which calendar dates are written in: a culture's own where that reaches them, as the calendar of Saudi Arabia does from 1900 to 2077, and else the Gregorian one, in the culture's words.</summary>
internal static class CultureDates
{
    private static (CultureInfo Of, CultureInfo Is)? last;

    /// <summary>The culture to write a date by.</summary>
    public static CultureInfo For(DateTime date, CultureInfo culture)
    {
        Calendar calendar = culture.DateTimeFormat.Calendar;
        return date >= calendar.MinSupportedDateTime && date <= calendar.MaxSupportedDateTime ? culture : Gregorian(culture);
    }

    /// <summary>The culture a calendar of the year's own months is written by: its months and days must be the ones named, whatever its years are counted from.</summary>
    public static CultureInfo OfMonths(CultureInfo culture) =>
        culture.DateTimeFormat.Calendar is GregorianCalendar or ThaiBuddhistCalendar or JapaneseCalendar or KoreanCalendar or TaiwanCalendar ? culture : Gregorian(culture);

    /// <summary>A Gregorian year as the culture counts it, where it counts on without end.</summary>
    public static string Year(int year, CultureInfo culture) =>
        (culture.DateTimeFormat.Calendar is ThaiBuddhistCalendar or KoreanCalendar ? culture.DateTimeFormat.Calendar.GetYear(new DateTime(year, 1, 1)) : year).ToString(culture);

    private static CultureInfo Gregorian(CultureInfo culture)
    {
        if (last is var (of, made) && ReferenceEquals(of, culture))
        {
            return made;
        }
        CultureInfo gregorian = (CultureInfo)(culture.OptionalCalendars.Any(each => each is GregorianCalendar) ? culture : CultureInfo.InvariantCulture).Clone();
        gregorian.DateTimeFormat.Calendar = gregorian.OptionalCalendars.OfType<GregorianCalendar>().First();
        last = (culture, gregorian);
        return gregorian;
    }
}
