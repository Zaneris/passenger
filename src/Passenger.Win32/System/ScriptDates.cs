using System.Globalization;

namespace Passenger.Win32;

/// <summary>A date as a web page's script has it in JSON (ECMAScript's Date.prototype.toJSON), whose years go far past those of .NET.</summary>
internal static class ScriptDates
{
    /// <summary>A moment by its seconds since 1970; null for none, as an invalid date is, or one further off than a script's may be.</summary>
    public static string? Of(double seconds)
    {
        const double Farthest = 8.64e15;
        const long PerDay = 86_400_000;
        double whole = Math.Round(seconds * 1000);
        // Not a number is no date either, and is nearer than nothing.
        if (!(Math.Abs(whole) <= Farthest))
        {
            return null;
        }
        (long day, long within) = Math.DivRem((long)whole, PerDay);
        (day, within) = within < 0 ? (day - 1, within + PerDay) : (day, within);
        // The same day some times four hundred years on or back, after which the calendar is as it was.
        const int Years = 400, Days = 146_097;
        long turns = Math.DivRem(day, Days).Quotient - 1;
        DateTime like = DateTime.UnixEpoch.AddYears(Years).AddDays(day - (turns * Days)).AddMilliseconds(within);
        long year = like.Year - Years + (turns * Years);
        string said = year is >= 0 and <= 9999 ? year.ToString("0000", CultureInfo.InvariantCulture) : year.ToString("+000000;-000000", CultureInfo.InvariantCulture);
        return said + like.ToString("'-'MM'-'dd'T'HH':'mm':'ss'.'fff'Z'", CultureInfo.InvariantCulture);
    }
}
