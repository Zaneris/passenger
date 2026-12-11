using System.IO.Compression;
using System.Text;
using Passenger.Core;

namespace Passenger.UnitTests.Core;

/// <summary>What comes packed from outside Passenger unpacks only to the most its reader takes: a packed stream, a zip's
/// entry and a PDB's embedded text, however few bytes they are packed in.</summary>
public sealed class UnpackingTests
{
    [Fact]
    public void What_comes_packed_unpacks_only_to_the_most_its_reader_takes() => Cases.All(
        ("A packed stream unpacks to its most and the read past it is refused naming it", A_packed_stream_unpacks_to_its_most_and_the_read_past_it_is_refused_naming_it),
        ("A zips entry saying it unpacks past the most is refused unopened and one within it reads whole", A_zips_entry_saying_it_unpacks_past_the_most_is_refused_unopened_and_one_within_it_reads_whole),
        ("An embedded text saying it inflates past the most or inflating past what it says is read as none", An_embedded_text_saying_it_inflates_past_the_most_or_inflating_past_what_it_says_is_read_as_none));

    /// <summary>A gzipped stream of 8 MB of one byte, packed in some kilobytes, reads to the most whole and refuses the read
    /// that would pass it, never having given a byte past the most.</summary>
    private void A_packed_stream_unpacks_to_its_most_and_the_read_past_it_is_refused_naming_it()
    {
        using (Stream within = Streams.Unpacking(new MemoryStream(Packed(1024)), Packing.GZip, 1024, Words.Verbatim("short.gz")))
        {
            Assert.Equal(1024, Streams.Bounded(within, 1 << 20)?.Length);
        }
        using Stream past = Streams.Unpacking(new MemoryStream(Packed(8 << 20)), Packing.GZip, 1024, Words.Verbatim("long.gz"));
        byte[] room = new byte[100];
        int given = 0;
        PastMostException refused = Assert.Throws<PastMostException>(() =>
        {
            for (int got; (got = past.Read(room)) > 0;)
            {
                given += got;
            }
        });
        Assert.Equal("long.gz unpacks to more than the 1 KB Passenger reads", refused.Why.English);
        Assert.True(given <= 1024, $"A stream held to 1,024 bytes gave {given} before it was refused");
    }

    /// <summary>An entry whose zip says it unpacks to more than the most is refused before a byte of it unpacks; one within
    /// it reads whole, its text or its bytes.</summary>
    private void A_zips_entry_saying_it_unpacks_past_the_most_is_refused_unopened_and_one_within_it_reads_whole()
    {
        using MemoryStream zipped = new();
        using (ZipArchive written = new(zipped, ZipArchiveMode.Create, leaveOpen: true))
        {
            using (StreamWriter text = new(written.CreateEntry("package/package.json").Open()))
            {
                text.Write("{\"name\":\"left-pad\"}");
            }
            using Stream large = written.CreateEntry("package/data.bin").Open();
            large.Write(new byte[1 << 20]);
        }
        zipped.Position = 0;
        using ZipEntries read = ZipEntries.Read(zipped);

        Assert.Equal(["package/package.json", "package/data.bin"], read.Entries.Select(e => e.Path));
        Assert.Equal("{\"name\":\"left-pad\"}", read.Entry("package/package.json")!.Text(ZipEntries.MostManifest));
        ZipEntry data = read.Entry("package/data.bin")!;
        PastMostException refused = Assert.Throws<PastMostException>(() => data.Open(64 << 10));
        Assert.Equal("package/data.bin unpacks to more than the 64 KB Passenger reads", refused.Why.English);
        Assert.Equal(1 << 20, data.Bytes(1 << 20).Length);
        Assert.Null(read.Entry("package/missing.json"));
    }

    /// <summary>A PDB's embedded text is inflated into the length its blob says: one saying more than the editor opens is
    /// read as none, unmade, as is one inflating to more than it says; one as it says reads whole.</summary>
    private void An_embedded_text_saying_it_inflates_past_the_most_or_inflating_past_what_it_says_is_read_as_none()
    {
        byte[] code = Encoding.UTF8.GetBytes("partial class Shop { }");
        byte[] deflated = Deflated(code);

        Assert.Equal(code, PortablePdbs.EmbeddedBytes(code.Length, deflated));
        Assert.Equal(code, PortablePdbs.EmbeddedBytes(0, code));
        Assert.Null(PortablePdbs.EmbeddedBytes(code.Length - 1, deflated));
        long before = GC.GetAllocatedBytesForCurrentThread();
        Assert.Null(PortablePdbs.EmbeddedBytes(int.MaxValue, deflated));
        Assert.True(GC.GetAllocatedBytesForCurrentThread() - before < 64 << 10, "An embedded text saying it inflates to 2 GB was made room for before it was refused");
    }

    /// <summary>A stream of so many bytes of one value, gzipped.</summary>
    private static byte[] Packed(int length)
    {
        using MemoryStream packed = new();
        using (GZipStream gzip = new(packed, CompressionLevel.SmallestSize, leaveOpen: true))
        {
            gzip.Write(new byte[length]);
        }
        return packed.ToArray();
    }

    private static byte[] Deflated(byte[] bytes)
    {
        using MemoryStream packed = new();
        using (DeflateStream deflate = new(packed, CompressionLevel.Optimal, leaveOpen: true))
        {
            deflate.Write(bytes);
        }
        return packed.ToArray();
    }
}
