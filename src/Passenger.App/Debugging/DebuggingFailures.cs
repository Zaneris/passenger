using Passenger.Core;

namespace Passenger.App.Debugging;

/// <summary>Debugging stopped as the folder it is of ended, why said in each reader's language.</summary>
public sealed class EndedException(Words why) : OperationCanceledException(why.English), IWordedFailure
{
    public Words Why { get; } = why;
}
