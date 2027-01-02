#nullable disable
using System.Globalization;

namespace System.Management;

/// <summary>Moments and spans of time as Windows Management writes them (DMTF): <c>yyyyMMddHHmmss.ffffff+ooo</c>, the last three digits minutes from UTC, and
/// <c>ddddddddHHmmss.ffffff:000</c>.</summary>
public sealed partial class ManagementDateTimeConverter
{
    private const string Moment = "yyyyMMddHHmmss.ffffff", Span = "ddddddddhhmmss'.'ffffff";
    private const int Length = 25, OffsetAt = 21;

    private ManagementDateTimeConverter()
    {
    }

    public static DateTime ToDateTime(string dmtfDate) =>
        dmtfDate is { Length: Length } && DateTime.TryParseExact(dmtfDate.AsSpan(0, OffsetAt), Moment, CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime read) && dmtfDate[OffsetAt] is '+' or '-' && int.TryParse(dmtfDate.AsSpan(OffsetAt), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int minutes)
            ? new DateTimeOffset(read, TimeSpan.FromMinutes(minutes)).LocalDateTime : throw new ArgumentOutOfRangeException(nameof(dmtfDate));

    public static string ToDmtfDateTime(DateTime date)
    {
        int minutes = (int)TimeZoneInfo.Local.GetUtcOffset(date).TotalMinutes;
        return date.ToLocalTime().ToString(Moment, CultureInfo.InvariantCulture) + minutes.ToString("+000;-000", CultureInfo.InvariantCulture);
    }

    public static string ToDmtfTimeInterval(TimeSpan timespan) => timespan < TimeSpan.Zero ? throw new ArgumentOutOfRangeException(nameof(timespan)) : timespan.ToString(Span, CultureInfo.InvariantCulture) + ":000";

    public static TimeSpan ToTimeSpan(string dmtfTimespan) =>
        dmtfTimespan is { Length: Length } && dmtfTimespan.EndsWith(":000", StringComparison.Ordinal) && TimeSpan.TryParseExact(dmtfTimespan.AsSpan(0, OffsetAt), Span, CultureInfo.InvariantCulture, out TimeSpan read) ? read : throw new ArgumentOutOfRangeException(nameof(dmtfTimespan));
}
