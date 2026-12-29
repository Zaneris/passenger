using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Text;

namespace Passenger.AotLinkerTests;

/// <summary>The DLLs a program asks Windows for as it starts.</summary>
internal static class ImportedLibraries
{
    private const int DescriptorLength = 20, NameAt = 12;

    public static IReadOnlyList<string> Of(PEReader program)
    {
        List<string> found = [];
        DirectoryEntry imports = program.PEHeaders.PEHeader!.ImportTableDirectory;
        BlobReader read = program.GetSectionData(imports.RelativeVirtualAddress).GetReader();
        for (int i = 0; ; i++)
        {
            read.Offset = (DescriptorLength * i) + NameAt;
            if (read.ReadInt32() is not (not 0 and int name))
            {
                return found;
            }
            BlobReader text = program.GetSectionData(name).GetReader();
            found.Add(Encoding.ASCII.GetString(text.ReadBytes(text.IndexOf(0))));
        }
    }
}
