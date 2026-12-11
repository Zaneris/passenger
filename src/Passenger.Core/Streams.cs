using System.IO.Compression;

namespace Passenger.Core;

/// <summary>A stream read whole but never past the most its reader takes, however long it says it is or runs on: a file, a
/// zip's entry or an answer read a chunk at a time, given up the moment it would hold more. A packed stream from outside
/// Passenger is unpacked only here (<see cref="Unpacking"/>, a zip's entries through <see cref="ZipEntries"/>), held so to
/// the most its reader takes however few bytes it is packed in.</summary>
public static partial class Streams
{
    private const int Chunk = 81920;

    /// <summary>Its bytes to its end, or null where it holds more than <paramref name="most"/>.</summary>
    public static byte[]? Bounded(Stream stream, long most)
    {
        using MemoryStream read = new();
        byte[] chunk = new byte[Chunk];
        int got;
        while ((got = stream.Read(chunk)) > 0)
        {
            if (read.Length + got > most)
            {
                return null;
            }
            read.Write(chunk, 0, got);
        }
        return read.ToArray();
    }

    /// <summary>As <see cref="Bounded"/>, read without holding a thread while it waits.</summary>
    public static async Task<byte[]?> BoundedAsync(Stream stream, long most, CancellationToken cancel)
    {
        using MemoryStream read = new();
        byte[] chunk = new byte[Chunk];
        int got;
        while ((got = await stream.ReadAsync(chunk, cancel).ConfigureAwait(false)) > 0)
        {
            if (read.Length + got > most)
            {
                return null;
            }
            read.Write(chunk, 0, got);
        }
        return read.ToArray();
    }

    /// <summary><paramref name="packed"/> unpacked as it is read, only forward, and disposed with it: the read that would take
    /// it past <paramref name="most"/> bytes throws <see cref="PastMostException"/> naming it <paramref name="named"/>, having
    /// unpacked at most one byte more.</summary>
    public static Stream Unpacking(Stream packed, Packing packing, long most, Words named) => Holding(packing switch
    {
        Packing.Deflate => new DeflateStream(packed, CompressionMode.Decompress),
        _ => new GZipStream(packed, CompressionMode.Decompress),
    }, most, named);

    /// <summary><paramref name="stream"/> held to <paramref name="most"/> bytes as <see cref="Unpacking"/> holds one.</summary>
    internal static Stream Holding(Stream stream, long most, Words named) => new Held(stream, most, named);

    /// <summary>A stream read through another, which it disposes, asking it at each read for no more than one byte past the
    /// most, so it unpacks no further than that before the read throws.</summary>
    private sealed class Held(Stream inner, long most, Words named) : Stream
    {
        private long given;

        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => false;

        public override long Length => throw new NotSupportedException();

        public override long Position
        {
            get => given;
            set => throw new NotSupportedException();
        }

        public override int Read(byte[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));

        public override int Read(Span<byte> buffer) => Given(inner.Read(buffer[..Asked(buffer.Length)]));

        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
            ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) =>
            Given(await inner.ReadAsync(buffer[..Asked(buffer.Length)], cancellationToken).ConfigureAwait(false));

        public override void Flush()
        {
        }

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                inner.Dispose();
            }
            base.Dispose(disposing);
        }

        public override async ValueTask DisposeAsync()
        {
            await inner.DisposeAsync().ConfigureAwait(false);
            await base.DisposeAsync().ConfigureAwait(false);
        }

        /// <summary>How much of a read's room is asked of the inner stream: up to one byte past the most, which tells a stream
        /// that ends there from one that runs on.</summary>
        private int Asked(int room) => most - given < room ? (int)(most - given) + 1 : room;

        private int Given(int got)
        {
            given += got;
            return given > most ? throw new PastMostException(named, most) : got;
        }
    }
}

/// <summary>How a stream from outside Passenger is packed: deflate's raw blocks (a PDB's embedded source), or gzip's frame
/// around them (an answer sent gzipped).</summary>
public enum Packing
{
    Deflate,
    GZip,
}
