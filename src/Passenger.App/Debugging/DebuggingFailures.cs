using Passenger.Core;

namespace Passenger.App.Debugging;

/// <summary>A text the debugging reads that is not as it must be (a file of breakpoints, a variable's value), why said in each
/// reader's language.</summary>
public sealed class MalformedException(Words why) : FormatException(why.English), IWordedFailure
{
    public Words Why { get; } = why;
}

/// <summary>Debugging stopped as the folder it is of ended, why said in each reader's language.</summary>
public sealed class EndedException(Words why) : OperationCanceledException(why.English), IWordedFailure
{
    public Words Why { get; } = why;
}
