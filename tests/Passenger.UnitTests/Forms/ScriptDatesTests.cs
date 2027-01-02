using System.Globalization;
using Passenger.Win32;

namespace Passenger.UnitTests.Forms;

/// <summary>A date a web page's script gives back is the text its JSON.stringify makes of it, also where .NET has no such year.</summary>
public sealed class ScriptDatesTests
{
    /// <summary>Each as Node.js says it of the same number of milliseconds.</summary>
    [Fact]
    public void A_date_is_said_as_json_has_it() => Cases.Each<(double Milliseconds, string? Said)>(
        [
            (0, "1970-01-01T00:00:00.000Z"), (-1, "1969-12-31T23:59:59.999Z"), (1767225600123, "2026-01-01T00:00:00.123Z"), (-62167219200000, "0000-01-01T00:00:00.000Z"),
            (-62167219200001, "-000001-12-31T23:59:59.999Z"), (253402300799999, "9999-12-31T23:59:59.999Z"), (253402300800000, "+010000-01-01T00:00:00.000Z"),
            (568971820800000, "+020000-01-01T00:00:00.000Z"), (8640000000000000, "+275760-09-13T00:00:00.000Z"), (-8640000000000000, "-271821-04-20T00:00:00.000Z"),
            (8640000000000001, null), (double.NaN, null), (double.PositiveInfinity, null), (double.NegativeInfinity, null),
        ],
        row => Assert.Equal(row.Said, ScriptDates.Of(row.Milliseconds / 1000)),
        row => row.Milliseconds.ToString(CultureInfo.InvariantCulture));
}
