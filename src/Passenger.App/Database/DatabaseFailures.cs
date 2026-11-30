using Passenger.Core;

namespace Passenger.App.Database;

/// <summary>A database client's failure, said as an <see cref="IOException"/> as a relational driver's is, its words kept
/// (<see cref="IWordedFailure"/>): DB Deck says them in the person's language, an agent's answer and the log in English.</summary>
public sealed class DatabaseClientException(Words why, Exception? inner = null) : IOException(why.English, inner), IWordedFailure
{
    public Words Why { get; } = why;
}

/// <summary>Text refused as written (a console's statement, command or value, a sign-in's answer), its words kept
/// (<see cref="IWordedFailure"/>).</summary>
public sealed class StatementRefusedException(Words why, Exception? inner = null) : FormatException(why.English, inner), IWordedFailure
{
    public Words Why { get; } = why;
}
