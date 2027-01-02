using System.Buffers.Binary;
using System.ComponentModel;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Passenger.Core;

/// <summary>What makes one release's files out of an older one's (Passenger-patch-osx-arm64-from-1.0.0): eight bytes naming
/// it, its header's length, the header, then a Zstandard stream for each file it names that isn't taken as it is, each with
/// the older file as its prefix where it has one, and one of every signature's attributes. A file the header doesn't name is
/// the older release's of the same path. Read as untrusted even once its SHA-256 is the release's: what it gives is measured by
/// <see cref="ReleasedFiles"/>, whose sizes bound all that is read and written, and it says no path to write to at all.</summary>
[VerbatimWords("why a patch is refused, which the log alone says: the person is given the whole download")]
public static partial class ReleasePatch
{
    private const int Format = 1;

    /// <summary>The most a patch's header may be.</summary>
    private const int MostHeader = 16 << 20;

    /// <summary>The largest older file held in memory as a stream's prefix, a patch's one file at a time.</summary>
    public const long MostPrefix = 256 << 20;

    /// <summary>The window a stream may ask memory for, as a power of two: 128 MB.</summary>
    private const int Window = 27;

    private static ReadOnlySpan<byte> Mark => "PSGPATCH"u8;

    /// <summary>Where Velopack's package holds the app, which an install on Windows has in its current folder.</summary>
    public const string WindowsApp = "lib/app/";

    /// <summary>The name of the patch from a version among the files of the release it makes.</summary>
    public static string NameFor(string system, string from) => $"Passenger-patch-{system}-from-{from}";

    /// <summary>Makes every file of <paramref name="release"/> from the older release's, each where <paramref name="older"/> says an
    /// install has it and only read, written to what <paramref name="into"/> gives for it, and its signature's attributes handed
    /// to <paramref name="sign"/> once all files are written. Throws <see cref="ReleaseRefusedException"/> where the patch isn't
    /// the one from <paramref name="from"/>, an older file isn't as it was released, or a file made isn't the release's.</summary>
    public static void Apply(Stream patch, ReleasedFiles release, string from, Func<string, string?> older, Func<ReleasedFile, Stream> into,
        Action<ReleasedFile, ReleasedAttribute, byte[]>? sign, CancellationToken cancel)
    {
        Header header = HeaderOf(patch, release, from);
        Dictionary<string, Change> changes = header.Files!.ToDictionary(c => c.Path!, StringComparer.Ordinal);
        foreach (ReleasedFile file in release.Files)
        {
            cancel.ThrowIfCancellationRequested();
            Change change = changes.GetValueOrDefault(file.Path) ?? new Change(file.Path, file.Path, null, 0, null);
            using IncrementalHash sha256 = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            using (Stream made = into(file))
            {
                if (change.Length is { } length)
                {
                    byte[]? prefix = change.From is null ? null : Prefix(older, change, cancel);
                    using Part part = new(patch, length);
                    Unpack(part, prefix, file.Path, file.Size, (bytes, _) => Take(bytes, sha256, made), cancel);
                }
                else
                {
                    Copy(older, change.From!, file, sha256, made, cancel);
                }
            }
            if (Convert.ToHexStringLower(sha256.GetHashAndReset()) != file.Sha256)
            {
                throw change.Length is null ? Altered($"{change.From} isn't as it was released") : new ReleaseRefusedException($"the patch makes another {file.Path} than the release's");
            }
        }
        Sign(patch, header.Attributes, release, sign, cancel);
        if (patch.ReadByte() >= 0)
        {
            throw new ReleaseRefusedException("the patch goes on past its end");
        }
    }

    /// <summary>An installed file that isn't as its release had it.</summary>
    private static ReleaseRefusedException Altered(string what) => new($"the installed {what}") { OfInstall = true };

    private static void Take(ReadOnlySpan<byte> bytes, IncrementalHash sha256, Stream into)
    {
        sha256.AppendData(bytes);
        into.Write(bytes);
    }

