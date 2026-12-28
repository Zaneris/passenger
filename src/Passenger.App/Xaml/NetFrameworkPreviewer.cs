using System.Buffers.Binary;
using System.Diagnostics;
using System.Reflection.PortableExecutable;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using Passenger.App.Run;
using Passenger.Core;

namespace Passenger.App.Xaml;

/// <summary>WPF's previewer for a build on .NET Framework (src/Passenger.WpfPreview.NetFramework): one program put into the copy
/// of the build, under the app's own configuration, so .NET Framework finds the project's assemblies there as it does for
/// the app, its binding redirects, probing and settings among them.</summary>
internal static class NetFrameworkPreviewer
{
    private const string Program = "Passenger.WpfPreview.NetFramework.exe";

    /// <summary>Where the CLR header's flags are in it.</summary>
    private const int FlagsInHeader = 16;

    /// <summary>Where the app carries it.</summary>
    public static string Carried => Path.Combine(AppContext.BaseDirectory, "wpfpreview", "netframework", Program);

    /// <summary>The command that previews <paramref name="assembly"/>, the project's in a copy of its build, beside which the
    /// previewer and its configuration are put.</summary>
    public static ProcessStartInfo Command(string assembly)
    {
        string folder = Path.GetDirectoryName(assembly)!;
        string program = Path.Combine(folder, Program);
        AtomicFile.Write(program, Runs32Bit(assembly) ? For32Bit(File.ReadAllBytes(Carried)) : File.ReadAllBytes(Carried));
        AtomicFile.Write(program + ".config", Encoding.UTF8.GetBytes(Configured(assembly + ".config")));
        return ChildProcesses.Command(program, ["--assembly", assembly], folder);
    }

    /// <summary>The app's configuration but for the version of .NET Framework it asks for, which where the machine has an
    /// older one Windows would ask the person to install, in a dialog of its own; an empty one where it has none, as a
    /// library may, or its text doesn't read.</summary>
    private static string Configured(string configuration)
    {
        XDocument read;
        try
        {
            read = File.Exists(configuration) ? XDocument.Load(configuration) : new XDocument(new XElement("configuration"));
        }
        catch (XmlException)
        {
            read = new XDocument(new XElement("configuration"));
        }
        read.Descendants("supportedRuntime").Attributes("sku").Remove();
        return read.ToString();
    }

    /// <summary>Whether the build's program runs as a 32-bit process: built for x86, or for any processor preferring 32 bits.</summary>
    private static bool Runs32Bit(string assembly)
    {
        using FileStream file = File.OpenRead(assembly);
        using PEReader read = new(file);
        return read.PEHeaders.CorHeader?.Flags.HasFlag(CorFlags.Requires32Bit) == true;
    }

    /// <summary>The previewer as one that runs as a 32-bit process, by its CLR header's flag.</summary>
    private static byte[] For32Bit(byte[] program)
    {
        using PEReader read = new(new MemoryStream(program));
        Span<byte> flags = program.AsSpan(read.PEHeaders.CorHeaderStartOffset + FlagsInHeader);
        BinaryPrimitives.WriteInt32LittleEndian(flags, (int)(read.PEHeaders.CorHeader!.Flags | CorFlags.Requires32Bit));
        return program;
    }
}
