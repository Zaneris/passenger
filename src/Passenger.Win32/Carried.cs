using System.IO.Compression;

namespace Passenger.Win32;

/// <summary>What Passenger carries packed in this assembly, opened.</summary>
internal static class Carried
{
    public static Stream Open(string name) => new GZipStream(typeof(Carried).Assembly.GetManifestResourceStream(name)!, CompressionMode.Decompress);
}