    /// <summary>The header, refused where it is none, is of another format, system or version, or names a file the release hasn't,
    /// out of the release's order, a path no release has or a size past the limits.</summary>
    private static Header HeaderOf(Stream patch, ReleasedFiles release, string from)
    {
        Span<byte> start = stackalloc byte[12];
        if (patch.ReadAtLeast(start, start.Length, throwOnEndOfStream: false) < start.Length || !start[..8].SequenceEqual(Mark)
            || BinaryPrimitives.ReadInt32LittleEndian(start[8..]) is not (> 0 and <= MostHeader and var length))
        {
            throw new ReleaseRefusedException("the patch is none of Passenger's");
        }
        byte[] json = new byte[length];
        Header? header;
        try
        {
            patch.ReadExactly(json);
            header = JsonSerializer.Deserialize(json, Headed.Default.Header);
        }
        catch (Exception unread) when (unread is JsonException or EndOfStreamException)
        {
            throw new ReleaseRefusedException($"the patch's header doesn't read: {unread.Message}");
        }
        if (header is not { Format: Format, Files: { } files } || header.System != release.System || header.From != from || header.To != release.Version)
        {
            throw new ReleaseRefusedException($"the patch is of format {Numbers.Said(header?.Format ?? 0)}, from {header?.From} to {header?.To} for {header?.System}, not from {from} to {release.Version} for {release.System}");
        }
        string? before = null;
        foreach (Change? change in files)
        {
            if (change is not { Path: { } path } || release.Named(path) is null || before is not null && string.CompareOrdinal(before, path) >= 0
                || change.From is { } older && ReleasedFiles.WhyNotPath(older) is not null || change.From is null && change.Length is null
                || change.Length is < 0 or > ReleasedFiles.MostFile
                || change is { From: not null, Length: not null } && (change.FromSize is < 0 or > MostPrefix || change.FromSha256 is not { } sum || !ReleasedFiles.IsHash(sum)))
            {
                throw new ReleaseRefusedException($"the patch's header holds an entry that is none: {TextCuts.To(change?.Path ?? string.Empty, 200)}");
            }
            before = path;
        }
        return header;
    }

    /// <summary>The older file whole in memory, the very bytes whose SHA-256 is its release's.</summary>
    private static byte[] Prefix(Func<string, string?> older, Change change, CancellationToken cancel)
    {
        using FileStream file = Older(older, change.From!);
        if (file.Length != change.FromSize)
        {
            throw Altered($"{change.From} has {Numbers.Said(file.Length)} bytes, where the released one has {Numbers.Said(change.FromSize)}");
        }
        byte[] whole = GC.AllocateUninitializedArray<byte>((int)change.FromSize, pinned: true);
        file.ReadExactly(whole);
        cancel.ThrowIfCancellationRequested();
        return Convert.ToHexStringLower(SHA256.HashData(whole)) == change.FromSha256 ? whole
            : throw Altered($"{change.From} isn't as it was released");
    }

    private static void Copy(Func<string, string?> older, string from, ReleasedFile file, IncrementalHash sha256, Stream into, CancellationToken cancel)
    {
        using FileStream read = Older(older, from);
        if (read.Length != file.Size)
        {
            throw Altered($"{file.Path} has {Numbers.Said(read.Length)} bytes, where the released one has {Numbers.Said(file.Size)}");
        }
        byte[] buffer = new byte[Chunk];
        long left = file.Size;
        while (left > 0 && read.Read(buffer, 0, (int)Math.Min(left, buffer.Length)) is > 0 and var got)
        {
            cancel.ThrowIfCancellationRequested();
            Take(buffer.AsSpan(0, got), sha256, into);
            left -= got;
        }
    }

