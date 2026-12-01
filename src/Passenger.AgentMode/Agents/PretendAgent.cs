using System.Globalization;
using System.IO.Pipelines;
using System.Text.Json.Nodes;
using Passenger.Acp;

namespace Passenger.AgentMode.Agents;

/// <summary>An agent in memory that speaks real ACP to a real <see cref="AcpSession"/>, so agent mode's flow runs whole
/// with no process, no account and no cost: it plans an issue in a few made-up lines, builds by changing no file, and
/// fails an issue's first test run, passing the next. It knows only <see cref="IssueRun"/>'s prompts.</summary>
public sealed class PretendAgent : IAsyncDisposable
{
    private const string SessionId = "pretend";
    private readonly Pipe toClient = new();
    private readonly Pipe toAgent = new();
    private readonly JsonRpcConnection own;
    private readonly Dictionary<int, int> testRuns = [];
    private readonly int streamed;
    private int calls;

    /// <summary>A pretend agent that first streams <paramref name="streamed"/> steps at each prompt, each a tool call told
    /// three times (begun, its output, ended), as a busy real one does, to hold agent mode to drawing them in few redraws.</summary>
    public PretendAgent(int streamed = 0)
    {
        this.streamed = streamed;
        own = new JsonRpcConnection(toAgent.Reader.AsStream(), toClient.Writer.AsStream()) { RequestHandler = AnswerAsync };
        own.Start();
        Session = AcpSession.Over(toClient.Reader.AsStream(), toAgent.Writer.AsStream());
    }

    /// <summary>The session that talks to it, as to any agent.</summary>
    public AcpSession Session { get; }

    /// <summary>What it answers a prompt, by the prompt's first line ("Plan issue #15: Fix rounding").</summary>
    public string Answer(string prompt)
    {
        string first = prompt.Split('\n')[0].Trim();
        int hash = first.IndexOf('#', StringComparison.Ordinal);
        int colon = first.IndexOf(':', StringComparison.Ordinal);
        int id = hash >= 0 && colon > hash && int.TryParse(first.AsSpan(hash + 1, colon - hash - 1), NumberStyles.None, CultureInfo.InvariantCulture, out int n) ? n : 0;
        string title = colon >= 0 ? first[(colon + 1)..].Trim() : "";
        if (first.StartsWith("You are the orchestrator. Review", StringComparison.Ordinal))
        {
            return $"It does what the issue asks and stays within it (pretend: nothing was read).\n{OrchestratorReview.Approve}\n";
        }
        if (first.StartsWith("Plan issue #", StringComparison.Ordinal))
        {
            return $"# {title}\n\nA pretend plan for #{id}, made without reading any code.\n\n1. Read what the issue asks.\n2. Make the change.\n3. Test it.\n";
        }
        if (first.StartsWith("Build issue #", StringComparison.Ordinal))
        {
            return $"Built #{id} (pretend: no file was changed).\n";
        }
        if (first.StartsWith("Test issue #", StringComparison.Ordinal))
        {
            int runs;
            lock (testRuns)
            {
                runs = testRuns[id] = testRuns.GetValueOrDefault(id) + 1;
            }
            return runs == 1
                ? $"1 test failed (pretend: an issue's first test run always fails).\n{TestCounts.CountsLabel} 11 passed, 1 failed\n{TestCounts.FailedLabel} PretendTests.FirstRun\n{IssueRun.TestsFailed}\n"
                : $"All tests passed (pretend).\n{TestCounts.CountsLabel} 12 passed, 0 failed\n\n{ChangeReport.WorthALookLabel}:\n- A stand-in wrote this change: nothing ran for real.\n\n{IssueRun.TestsPassed}\n";
        }
        return Proposed(first);
    }

    /// <summary>A stand-in orchestrator's answer: three issues made from the person's first words, the second and third
    /// after the first, as a real one proposes them (<see cref="Proposal"/>).</summary>
    private static string Proposed(string asked)
    {
        string about = asked.TrimEnd('.', '!', '?');
        about = about.Length > 48 ? about[..48].TrimEnd() + "…" : about;
        return "I'm a stand-in orchestrator: I don't read the code yet, so this split is only a shape to try the flow with.\n\n"
            + Proposal.Heading + "\n"
            + $"1. Find where it happens: {about}\n"
            + "2. Make the change (after 1)\n"
            + "3. Test it end to end (after 1)\n";
    }

    /// <summary>One tool call, told begun, then with its output, then ended.</summary>
    private async Task StreamStepAsync()
    {
        string id = $"pretend-{++calls}";
        JsonObject[] told =
        [
            new() { ["sessionUpdate"] = "tool_call", ["toolCallId"] = id, ["title"] = $"Read step {calls}", ["kind"] = "read", ["status"] = "pending" },
            new()
            {
                ["sessionUpdate"] = "tool_call_update", ["toolCallId"] = id, ["status"] = "in_progress",
                ["content"] = new JsonArray(new JsonObject { ["type"] = "content", ["content"] = new JsonObject { ["type"] = "text", ["text"] = $"output of step {calls}" } }),
            },
            new() { ["sessionUpdate"] = "tool_call_update", ["toolCallId"] = id, ["status"] = "completed" },
        ];
        foreach (JsonObject update in told)
        {
            await own.NotifyAsync("session/update", new JsonObject { ["sessionId"] = SessionId, ["update"] = update });
        }
    }

    public async ValueTask DisposeAsync()
    {
        await Session.DisposeAsync();
        await own.DisposeAsync();
    }

    private async Task<JsonNode?> AnswerAsync(string method, JsonNode? parameters)
    {
        switch (method)
        {
            case "initialize":
                return new JsonObject
                {
                    ["protocolVersion"] = 1,
                    ["agentInfo"] = new JsonObject { ["name"] = "passenger-pretend-agent", ["title"] = "Pretend agent", ["version"] = "1" },
                    ["authMethods"] = new JsonArray(),
                };
            case "session/new":
                return new JsonObject { ["sessionId"] = SessionId };
            case "session/prompt":
                string asked = parameters?["prompt"]?[0]?["text"] is JsonValue text && text.TryGetValue(out string? words) ? words : "";
                for (int step = 0; step < streamed; step++)
                {
                    await StreamStepAsync();
                }
                await own.NotifyAsync("session/update", new JsonObject
                {
                    ["sessionId"] = SessionId,
                    ["update"] = new JsonObject
                    {
                        ["sessionUpdate"] = "agent_message_chunk",
                        ["content"] = new JsonObject { ["type"] = "text", ["text"] = Answer(asked) },
                    },
                });
                return new JsonObject { ["stopReason"] = "end_turn" };
            default:
                throw new AcpError(AcpError.MethodNotFound, $"The pretend agent has no {method}");
        }
    }
}
