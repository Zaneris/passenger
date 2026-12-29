using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Text;

namespace Passenger.AotLinkerTests;

/// <summary>What a program asks Windows for as it starts: each DLL, and what of it by name.</summary>
internal static class ImportedLibraries
{
    private const int DescriptorLength = 20, NameAt = 12, HintLength = 2;

    public static IReadOnlyList<(string Library, IReadOnlyList<string> Names)> Of(PEReader program)
    {
        List<(string, IReadOnlyList<string>)> found = [];
        BlobReader read = program.GetSectionData(program.PEHeaders.PEHeader!.ImportTableDirectory.RelativeVirtualAddress).GetReader();
        for (int i = 0; ; i++)
        {
            read.Offset = DescriptorLength * i;
            int names = read.ReadInt32();
            read.Offset = (DescriptorLength * i) + NameAt;
            if (read.ReadInt32() is not (not 0 and int library))
            {
                return found;
            }
            found.Add((Text(program, library), [.. Named(program, names)]));
        }
    }

    /// <summary>One asked for by its number has the highest bit, and no name.</summary>
    private static IEnumerable<string> Named(PEReader program, int table)
    {
        BlobReader read = program.GetSectionData(table).GetReader();
        while (read.ReadInt64() is not 0 and long asked)
        {
            yield return asked < 0 ? $"#{asked & ushort.MaxValue}" : Text(program, (int)asked + HintLength);
        }
    }

    private static string Text(PEReader program, int at)
    {
        BlobReader text = program.GetSectionData(at).GetReader();
        return Encoding.ASCII.GetString(text.ReadBytes(text.IndexOf(0)));
    }
}
