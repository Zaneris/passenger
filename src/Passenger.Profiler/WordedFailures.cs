using Passenger.Core;

namespace Passenger.Profiler;

/// <summary>Something the profiler could not do, its words kept (<see cref="IWordedFailure"/>): caught where an
/// InvalidOperationException is, said in the person's language in the window and in English to a log and an agent.</summary>
public sealed class ProfilerFailure(Words why, Exception? inner = null) : InvalidOperationException(why.English, inner), IWordedFailure
{
    public Words Why { get; } = why;
}

/// <summary>A wait of the profiler's past its limit, its words kept, caught where a TimeoutException is.</summary>
public sealed class ProfilerTimeout(Words why, Exception? inner = null) : TimeoutException(why.English, inner), IWordedFailure
{
    public Words Why { get; } = why;
}

/// <summary>What another process sent the profiler that does not read, its words kept, caught where an
/// IOException is.</summary>
public sealed class ProfilerMisread(Words why, Exception? inner = null) : IOException(why.English, inner), IWordedFailure
{
    public Words Why { get; } = why;
}

/// <summary>A file the profiler opened that is not what it should be, its words kept, caught where an IOException is.</summary>
public sealed class ProfilerFileMisread(Words why) : IOException(why.English), IWordedFailure
{
    public Words Why { get; } = why;
}

/// <summary>What this system does not let the profiler do, its words kept, caught where a PlatformNotSupportedException is.</summary>
public sealed class ProfilerUnsupported(Words why) : PlatformNotSupportedException(why.English), IWordedFailure
{
    public Words Why { get; } = why;
}
