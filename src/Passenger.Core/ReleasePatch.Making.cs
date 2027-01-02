using System.Buffers.Binary;
using System.IO.Compression;
using System.Runtime.Versioning;
using System.Text.Json;

namespace Passenger.Core;

/// <summary>A patch made, as a release's workflow makes one.</summary>
public static partial class ReleasePatch
{
    /// <summary>Zstandard's highest level but the three its makers keep for who has the memory to unpack them.</summary>
    private const int Quality = 19;

    /// <summary>Writes the patch that makes <paramref name="release"/>, whose files stand in <paramref name="newer"/>, of the older
    /// release standing in <paramref name="older"/>, through files of its own in <paramref name="work"/>, as many streams at
    /// once as <paramref name="atOnce"/>.</summary>
    public static void Make(Stream into, ReleasedFiles release, string newer, ReleasedFiles before, string older, string work, int atOnce, CancellationToken cancel)
    {
        ReleasedFile[] installed = [.. before.Files.Where(f => Installed(release.System, f.Path))];
        Dictionary<string, ReleasedFile> byPath = installed.ToDictionary(f => f.Path, StringComparer.Ordinal);
        ILookup<string, ReleasedFile> bySum = installed.ToLookup(f => f.Sha256, StringComparer.Ordinal);
        ILookup<string, ReleasedFile> byName = installed.ToLookup(f => Path.GetFileName(f.Path), StringComparer.Ordinal);
        (ReleasedFile File, ReleasedFile? From, string Packed)[] packing = [.. release.Files.Where(f => !bySum.Contains(f.Sha256))
            .Select((f, i) => (f, byPath.GetValueOrDefault(f.Path) ?? (byName[Path.GetFileName(f.Path)].ToList() is [var moved] ? moved : null), Path.Combine(work, $"{i:x8}")))];
        ApartScheduler.ForEach("Patches", packing, atOnce, cancel, each =>
        {
            byte[]? prefix = each.From is { Size: > 0 and <= MostPrefix } from ? File.ReadAllBytes(Path.Combine(older, from.Path)) : null;
            using FileStream file = File.OpenRead(Path.Combine(newer, each.File.Path));
            using FileStream packed = File.Create(each.Packed);
            Pack(file, each.File.Size, prefix, packed);
        });
        Dictionary<string, (ReleasedFile? From, string Packed)> packedBy = packing.ToDictionary(p => p.File.Path, p => (p.From is { Size: > 0 and <= MostPrefix } ? p.From : null, p.Packed), StringComparer.Ordinal);
        List<Change> changes = [];
        foreach (ReleasedFile file in release.Files)
        {
            if (packedBy.TryGetValue(file.Path, out (ReleasedFile? From, string Packed) made))
            {
                changes.Add(new Change(file.Path, made.From?.Path, made.From?.Sha256, made.From?.Size ?? 0, new FileInfo(made.Packed).Length));
            }
            else if (byPath.GetValueOrDefault(file.Path)?.Sha256 != file.Sha256)
            {
                changes.Add(new Change(file.Path, bySum[file.Sha256].First().Path, null, 0, null));
            }
        }
        using MemoryStream signatures = new();
        if (release.Files.Any(f => f.Attributes.Count > 0) && OperatingSystem.IsMacOS())
        {
            byte[] all = SignaturesOf(release, newer);
            Pack(new MemoryStream(all), all.Length, null, signatures);
        }
        byte[] header = JsonSerializer.SerializeToUtf8Bytes(new Header(Format, release.System, before.Version, release.Version, changes, signatures.Length), Headed.Default.Header);
        Span<byte> length = stackalloc byte[4];
        BinaryPrimitives.WriteInt32LittleEndian(length, header.Length);
        into.Write(Mark);
        into.Write(length);
        into.Write(header);
        foreach ((ReleasedFile _, ReleasedFile? _, string packed) in packing)
        {
            using (FileStream part = File.OpenRead(packed))
            {
                part.CopyTo(into);
            }
            File.Delete(packed);
        }
        signatures.WriteTo(into);
    }

    /// <summary>Every signature's attributes, one after another in the list's order.</summary>
    [SupportedOSPlatform("macos")]
    private static byte[] SignaturesOf(ReleasedFiles release, string folder) =>
        [.. release.Files.SelectMany(f => f.Attributes.SelectMany(a => Libc.Attribute(Path.Combine(folder, f.Path), a.Name)))];

    /// <summary>Whether an install has the package's file as it is. Velopack's package holds its own files beside the app's, which
    /// it puts elsewhere or not at all.</summary>
    private static bool Installed(string system, string path) => !system.StartsWith("win", StringComparison.Ordinal)
        || path.StartsWith(WindowsApp, StringComparison.Ordinal) && Path.GetFileName(path) is not ("Squirrel.exe" or "sq.version") && !path.EndsWith("_ExecutionStub.exe", StringComparison.Ordinal);

    private static void Pack(Stream file, long size, byte[]? prefix, Stream into)
    {
        using ZstandardEncoder encoder = new(new ZstandardCompressionOptions { Quality = Quality, WindowLog2 = Window, EnableLongDistanceMatching = true });
        if (prefix is not null)
        {
            encoder.SetPrefix(prefix);
        }
        encoder.SetSourceLength(size);
        using ZstandardStream packing = new(into, encoder, leaveOpen: true);
        file.CopyTo(packing, Chunk);
    }
}
