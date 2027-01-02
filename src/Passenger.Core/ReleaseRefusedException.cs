namespace Passenger.Core;

/// <summary>A release's list of files or patch is not taken, or what it made is not the release: why, for the log. The person
/// gets the whole download instead.</summary>
[VerbatimWords("for the log alone: the person is given the whole download instead")]
public sealed class ReleaseRefusedException(string why) : Exception(why)
{
    /// <summary>Whether it is the installed copy that isn't as it was released, which no patch will fit.</summary>
    public bool OfInstall { get; init; }
}
