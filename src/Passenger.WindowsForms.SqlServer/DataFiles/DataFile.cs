using System.Buffers.Binary;
using System.Globalization;
using System.Numerics;

namespace Passenger.WindowsForms.SqlServer.DataFiles;

/// <summary>The pages of a database's file as SQL Server writes it (.mdf), read by their numbers and never written. How they are laid out was
/// worked out from files a server made, by what changes in them with what is done, and holds for the versions a server was asked of. Every
/// page in use has to have the checksum SQL Server gave it: a file is read whole and right, or refused.</summary>
internal sealed class DataFile : IDisposable
{
    public const int PageSize = 8192;

    /// <summary>What a page is, in its second byte.</summary>
    public const byte OfRows = 1, OfLongMixed = 3, OfLongTree = 4, OfMap = 10, OfBoot = 13, OfHeader = 15;

    private const int Boot = 9, Only = 1;

    /// <summary>One page in so many says of those after it which are in use, and a map tells of so many pages.</summary>
    private const int UseEvery = 8088, MapEvery = 511232, ExtentPages = 8;

    private readonly FileStream stream;
    private readonly byte[] boot;
    private readonly Dictionary<int, byte[]> kept = [];

    public DataFile(string path)
    {
        stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        try
        {
            Pages = (int)Math.Min(int.MaxValue, stream.Length / PageSize);
            if (stream.Length % PageSize != 0 || Pages <= Boot || Raw(0)[1] != OfHeader || Raw(Boot)[1] != OfBoot)
            {
                throw UnreadException.Damaged(0);
            }
            Version = Short(Raw(Boot), 100);
            Known = Known.Versions.TryGetValue(Version, out Known? known) ? known : throw new UnreadException(Refusals.With(Refusals.FileOfVersionKey, ("{version}", Version.ToString(CultureInfo.InvariantCulture))));
            boot = Page(Boot);
            const uint ClosedCleanly = 0x4000_0000;
            if ((Whole(boot, 132) & ClosedCleanly) == 0)
            {
                throw new UnreadException(Refusals.With(Refusals.FileNotClosedKey));
            }
        }
        catch
        {
            stream.Dispose();
            throw;
        }
    }

    public int Pages { get; }

    public int Version { get; }

    /// <summary>What is known of files of its version.</summary>
    public Known Known { get; }

    /// <summary>Refuses what files of its version aren't known to hold.</summary>
    public void Hold(bool isKnown, FormattableString what)
    {
        if (!isKnown)
        {
            string said = FormattableString.Invariant(what);
            throw Known.IsWhole ? UnreadException.Holds(said) : new UnreadException(Refusals.With(Refusals.FileHoldsOfVersionKey, ("{version}", Version.ToString(CultureInfo.InvariantCulture)), ("{what}", said)));
        }
    }

    /// <summary>The first page of the list by which all else is found.</summary>
    public int First => Number(boot, 612);

    public static ushort Short(ReadOnlySpan<byte> bytes, int at) => BinaryPrimitives.ReadUInt16LittleEndian(bytes[at..]);

    public static uint Whole(ReadOnlySpan<byte> bytes, int at) => BinaryPrimitives.ReadUInt32LittleEndian(bytes[at..]);

    public static ulong Long(ReadOnlySpan<byte> bytes, int at) => BinaryPrimitives.ReadUInt64LittleEndian(bytes[at..]);

    /// <summary>A page's number where one names another, by its file as well: 0 for none.</summary>
    public static int Number(ReadOnlySpan<byte> bytes, int at)
    {
        (uint page, int file) = (Whole(bytes, at), Short(bytes, at + 4));
        return page == 0 ? 0 : file == Only && page <= int.MaxValue ? (int)page : throw UnreadException.Holds(string.Create(CultureInfo.InvariantCulture, $"data file {file}"));
    }

    /// <summary>The page after one, of those of its kind.</summary>
    public static int Next(ReadOnlySpan<byte> page) => Number(page, 16);

    /// <summary>The number of what a page is a part of.</summary>
    public static ulong Unit(ReadOnlySpan<byte> page) => (ulong)Short(page, 6) << 48 | (ulong)Whole(page, 24) << 16;

