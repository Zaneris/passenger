using System.Diagnostics;
using Passenger.Acp;
using Passenger.Core;

namespace Passenger.App.AgentMode;

/// <summary>An agent running for one step of an issue's work: its ACP session, and how it ends.</summary>
public sealed class AgentLink(AcpSession session, Func<ValueTask> end) : IAsyncDisposable
{
    public AcpSession Session { get; } = session;

    public ValueTask DisposeAsync() => end();
}

/// <summary>The agent the person talks to in Agent mode, which hands issues out, reviews and lands: any program speaking ACP
/// (Claude Code's adapter now; Pi, or a .NET port of it, later), so the screens never name one.</summary>
public interface IOrchestratorAgent
{
    /// <summary>Its name as the person reads it.</summary>
    string Name { get; }

    /// <summary>Why it cannot start here; null where it can.</summary>
    string? WhyNot();

    /// <summary>It started in <paramref name="folder"/>, its session not yet begun.</summary>
    Task<AgentLink> StartAsync(string folder);
}

/// <summary>Claude Code as the orchestrator, through the same adapter as the agents.</summary>
public sealed class ClaudeOrchestrator : IOrchestratorAgent
{
    public string Name => "Claude Code";

    public string? WhyNot() => ClaudeAgents.WhyNot();

    public Task<AgentLink> StartAsync(string folder) => ClaudeAgents.StartAsync(folder);

    /// <summary>The words of the adapter's log that say Claude refuses requests until its usage limit resets.</summary>
    public const string LimitReached = "rate limit status is rejected";
}

/// <summary>Claude Code as Agent mode's agents run it: its ACP adapter, as Zed and JetBrains run it with npx, started as a
/// child of the IDE's in the folder it works in, its own login Claude Code's, never Passenger's.</summary>
public static class ClaudeAgents
{
    /// <summary>The ACP adapter for Claude Code, at a version of its own, moved by hand once a newer one is tried.</summary>
    public const string Adapter = "@agentclientprotocol/claude-agent-acp@0.107.3";

    /// <summary>Why Claude Code's agents cannot start here; null where npx is there to start them.</summary>
    public static string? WhyNot() => Programs.Command("npx") is null
        ? "Claude Code agents need Node.js's npx on the PATH: install Node.js, or choose Stand-in agents"
        : null;

    /// <summary>The adapter started in <paramref name="folder"/>, its errors' lines kept for the log; what the start throws, this throws.</summary>
    public static async Task<AgentLink> StartAsync(string folder, Action<string>? heard = null)
    {
        string npx = Programs.Command("npx") ?? throw new InvalidOperationException(WhyNot());
        ProcessStartInfo start = ChildProcesses.Command(npx, ["-y", "--prefer-offline", Adapter], folder);
        start.RedirectStandardInput = true;
        start.RedirectStandardOutput = true;
        start.RedirectStandardError = true;
        Process process = await ChildProcesses.StartAsync(start);
        IdeErrors.Observe(ChildProcesses.Hear(process, errors: line =>
        {
            IdeErrors.Write($"Agent mode's agent: {line}");
            heard?.Invoke(line);
        }));
        AcpSession session = AcpSession.Over(ChildProcesses.OutputStream(process), ChildProcesses.Input(process).BaseStream);
        return new AgentLink(session, async () =>
        {
            // Ended first, so the session's read finds its stream closed rather than waiting on it.
            ChildProcesses.Kill(process);
            process.Dispose();
            await session.DisposeAsync();
        });
    }
}
