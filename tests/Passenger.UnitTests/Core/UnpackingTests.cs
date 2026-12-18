using System.Buffers.Binary;
using System.IO.Compression;
using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;
using System.Text;
using Passenger.Core;

namespace Passenger.UnitTests.Core;

/// <summary>What comes packed from outside Passenger unpacks only to the most its reader takes: a packed stream, a zip's
/// entry, a PDB's embedded text and a module's embedded PDB, however few bytes they are packed in.</summary>
public sealed class UnpackingTests
{
    [Fact]
    public void What_comes_packed_unpacks_only_to_the_most_its_reader_takes() => Cases.All(
        ("A packed stream unpacks to its most and the read past it is refused naming it", A_packed_stream_unpacks_to_its_most_and_the_read_past_it_is_refused_naming_it),
        ("A zips entry saying it unpacks past the most is refused unopened and one within it reads whole", A_zips_entry_saying_it_unpacks_past_the_most_is_refused_unopened_and_one_within_it_reads_whole),
        ("An embedded text saying it inflates past the most or inflating past what it says is read as none", An_embedded_text_saying_it_inflates_past_the_most_or_inflating_past_what_it_says_is_read_as_none),
        ("A modules embedded PDB saying it unpacks past the most is read as none unmade", A_modules_embedded_PDB_saying_it_unpacks_past_the_most_is_read_as_none_unmade),
        ("An embedded text with a byte order mark is read without it in the encoding it names", An_embedded_text_with_a_byte_order_mark_is_read_without_it_in_the_encoding_it_names));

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

    /// <summary>A module whose embedded PDB says it unpacks to 2 GB is read as embedding none, by the debugger's read and by
    /// the search beside it alike, where the library would make room for it all; the same module saying what it holds opens
    /// its PDB.</summary>
    private void A_modules_embedded_PDB_saying_it_unpacks_past_the_most_is_read_as_none_unmade()
    {
        byte[] module = Module();
        byte[] vast = [.. module];
        int header = vast.AsSpan().IndexOf("MPDB"u8);
        BinaryPrimitives.WriteInt32LittleEndian(vast.AsSpan(header + 4), int.MaxValue);

        using (PEReader said = new(new MemoryStream(module, writable: false)))
        {
            DebugDirectoryEntry entry = said.ReadDebugDirectory().Single(e => e.Type == DebugDirectoryEntryType.EmbeddedPortablePdb);
            using MetadataReaderProvider? embedded = PortablePdbs.Embedded(said, entry);
            Assert.NotNull(embedded?.GetMetadataReader().DebugMetadataHeader);
            Assert.True(PortablePdbs.TryOpenAssociated(said, "/nowhere/Shop.dll", _ => null, out MetadataReaderProvider? found), "A module's embedded PDB within the most was not found");
            found.Dispose();
        }
        using PEReader past = new(new MemoryStream(vast, writable: false));
        Assert.Null(PortablePdbs.Embedded(past, past.ReadDebugDirectory().Single(e => e.Type == DebugDirectoryEntryType.EmbeddedPortablePdb)));
        Assert.False(PortablePdbs.TryOpenAssociated(past, "/nowhere/Shop.dll", _ => null, out _), "A module's embedded PDB saying it unpacks to 2 GB was opened");
    }

    /// <summary>A document's embedded text read as an editor reads the file, by every reader of it (#3247): UTF-8 whole, and
    /// one starting with a byte order mark, UTF-8's or UTF-16's, in the encoding the mark names, the mark no part of the text,
    /// packed or not.</summary>
    private void An_embedded_text_with_a_byte_order_mark_is_read_without_it_in_the_encoding_it_names()
    {
        const string code = "partial class Shop { }";
        foreach (Encoding encoding in (Encoding[])[new UTF8Encoding(false), new UTF8Encoding(true), new UnicodeEncoding(false, true)])
        {
            byte[] bytes = [.. encoding.GetPreamble(), .. encoding.GetBytes(code)];
            foreach (bool packed in (bool[])[false, true])
            {
                BlobBuilder blob = new();
                blob.WriteInt32(packed ? bytes.Length : 0);
                blob.WriteBytes(packed ? Deflated(bytes) : bytes);
                MetadataBuilder pdb = new();
                DocumentHandle document = pdb.AddDocument(pdb.GetOrAddDocumentName("/src/Shop.cs"), default, default, default);
                pdb.AddCustomDebugInformation(document, pdb.GetOrAddGuid(new Guid("0E8A571B-6926-466E-B4AD-8AB04611F5FE")), pdb.GetOrAddBlob(blob));
                BlobBuilder written = new();
                new PortablePdbBuilder(pdb, new MetadataBuilder().GetRowCounts(), default).Serialize(written);
                using MetadataReaderProvider provider = MetadataReaderProvider.FromPortablePdbImage(written.ToImmutableArray());
                MetadataReader reader = provider.GetMetadataReader();
                string? read = PortablePdbs.EmbeddedText(reader, reader.Documents.Single());
                Assert.True(read == code, $"An embedded text of {encoding.WebName}{(encoding.GetPreamble().Length > 0 ? " with its mark" : string.Empty)}{(packed ? ", packed," : string.Empty)} read as \"{read}\"");
            }
        }
    }

    /// <summary>A module of no code with its portable PDB embedded, as a build with DebugType embedded makes one.</summary>
    private static byte[] Module()
    {
        MetadataBuilder metadata = new();
        metadata.AddModule(0, metadata.GetOrAddString("Shop.dll"), metadata.GetOrAddGuid(Guid.NewGuid()), default, default);
        metadata.AddAssembly(metadata.GetOrAddString("Shop"), new Version(1, 0, 0, 0), default, default, default, AssemblyHashAlgorithm.None);
        metadata.AddTypeDefinition(default, default, metadata.GetOrAddString("<Module>"), default, MetadataTokens.FieldDefinitionHandle(1), MetadataTokens.MethodDefinitionHandle(1));
        BlobBuilder pdb = new();
        PortablePdbBuilder symbols = new(new MetadataBuilder(), metadata.GetRowCounts(), default);
        BlobContentId id = symbols.Serialize(pdb);
        DebugDirectoryBuilder debug = new();
        debug.AddCodeViewEntry("Shop.pdb", id, symbols.FormatVersion);
        debug.AddEmbeddedPortablePdbEntry(pdb, symbols.FormatVersion);
        BlobBuilder image = new();
        new ManagedPEBuilder(PEHeaderBuilder.CreateLibraryHeader(), new MetadataRootBuilder(metadata), new BlobBuilder(), debugDirectoryBuilder: debug).Serialize(image);
        return image.ToArray();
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
