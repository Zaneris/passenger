using System.Globalization;

namespace Passenger.WindowsForms.SqlServer.DataFiles;

/// <summary>Why a file SQL Server made isn't read, in the person's language (<see cref="Refusals"/>).</summary>
internal sealed class UnreadException(string why) : Exception(why)
{
    public static UnreadException Damaged(int page) => new(Refusals.With(Refusals.FileDamagedKey, ("{page}", page.ToString(CultureInfo.InvariantCulture))));

    /// <summary>Something in it that is not known, or that nothing here stands for: said by SQL Server's own name for it.</summary>
    public static UnreadException Holds(string what) => new(Refusals.With(Refusals.FileHoldsKey, ("{what}", what)));
}