    /// <summary>An older file opened to be read, one that is a link or not there refused.</summary>
    private static FileStream Older(Func<string, string?> older, string file)
    {
        if (older(file) is not { } path || new FileInfo(path) is not { Exists: true, LinkTarget: null })
        {
            throw Altered($"{file} is not there, or a link");
        }
        return new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1, FileOptions.SequentialScan);
    }

    private const int Chunk = 1 << 17;

    private delegate void Unpacked(ReadOnlySpan<byte> bytes, long at);

    /// <summary>A stream of the patch unpacked, held to the <paramref name="size"/> it is to come to.</summary>
    private static void Unpack(Part part, byte[]? prefix, string what, long size, Unpacked take, CancellationToken cancel)
    {
        long come = 0;
        using ZstandardDecoder decoder = new(Window);
        if (prefix is { Length: > 0 })
        {
            decoder.SetPrefix(prefix);
        }
        using ZstandardStream unpacking = new(part, decoder, leaveOpen: true);
        byte[] buffer = new byte[Chunk];
        while (Next() is > 0 and var got)
        {
            cancel.ThrowIfCancellationRequested();
            if (come + got > size)
            {
                throw new ReleaseRefusedException($"the patch makes {what} larger than the release's");
            }
            take(buffer.AsSpan(0, got), come);
            come += got;
        }
        if (come != size || !part.Ended)
        {
            throw new ReleaseRefusedException($"the patch makes {Numbers.Said(come)} bytes of {what}, where the release's has {Numbers.Said(size)}");
        }

        // The stream's own fault apart from the disk's, which says nothing of the patch.
        int Next()
        {
            try
            {
                return unpacking.Read(buffer);
            }
            catch (Exception bad) when (bad is InvalidDataException || bad is IOException && !part.Unread)
            {
                throw new ReleaseRefusedException($"the patch's {what} doesn't unpack: {bad.Message}");
            }
        }
    }

    /// <summary>The signatures' attributes, one stream of them all in the list's order, each measured before it is handed on.</summary>
    private static void Sign(Stream patch, long length, ReleasedFiles release, Action<ReleasedFile, ReleasedAttribute, byte[]>? sign, CancellationToken cancel)
    {
        long size = release.Files.Sum(f => f.Attributes.Sum(a => a.Size));
        if (size == 0 && length == 0)
        {
            return;
        }
        if (length is <= 0 or > ReleasedFiles.MostAttributes || sign is null)
        {
            throw new ReleaseRefusedException("the patch has no signatures where the release has, or some where it has none");
        }
        byte[] all = new byte[size];
        using (Part part = new(patch, length))
        {
            Unpack(part, null, "signatures", size, (bytes, at) => bytes.CopyTo(all.AsSpan((int)at)), cancel);
        }
        int at = 0;
        foreach (ReleasedFile file in release.Files)
        {
            foreach (ReleasedAttribute attribute in file.Attributes)
            {
                byte[] value = all[at..(at + (int)attribute.Size)];
                at += value.Length;
                if (Convert.ToHexStringLower(SHA256.HashData(value)) != attribute.Sha256)
                {
                    throw new ReleaseRefusedException($"the patch makes another signature of {file.Path} than the release's");
                }
                sign(file, attribute, value);
            }
        }
    }

    /// <summary>The next <paramref name="length"/> bytes of the patch, as a stream of their own.</summary>
    private sealed class Part(Stream patch, long length) : Stream
    {
        private readonly long whole = length;
        private long left = length;

        public bool Ended => left == 0;

        /// <summary>Whether the disk refused to give the patch's bytes.</summary>
        public bool Unread { get; private set; }

        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => false;

        public override long Length => whole;

        public override long Position { get => whole - left; set => throw new NotSupportedException(); }

        public override int Read(Span<byte> buffer)
        {
            try
            {
                int got = left == 0 ? 0 : patch.Read(buffer[..(int)Math.Min(buffer.Length, left)]);
                left -= got;
                return got;
            }
            catch (IOException)
            {
                Unread = true;
                throw;
            }
        }

        public override int Read(byte[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));

        public override void Flush()
        {
        }

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }

    private sealed record Header(int Format, string? System, string? From, string? To, IReadOnlyList<Change>? Files, long Attributes);

    /// <summary>How a file of the release is made: taken as it is from an older one (no length), or unpacked from the next
    /// <paramref name="Length"/> bytes, over the older file <paramref name="From"/> where it has one.</summary>
    private sealed record Change(string? Path, string? From, string? FromSha256, long FromSize, long? Length);

    [JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
    [JsonSerializable(typeof(Header))]
    private sealed partial class Headed : JsonSerializerContext;
}
