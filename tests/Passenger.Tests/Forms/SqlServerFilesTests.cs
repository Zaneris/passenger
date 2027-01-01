using System.Data.Common;
using System.IO.Compression;
using Microsoft.Data.SqlClient;
using Passenger.Tests.Debugging.Helpers;
using Passenger.WindowsForms.SqlServer;
using Passenger.WindowsForms.SqlServer.DataFiles;
using Passenger.WindowsForms.SqlServer.Store;
using SqlServerAsks;

namespace Passenger.Tests.Forms;

/// <summary>A database's file a real SQL Server has made (.mdf), brought over by the server that stands for LocalDB: all that is in it as the server
/// it is from told it (tests/SqlServerAsks/Files), or nothing. Files of SQL Server 2012 and 2019 were read alike too, which are others' and
/// aren't kept here.</summary>
[Collection(Beside.Name)]
public sealed class SqlServerFilesTests
{
    private const int NotOpened = 5120;

    public static TheoryData<string> Kept => [.. Directory.GetFiles(SqlServerRig.Asks("Files"), "*.mdf.gz").Select(each => Path.GetFileName(each)[..^".mdf.gz".Length])];

    private static byte[] Unpacked(params string[] name)
    {
        using GZipStream packed = new(File.OpenRead($"{SqlServerRig.Asks(["Files", .. name])}.mdf.gz"), CompressionMode.Decompress);
        using MemoryStream all = new();
        packed.CopyTo(all);
        return all.ToArray();
    }

