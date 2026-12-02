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