    private byte[] Raw(int number)
    {
        byte[] page = new byte[PageSize];
        stream.Position = (long)number * PageSize;
        stream.ReadExactly(page);
        return page;
    }

    public byte[] Page(int number)
    {
        const int Most = 4096;
        if (kept.TryGetValue(number, out byte[]? known))
        {
            return known;
        }
        if (number < 0 || number >= Pages)
        {
            throw UnreadException.Damaged(number);
        }
        byte[] page = Raw(number);
        if (!HasChecksum(page) || Checksum(page) != Whole(page, 60) || Whole(page, 32) != number || Short(page, 36) != Only)
        {
            throw UnreadException.Damaged(number);
        }
        if (kept.Count >= Most)
        {
            kept.Clear();
        }
        return kept[number] = page;
    }

    /// <summary>Each sector's words put together, and the sectors', each turned by its place.</summary>
    private static uint Checksum(ReadOnlySpan<byte> page)
    {
        const int Sector = 512, Sectors = PageSize / Sector, Itself = 60;
        uint all = 0;
        for (int sector = 0; sector < Sectors; sector++)
        {
            uint one = 0;
            for (int at = sector * Sector; at < (sector + 1) * Sector; at += sizeof(uint))
            {
                one ^= at == Itself ? 0 : Whole(page, at);
            }
            all ^= BitOperations.RotateLeft(one, Sectors - 1 - sector);
        }
        return all;
    }

    private static bool HasChecksum(ReadOnlySpan<byte> page) => (Short(page, 4) & 0x200) != 0;

    /// <summary>Holds every page in use to its checksum, those of no table of the app's among them. A few of the server's own have none, as they
    /// were never written again: one of those is refused only where something is to be read from it.</summary>
    public void Check()
    {
        for (int number = 0; number < Pages; number++)
        {
            if (IsUsed(number) && HasChecksum(Raw(number)))
            {
                _ = Page(number);
            }
        }
    }

    private bool IsUsed(int number)
    {
        const int Before = 100, Used = 0x40;
        byte[] uses = Page(number < UseEvery ? 1 : number / UseEvery * UseEvery);
        return (uses[Before + number % UseEvery] & Used) != 0;
    }

    /// <summary>The pages of a part of a table, by its maps, each once.</summary>
    public IEnumerable<int> PagesOf(int map, ulong unit)
    {
        HashSet<int> maps = [], given = [];
        while (map != 0)
        {
            byte[] page = Page(map);
            if (page[1] != OfMap || Unit(page) != unit || !maps.Add(map))
            {
                throw UnreadException.Damaged(map);
            }
            // Its first row tells where what it covers begins, and up to eight pages that stand alone; its second has a bit for each eight pages.
            ReadOnlyMemory<byte> row = page.AsMemory(Slot(page, 0)), extents = page.AsMemory(Slot(page, 1) + 4, MapEvery / ExtentPages / 8);
            int start = Number(row.Span, 40);
            for (int i = 0; i < ExtentPages; i++)
            {
                int alone = Number(row.Span, 46 + i * 6);
                if (alone != 0 && IsUsed(alone) && given.Add(alone))
                {
                    yield return alone;
                }
            }
            for (int extent = 0; extent < MapEvery / ExtentPages; extent++)
            {
                if ((extents.Span[extent / 8] >> extent % 8 & 1) == 0)
                {
                    continue;
                }
                for (int number = start + extent * ExtentPages; number < start + (extent + 1) * ExtentPages; number++)
                {
                    if (number < Pages && IsUsed(number) && given.Add(number))
                    {
                        yield return number;
                    }
                }
            }
            map = Next(page);
        }
    }

    /// <summary>How many rows a page has places for.</summary>
    public static int Slots(ReadOnlySpan<byte> page) => Short(page, 22);

    /// <summary>Where a page's row begins, as its last bytes tell, the first row's last; 0 for a place without one.</summary>
    public static int Slot(ReadOnlySpan<byte> page, int slot)
    {
        const int Header = 96;
        int at = PageSize - sizeof(ushort) * (slot + 1);
        int found = slot < Slots(page) && at >= Header ? Short(page, at) : -1;
        return found == 0 || found is >= Header and < PageSize - sizeof(uint) ? found : throw UnreadException.Damaged((int)Whole(page, 32));
    }

    public void Dispose() => stream.Dispose();
}