    private static (SqlServerRig Rig, string File) Placed(byte[] bytes)
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), SqlServerRig.OnWindows);
        SqlServerRig rig = new();
        string file = Path.Combine(rig.Folder, "app", "Shop.mdf");
        File.WriteAllBytes(file, bytes);
        return (rig, file);
    }

    private static DbConnection Opened(SqlServerRig rig) => rig.Open(SqlServerRig.Newer, $@"{SqlServerRig.LocalServer}AttachDbFilename=C:\Users\author\Shop.mdf");

    [Theory]
    [MemberData(nameof(Kept))]
    public void All_that_is_in_a_file_is_what_its_server_says(string name)
    {
        byte[] bytes = Unpacked(name);
        (SqlServerRig rig, string file) = Placed(bytes);
        using DbConnection connection = Opened(rig);
        Assert.Equal(File.ReadAllLines(SqlServerRig.Asks("Files", $"{name}.txt")), Filed.Tell(connection));

        // Its rules go on: numbers where they were, a check, a key, a default, a link, and what is written in SQL.
        Assert.Equal(-25L, SqlServerRig.Ask(connection, "INSERT INTO Goods(price) VALUES (12); SELECT CAST(SCOPE_IDENTITY() AS bigint)"));
        Assert.Equal((7, 4), ((int)SqlServerRig.Ask(connection, "INSERT INTO Never(x) VALUES (1); SELECT CAST(id AS int) FROM Never")!, (int)SqlServerRig.Ask(connection, "INSERT INTO Reseeded(x) VALUES (1); SELECT MAX(id) FROM Reseeded")!));
        Assert.Equal("new", SqlServerRig.Ask(connection, "SELECT state FROM Goods WHERE id = -25"));
        Assert.Equal(547, SqlServerRig.Refused(() => SqlServerRig.Do(connection, "INSERT INTO Goods(price) VALUES (0)")));
        Assert.Equal(547, SqlServerRig.Refused(() => SqlServerRig.Do(connection, "INSERT INTO Goods(price, code, year) VALUES (1, 'no', 1)")));
        Assert.Equal(2627, SqlServerRig.Refused(() => SqlServerRig.Do(connection, "INSERT INTO Makers VALUES ('new', 1, N'Other')")));
        Assert.Equal(-10L, SqlServerRig.Ask(connection, "EXEC Priced 11"));
        Assert.Equal(50000, SqlServerRig.Refused(() => SqlServerRig.Ask(connection, "SELECT * FROM Cheap")));
        Assert.Equal((2, 4), ((int)SqlServerRig.Ask(connection, "SELECT COUNT(*) FROM sys.procedures")!, (int)SqlServerRig.Ask(connection, "SELECT COUNT(*) FROM sys.triggers")!));

        // Its triggers run as they did, in their order, one under the name it was given later; one is out of force and one in a statement's place.
        Assert.Equal(0, SqlServerRig.Ask(connection, "EXEC New_one"));
        SqlServerRig.Do(connection, "INSERT INTO Marked(w) VALUES (N'new'); DELETE FROM Marked WHERE id = 1; UPDATE Noted SET what = N'no'");
        Assert.Equal(("first new", "second new", "gone one"), ((string)SqlServerRig.Ask(connection, "SELECT what FROM Noted WHERE id = 1")!, (string)SqlServerRig.Ask(connection, "SELECT what FROM Noted WHERE id = 2")!, (string)SqlServerRig.Ask(connection, "SELECT what FROM Noted WHERE id = 3")!));
        Assert.Equal((1, 1), ((int)SqlServerRig.Ask(connection, "SELECT COUNT(*) FROM sys.triggers WHERE name = 'renamed_first'")!, (int)SqlServerRig.Ask(connection, "SELECT COUNT(*) FROM Marked WHERE r = (SELECT MAX(r) FROM Marked) AND w = N'new'")!));
        Assert.Equal(2601, SqlServerRig.Refused(() => SqlServerRig.Do(connection, "INSERT INTO Marked(n) VALUES (7)")));
        // A default that was made by itself is its column's own, and an index out of force lets doubles be.
        Assert.Equal("0 it's ž 0 7 0.00", SqlServerRig.Ask(connection, "INSERT INTO Older(id, spare, spare2) VALUES (3, 5, 5); SELECT CONCAT(a, ' ', b, ' ', c, ' ', own, ' ', price) FROM Older WHERE id = 3"));
        Assert.Equal(1, SqlServerRig.Do(connection, "DELETE FROM Makers WHERE code = 'de'"));
        Assert.Equal(0, SqlServerRig.Ask(connection, "SELECT COUNT(*) FROM Goods WHERE code = 'de'"));
        Assert.Equal(bytes, File.ReadAllBytes(file));
    }

    /// <summary>The database of an app whose tables are in two schemas, two of them, their keys and an index of one name each.</summary>
    [Fact]
    public void The_schemas_of_a_file_are_kept_apart()
    {
        using GZipStream packed = new(File.OpenRead(Path.Combine(Debuggees.Root, "tests", "Passenger.Tests", "Designers", "Shop.mdf.gz")), CompressionMode.Decompress);
        using MemoryStream all = new();
        packed.CopyTo(all);
        (SqlServerRig rig, _) = Placed(all.ToArray());
        using DbConnection connection = Opened(rig);
        Assert.Equal(["Customers", "Orders", "SalesLT.Orders", "SalesLT.SalesOrderDetail"], Filed.Tell(connection).Where(each => !each.StartsWith(' ')));
        Assert.Equal("1 2 2", SqlServerRig.Ask(connection, "SELECT CONCAT((SELECT COUNT(*) FROM Orders), ' ', (SELECT COUNT(*) FROM SalesLT.Orders), ' ', (SELECT COUNT(*) FROM sys.objects WHERE name = 'PK_Orders'))"));
        Assert.Equal(2, SqlServerRig.Ask(connection, "EXEC SalesLT.Counted"));

        // What leads from one schema to the other holds, and each table's numbers go on.
        Assert.Equal(547, SqlServerRig.Refused(() => SqlServerRig.Do(connection, "DELETE FROM dbo.Orders")));
        Assert.Equal(3, SqlServerRig.Ask(connection, "INSERT INTO SalesLT.Orders (CustomerID) VALUES (N'ZLUTY'); SELECT CAST(SCOPE_IDENTITY() AS int)"));
        SqlServerRig.Do(connection, "DELETE FROM SalesLT.Orders WHERE OrderID = 1; DELETE FROM dbo.Orders");
        Assert.Equal("none", SqlServerRig.Ask(connection, "SELECT Fax FROM Customers WHERE CustomerID = N'BERG'"));
        Assert.Equal(2, SqlServerRig.Ask(connection, "SELECT COUNT(*) FROM SalesLT.Orders"));
    }

    /// <summary>At any place, one byte or some: a page in use is held to its checksum, so that what is read is right or nothing is.</summary>
    [Theory]
    [MemberData(nameof(Kept))]
    public void A_damaged_file_is_refused_or_read_right(string name)
    {
        byte[] bytes = Unpacked(name);
        string file = Path.Combine(TestFolders.Create("mdf-"), "Shop.mdf");
        File.WriteAllBytes(file, bytes);
        int right = Sum(), refused = 0;
        int[] used = [.. Enumerable.Range(0, bytes.Length / DataFile.PageSize).Where(page => bytes.AsSpan(page * DataFile.PageSize, DataFile.PageSize).ContainsAnyExcept((byte)0))];
        for (int seed = 0; seed < 60; seed++)
        {
            Random random = new(seed);
            byte[] hurt = [.. bytes];
            for (int i = random.Next(1, 6); i > 0; i--)
            {
                hurt[used[random.Next(used.Length)] * DataFile.PageSize + random.Next(random.Next(2) == 0 ? 100 : DataFile.PageSize)] ^= (byte)(1 << random.Next(8));
            }
            File.WriteAllBytes(file, hurt);
            try
            {
                Assert.True(Sum() == right || hurt.AsSpan().SequenceEqual(bytes), $"A damaged file is read as another than it is, without a word (seed {seed})");
            }
            catch (UnreadException)
            {
                refused++;
            }
        }
        Assert.True(refused > 40, $"Only {refused} of 60 damaged files are refused, so that this tells little");

        int Sum()
        {
            using DataFile read = new(file);
            read.Check();
            Contents contents = new(read);
            HashCode all = new();
            foreach (object? each in contents.Tables.SelectMany(contents.RowsOf).SelectMany(row => row))
            {
                all.Add(each is byte[] own ? Convert.ToHexString(own) : each);
            }
            return all.ToHashCode();
        }
    }

    /// <summary>One left open by its server may lack what is in its log alone, one of an unknown version may be laid out otherwise, and one of a version known in part may hold more than is known: each says what
    /// to do about it, and nothing is made beside it.</summary>
    [Theory]
    [InlineData(135, 0x40, 0, Refusals.FileNotClosedKey)]
    [InlineData(100, 0, 611, Refusals.FileOfVersionKey)]
    [InlineData(100, 0, 904, Refusals.FileHoldsOfVersionKey)]
    public void A_file_that_cannot_be_known_to_be_whole_is_refused_by_name(int at, int without, int version, string why)
    {
        byte[] bytes = Unpacked(Kept.First().Data);
        Span<byte> boot = bytes.AsSpan(9 * DataFile.PageSize, DataFile.PageSize);
        uint before = DataFile.Whole(boot, at & ~3);
        boot[at] &= (byte)~without;
        if (version > 0)
        {
            BitConverter.TryWriteBytes(boot[at..], (ushort)version);
        }
        // The checksum goes with what was changed: only its own sector's words, the first, are turned, by fifteen.
        BitConverter.TryWriteBytes(boot[60..], DataFile.Whole(boot, 60) ^ System.Numerics.BitOperations.RotateLeft(before ^ DataFile.Whole(boot, at & ~3), 15));
        (SqlServerRig rig, string file) = Placed(bytes);
        SqlException refused = Assert.Throws<SqlException>(() => Opened(rig));
        Assert.Equal(NotOpened, refused.Number);
        Assert.Contains(Refusals.With(why, ("{version}", $"{version}")).Split("{what}")[0], refused.Message, StringComparison.Ordinal);
        Assert.Equal([file], Directory.GetFiles(Path.GetDirectoryName(file)!));
    }

    /// <summary>An index that passes over doubles would refuse them here, so that what an app saves on Windows would fail.</summary>
    [Fact]
    public void A_file_with_an_index_that_ignores_doubles_is_refused_by_its_name()
    {
        (SqlServerRig rig, string file) = Placed(Unpacked("Refused", "Ignoring-957"));
        SqlException refused = Assert.Throws<SqlException>(() => Opened(rig));
        Assert.Equal(NotOpened, refused.Number);
        Assert.Contains("INDEX UX_once IGNORE_DUP_KEY", refused.Message, StringComparison.Ordinal);
        Assert.Equal([file], Directory.GetFiles(Path.GetDirectoryName(file)!));
    }

    /// <summary>A file that is refused for its version is said to be read once a newer server has raised it, which leaves its pages as they are: all that
    /// is known of an older version's is of the newest's.</summary>
    [Fact]
    public void What_an_older_version_may_have_the_newest_is_read_with_too()
    {
        Known newest = Known.Versions.MaxBy(each => each.Key).Value;
        Assert.All(Known.Versions.Values, each => Assert.True(newest.IsWhole && !each.Types.Except(newest.Types).Any() && !each.LongKinds.Except(newest.LongKinds).Any() && ((each.RowMarks & ~newest.RowMarks) | (each.PageMarks & ~newest.PageMarks) | (each.LongMarks & ~newest.LongMarks)) == 0));
    }

    /// <summary>A mark on a row that none of a version's files had may say that it is laid out otherwise: with a checksum that is right for it, it is
    /// refused all the same.</summary>
    [Theory]
    [MemberData(nameof(Kept))]
    public void A_row_with_a_mark_nobody_knows_is_refused(string name)
    {
        const int OfRows = 1, Header = 96;
        byte[] bytes = Unpacked(name);
        string file = Path.Combine(TestFolders.Create("mdf-"), "Shop.mdf");
        File.WriteAllBytes(file, bytes);
        int last;
        using (DataFile read = new(file))
        {
            // The app's own tables come after the server's.
            last = Enumerable.Range(0, read.Pages).Last(each => bytes[each * DataFile.PageSize + 1] == OfRows && bytes[each * DataFile.PageSize + 7] == 1 && DataFile.Slots(bytes.AsSpan(each * DataFile.PageSize, DataFile.PageSize)) > 0);
        }
        Span<byte> page = bytes.AsSpan(last * DataFile.PageSize, DataFile.PageSize);
        uint before = DataFile.Whole(page, Header);
        Assert.Equal(Header, DataFile.Slot(page, 0));
        page[Header] |= 0x80;
        BitConverter.TryWriteBytes(page[60..], DataFile.Whole(page, 60) ^ System.Numerics.BitOperations.RotateLeft(before ^ DataFile.Whole(page, Header), 15));
        File.WriteAllBytes(file, bytes);
        using DataFile marked = new(file);
        Contents contents = new(marked);
        Assert.Throws<UnreadException>(() => contents.Tables.SelectMany(contents.RowsOf).Count());
    }

    /// <summary>A build puts the project's file beside the app again: the same one says nothing, another is brought over only where the app has
    /// written nothing.</summary>
    [Fact]
    public void Another_file_in_its_place_is_brought_over_only_while_the_app_has_written_nothing()
    {
        byte[] bytes = Unpacked(Kept.First().Data);
        (SqlServerRig rig, string file) = Placed(bytes);
        string ours = file + ".db";
        Assert.Equal(400 - 80, Count());
        DateTime made = File.GetLastWriteTimeUtc(ours);
        File.WriteAllBytes(file, bytes);
        Assert.Equal((400 - 80, made), (Count(), File.GetLastWriteTimeUtc(ours)));

        // Of another sum, and the same data: what lies past the pages in use.
        Another(1);
        Assert.Equal(400 - 80, Count());
        Assert.NotEqual(made, File.GetLastWriteTimeUtc(ours));

        // Whoever writes while it is taken in waits, and writes to the new one.
        Task? late = null;
        rig.Instance.Between = () => rig.Instance.Between = () =>
        {
            rig.Instance.Between = null;
            late = Waiting.Apart(() =>
            {
                using Sqlite other = new(ours);
                other.Run("UPDATE \"~brought\" SET told='late'");
            });
            Waiting.For(TimeSpan.FromMilliseconds(200), "a writer that didn't wait would be done by then");
            Assert.False(late.IsCompleted, "Something was written to the file as another was taken in over it");
        };
        Another(3);
        Assert.Equal(400 - 80, Count());
        Assert.True(Waiting.Until(() => late!.IsCompleted, TimeSpan.FromSeconds(60)), "The writer that waited never got to write");
        using (Sqlite taken = new(ours))
        {
            Assert.Equal("late", taken.One("SELECT told FROM \"~brought\""));
        }

        // What the app saves elsewhere while a newer file is being brought over stays.
        DbConnection first = Opened(rig);
        rig.Instance.Between = () =>
        {
            SqlServerRig.Do(first, "DELETE FROM Heap WHERE a < 50");
            first.Dispose();
            SqlConnection.ClearAllPools();
            rig.Instance.Between = null;
        };
        Another(4);
        int saved = Count();
        Assert.True(saved < 400 - 80, "What was saved as the newer file was brought over is gone");
        using (DbConnection connection = Opened(rig))
        {
            SqlServerRig.Do(connection, "DELETE FROM Heap WHERE a < 100");
        }
        SqlConnection.ClearAllPools();
        int left = Count();
        Another(2);
        Assert.Equal(left, Count());

        int Count()
        {
            using DbConnection connection = Opened(rig);
            int count = (int)SqlServerRig.Ask(connection, "SELECT COUNT(*) FROM Heap")!;
            connection.Close();
            SqlConnection.ClearAllPools();
            return count;
        }

        void Another(byte with)
        {
            byte[] other = [.. bytes];
            int free = Enumerable.Range(1, other.Length / DataFile.PageSize).First(page => !other.AsSpan(^(page * DataFile.PageSize)..^((page - 1) * DataFile.PageSize)).ContainsAnyExcept((byte)0));
            other[^((free - 1) * DataFile.PageSize + 1)] = with;
            File.WriteAllBytes(file, other);
        }
    }
}
