namespace Passenger.WindowsForms.SqlServer.DataFiles;

/// <summary>What a table has beside its columns and rows, and what a database has beside tables.</summary>
[Flags]
internal enum FileParts
{
    Identity = 1, Preset = 2, Primary = 4, Unique = 8, Index = 16, Link = 32, Check = 64, Written = 128, Trigger = 256, Filter = 512, All = 1023,
}

/// <summary>What is known of the files of one version: only what was there to be held to a server's word, and all else in one is refused.</summary>
/// <param name="Types">The types its columns may have.</param>
/// <param name="RowMarks">The bits of a row's first byte that were met, beside those that tell its kind.</param>
/// <param name="PageMarks">The bits of a page of rows' own that were met in the app's tables.</param>
/// <param name="HasMoved">Whether rows that had been moved to another page were among them.</param>
/// <param name="LongKinds">The kinds of what a long value is kept in.</param>
/// <param name="LongMarks">The bits of a page of those' own that were met.</param>
internal sealed record Known(SqlKind[] Types, FileParts Parts, int RowMarks, int PageMarks, bool HasMoved, int[] LongKinds, int LongMarks)
{
    private static readonly SqlKind[] Every = Enum.GetValues<SqlKind>();

    /// <summary>Whether files with all that is read of any were there to be held to. A server that raises an older one makes it one of these, its rows
    /// as they were, so that what is refused of the older is read then.</summary>
    public bool IsWhole => Parts == FileParts.All && HasMoved;

    /// <summary>By the number SQL Server gives a file's form. 957 and 998, SQL Server 2022's and 2025's, are held to databases with all of this that
    /// each made (tests/SqlServerAsks/Files). 706, 2012's, is held to files of others, read as a server of 2022 reads its raised copies.
    /// 904, 2019's, is argued beyond the types four such files had: a server that raises a file leaves the pages of its tables as they are, byte for
    /// byte, so that 2022's reads what 2019's wrote as it lies. A file with everything in it that a server of 2019 has made would prove it.</summary>
    /// <remarks>A raised file keeps its pages, so that the newer two take whatever mark the older ones may have.</remarks>
    public static readonly IReadOnlyDictionary<int, Known> Versions = new Dictionary<int, Known>
    {
        [706] = new([SqlKind.Bit, SqlKind.SmallInt, SqlKind.Int, SqlKind.Money, SqlKind.Real, SqlKind.Date, SqlKind.DateTime, SqlKind.VarChar, SqlKind.NChar, SqlKind.NVarChar, SqlKind.NText, SqlKind.Image], FileParts.All & ~(FileParts.Unique | FileParts.Trigger | FileParts.Filter), 0x30, 0xC220, false, [0, 3, 5], 0x8200),
        [904] = new(Every, FileParts.Identity | FileParts.Preset | FileParts.Primary | FileParts.Unique, 0x30, 0xC200, false, [0, 3], 0x8208),
        [957] = new(Every, FileParts.All, 0x70, 0xE228, true, [0, 2, 3, 5], 0xC208),
        [998] = new(Every, FileParts.All, 0x70, 0xE228, true, [0, 2, 3, 5], 0xC208),
    };
}
