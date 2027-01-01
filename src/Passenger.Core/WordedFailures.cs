using System.Text.Json;

namespace Passenger.Core;

/// <summary>A text or value Passenger reads that is not as it must be (a command line, a file it keeps, a file of
/// breakpoints, another program's answer), why said in each reader's language.</summary>
public sealed class MalformedException(Words why, Exception? inner = null) : FormatException(why.English, inner), IWordedFailure
{
    public Words Why { get; } = why;
}

/// <summary>What Passenger was asked to do and could not, as things stand, why said in each reader's language.</summary>
public sealed class RefusedOperationException(Words why, Exception? inner = null) : InvalidOperationException(why.English, inner), IWordedFailure
{
    public Words Why { get; } = why;
}

/// <summary>A file, folder or stream Passenger could not read, write or use, why said in each reader's language.</summary>
public sealed class DiskRefusedException(Words why, Exception? inner = null) : IOException(why.English, inner), IWordedFailure
{
    public Words Why { get; } = why;
}

/// <summary>A packed stream or a zip's entry from outside Passenger that unpacks to more than the most its reader takes
/// (<see cref="Streams.Unpacking"/>, <see cref="ZipEntry.Open"/>): <see cref="Named"/> as the reader named it, refused at the
/// read that would pass <see cref="Most"/> bytes, or unopened where its zip says so.</summary>
public sealed class PastMostException(Words named, long most) : IOException(Streams.UnpacksPast(named, Sizes.Words(most)).English), IWordedFailure
{
    public Words Named { get; } = named;

    public long Most { get; } = most;

    public Words Why => Streams.UnpacksPast(Named, Sizes.Words(Most));
}

/// <summary>A file refused as JSON for the characters of its text, its words kept (<see cref="IWordedFailure"/>).</summary>
public sealed class NotUtf8Exception(Words why) : JsonException(why.English), IWordedFailure
{
    public Words Why { get; } = why;
}
