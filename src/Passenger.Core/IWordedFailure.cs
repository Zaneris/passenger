namespace Passenger.Core;

/// <summary>A failure that keeps its words (<see cref="Why"/>) where its message is their English, so the window says it in
/// the person's language and an agent's answer and a log in English, whatever project threw it.</summary>
public interface IWordedFailure
{
    /// <summary>Why it failed, said in each reader's language.</summary>
    Words Why { get; }
}
