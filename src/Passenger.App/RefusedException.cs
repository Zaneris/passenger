using Passenger.App.Run;
using Passenger.Core;

namespace Passenger.App;

/// <summary>A refusal thrown, its words kept: the window says them in the person's language (<see cref="Why"/>), its
/// message in English, as an agent's answer and a log say it; the failure it was refused for within, where one was.</summary>
public sealed class RefusedException(Words why, Exception? inner = null) : InvalidOperationException(why.English, inner), IWordedFailure
{
    public Words Why { get; } = why;

    /// <summary>What a failure says to the person: a refusal's, a launch's or another failure's kept words
    /// (<see cref="IWordedFailure"/>), in whatever language they are said, a common failure of .NET's in Passenger's words
    /// (<see cref="SystemFailures"/>), else its message as written.</summary>
    public static Words Of(Exception failure) => failure switch
    {
        IWordedFailure worded => worded.Why,
        LaunchException launch => launch.Why,
        _ => SystemFailures.Of(failure),
    };
}
