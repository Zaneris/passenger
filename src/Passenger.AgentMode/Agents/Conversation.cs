using System.Text;
using Passenger.Acp;

namespace Passenger.AgentMode.Agents;

/// <summary>Who said a message of a conversation.</summary>
public enum Speaker
{
    Person,
    Orchestrator,
}

/// <summary>One message of a conversation: who said it and its words, an answer's growing as they come, with the tools it
/// used meanwhile (a file read, a search), each by its title.</summary>
public sealed record Said(Speaker Who, string Text)
{
    public IReadOnlyList<string> Tools { get; init; } = [];
}

/// <summary>The person's conversation with the orchestrator over ACP: each message they send, then its answer as its words
/// and its tools come, one turn at a time; the first message sent as <paramref name="frame"/> makes it (its brief and the
/// person's words), each one shown as the person wrote it. It only talks: what it proposes changes nothing until the
/// person takes it.</summary>
public sealed class Conversation(AcpSession session, Func<string, string>? frame = null)
{
    private readonly List<Said> messages = [];
    private bool framed;

    /// <summary>The messages so far, in order.</summary>
    public IReadOnlyList<Said> Messages
    {
        get
        {
            lock (messages)
            {
                return [.. messages];
            }
        }
    }

    /// <summary>Whether a turn is under way, the orchestrator still answering.</summary>
    public bool Answering { get; private set; }

    /// <summary>A message was added, or an answer's words grew.</summary>
    public event EventHandler? Changed;

    /// <summary>Sends the person's words and takes the answer as it comes; refused (false) while a turn is under way or
    /// for words that are only white space.</summary>
    public async Task<bool> SendAsync(string words)
    {
        if (Answering || words.Trim().Length == 0)
        {
            return false;
        }
        Answering = true;
        int answer;
        lock (messages)
        {
            messages.Add(new Said(Speaker.Person, words.Trim()));
            messages.Add(new Said(Speaker.Orchestrator, ""));
            answer = messages.Count - 1;
        }
        Changed?.Invoke(this, EventArgs.Empty);
        StringBuilder text = new();
        List<string> tools = [];
        void Heard(TextChunk chunk)
        {
            lock (messages)
            {
                text.Append(chunk.Text);
                messages[answer] = new Said(Speaker.Orchestrator, text.ToString()) { Tools = [.. tools] };
            }
            Changed?.Invoke(this, EventArgs.Empty);
        }
        void Used(ToolCall call)
        {
            lock (messages)
            {
                if (call.Status == "failed" || call.Title.Length == 0 || tools.Contains(call.Title))
                {
                    return;
                }
                tools.Add(call.Title);
                messages[answer] = messages[answer] with { Tools = [.. tools] };
            }
            Changed?.Invoke(this, EventArgs.Empty);
        }
        session.TextReceived += Heard;
        session.ToolCallChanged += Used;
        string sent = words.Trim();
        if (!framed && frame is not null)
        {
            framed = true;
            sent = frame(sent);
        }
        try
        {
            await session.PromptAsync(sent);
        }
        finally
        {
            session.TextReceived -= Heard;
            session.ToolCallChanged -= Used;
            Answering = false;
            Changed?.Invoke(this, EventArgs.Empty);
        }
        return true;
    }
}
