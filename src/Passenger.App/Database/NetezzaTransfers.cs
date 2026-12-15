using System.Diagnostics;
using JustyBase.NetezzaDriver;
using Microsoft.Extensions.Logging;

namespace Passenger.App.Database;

/// <summary>Where every IBM Netezza connection is made, its server given no file on this machine: it is the log its driver
/// writes to. The driver logs the kind of each message of a server's answer before it reads the message; one of an external
/// table's transfer, which would have the driver make, fill or send a file the server names, ends the statement there, with
/// nothing opened. The answer's rest is left unread, so each later message on the connection is refused too, until it is
/// closed. <see cref="NetezzaConnections.Proven"/> is the driver's version this is known of.</summary>
public sealed class NetezzaTransfers : ILoggerFactory, ILogger
{
    /// <summary>The name the driver logs a message's kind by.</summary>
    private const string MessageKind = "ResponseCode";

    /// <summary>The kinds of an external table's transfer: a file to make (u) and fill (U), one to send (l), a transfer
    /// given up (x), and a load's log to write (e).</summary>
    private const string TransferKinds = "uUlxe";

    private bool hears;
    private bool refused;

    /// <summary>A connection still to be opened, then held to <see cref="Check"/>, by its string and the server's own name
    /// where a tunnel leads there (<see cref="NetezzaConnections.Of"/>).</summary>
    public NzConnection Connection(string whole, string? through) => new(NetezzaConnections.Of(whole, through), loggerFactory: this);

    /// <summary>Fails for a connection just opened whose driver logged no message of the answers it has read, as a transfer
    /// would then pass unheard.</summary>
    public void Check()
    {
        if (!hears)
        {
            throw new UnreachableException($"The IBM Netezza driver logs no {MessageKind} before it reads a message, so a file transfer could not be refused");
        }
    }

    /// <summary>Debug entries alone, where the driver logs each message.</summary>
    public bool IsEnabled(LogLevel logLevel) => logLevel == LogLevel.Debug;

    public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
    {
        if (state is not IReadOnlyList<KeyValuePair<string, object?>> entry)
        {
            return;
        }
        for (int i = 0; i < entry.Count; i++)
        {
            if (entry[i] is { Key: MessageKind, Value: int kind })
            {
                hears = true;
                refused |= TransferKinds.Contains((char)kind, StringComparison.Ordinal);
                if (refused)
                {
                    throw new ServerAskedFileException(DatabaseKind.Netezza);
                }
                return;
            }
        }
    }

    public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

    public ILogger CreateLogger(string categoryName) => this;

    public void AddProvider(ILoggerProvider provider)
    {
    }

    public void Dispose()
    {
    }
}
