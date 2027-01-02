using System.Buffers.Binary;
using Passenger.Debugger;

namespace Passenger.UnitTests.Debugger;

/// <summary>The id a Windows PDB holds, by which one of another build is never read as an assembly's: found through the pages
/// its file is made of, wherever they lie and however many streams its directory lists, and none in a file that is no
/// Windows PDB or is cut short.</summary>
public class WindowsPdbIdTests
{
    private const int Page = 512;
    private static readonly Guid Id = new("6f1c2f9e-5b2f-4a53-9d29-0f2c5f7a1b3d");

    /// <summary>A PDB of so many streams, its directory's pages apart: the first stream two pages long, the second holding the id.</summary>
    private static byte[] Pdb(int streams)
    {
        const int BlockMap = 3, IdPage = 5, Directory = 9;
        int numbers = 1 + streams + 2 + 1;
        int pages = (numbers * sizeof(int) + Page - 1) / Page;
        byte[] pdb = new byte[(Directory + (pages * 2)) * Page];
        "Microsoft C/C++ MSF 7.00\r\n\u001aDS\0\0\0"u8.CopyTo(pdb);
        BinaryPrimitives.WriteInt32LittleEndian(pdb.AsSpan(32), Page);
        BinaryPrimitives.WriteInt32LittleEndian(pdb.AsSpan(52), BlockMap);
        for (int i = 0; i < pages; i++)
        {
            BinaryPrimitives.WriteInt32LittleEndian(pdb.AsSpan((BlockMap * Page) + (i * sizeof(int))), Directory + (i * 2));
        }
        List<int> directory = [streams, Page + 1, 28, .. Enumerable.Repeat(0, streams - 2), 7, 8, IdPage];
        for (int i = 0; i < directory.Count; i++)
        {
            int at = ((Directory + (i / (Page / sizeof(int)) * 2)) * Page) + (i % (Page / sizeof(int)) * sizeof(int));
            BinaryPrimitives.WriteInt32LittleEndian(pdb.AsSpan(at), directory[i]);
        }
        Id.TryWriteBytes(pdb.AsSpan((IdPage * Page) + 12));
        return pdb;
    }

    [Fact]
    public void A_windows_pdbs_id_is_found_through_its_pages_and_none_in_a_file_that_is_not_one()
    {
        foreach (int streams in (int[])[2, 40, 1000])
        {
            Assert.True(WindowsPdbs.IdOf(Pdb(streams)) == Id, $"A Windows PDB of {streams} streams was read as another build's, so its assembly has no lines");
        }
        byte[] whole = Pdb(40);
        Assert.Null(WindowsPdbs.IdOf(whole.AsSpan(0, 5 * Page)));
        Assert.Null(WindowsPdbs.IdOf(whole.AsSpan(0, 40)));
        Assert.Null(WindowsPdbs.IdOf("BSJB and a portable PDB's metadata, longer than a page's header is"u8));
    }
}
