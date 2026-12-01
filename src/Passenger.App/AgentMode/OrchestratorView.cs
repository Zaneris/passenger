using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.LogicalTree;
using Avalonia.Media;
using Passenger.Acp;
using Passenger.AgentMode.Agents;
using Passenger.AgentMode.Issues;
using Passenger.App.Editors;

namespace Passenger.App.AgentMode;

/// <summary>The orchestrator's thread, the workspace's middle pane while its row is chosen: the person's words on the
/// chosen ground, its answers read as Markdown as they come, and each proposal of issues as a checklist with Add, which alone
/// puts the ticked ones in the backlog. Enter sends, Shift+Enter breaks the line. It only talks and proposes.</summary>
public sealed class OrchestratorView : DockPanel
{
    /// <summary>What the thread says before its first message.</summary>
    public const string Hint = "Talk with the orchestrator about the project. It files, sorts and hands out issues, reviews what its agents bring back, and lands it as the level lets it; what it did shows here.";

    /// <summary>How many of its latest actions show before the first message.</summary>
    private const int EarlierShown = 8;

    private readonly Action<Uri> browse;
    private readonly Func<Task<Conversation>> start;
    private readonly StackPanel messages = new() { Spacing = Gaps.Group, Margin = new Thickness(Gaps.Page, Gaps.Group) };
    private readonly ScrollViewer scroller;
    private readonly HashSet<int> added = [];
    private readonly object showing = new();
    private Conversation? conversation;
    private bool showPending;
    private Asked? asked;
    private string? pending;
    private readonly HashSet<int> unfolded = [];
    private IssueBoard? board;
    private readonly List<string> sentAt = [];

    /// <summary>The orchestrator's questions waiting for the person: what they picked or wrote so far for each, and the
    /// answer the orchestrator waits on.</summary>
    private sealed record Asked(QuestionsRequest Request, Dictionary<string, string> Picked, Dictionary<string, string> Own, TaskCompletionSource<QuestionsAnswer?> Answer);

    public OrchestratorView(Action<Uri> browse, Func<Task<Conversation>> start)
    {
        this.browse = browse;
        this.start = start;
        Input.PlaceholderText = "Talk about the project: file, sort or move issues, ask how it's going…";
        Input.AcceptsReturn = true;
        Input.TextWrapping = TextWrapping.Wrap;
        Input.MaxHeight = ListRow.Height * 6;
        Input.AddHandler(KeyDownEvent, (_, e) =>
        {
            if (e.Key == Key.Enter && e.KeyModifiers == KeyModifiers.None)
            {
                e.Handled = true;
                Send();
            }
        }, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        SendButton.Classes.Add(StyleClasses.Primary);
        SendButton.Click += (_, _) => Send();
        SendButton.VerticalAlignment = VerticalAlignment.Center;
        Input.Classes.Add(StyleClasses.Bare);
        Input.MinHeight = ListRow.Height * 2;
        TextBlock bothOff = MutedText.Caption("Both off: it plans, builds, reviews and lands on its own");
        bothOff.VerticalAlignment = VerticalAlignment.Center;
        bothOff.Margin = new Thickness(Gaps.Wide, 0);
        DockPanel.SetDock(SendButton, Dock.Right);
        DockPanel.SetDock(Switches, Dock.Left);
        DockPanel foot = new() { Children = { Switches, SendButton, bothOff } };
        Border box = new() { Classes = { StyleClasses.Card }, MaxWidth = Breadth, Child = new StackPanel { Spacing = Gaps.Normal, Children = { Input, foot } } };
        Border ask = new() { Margin = new Thickness(Gaps.Page, 0, Gaps.Page, Gaps.Group), Child = box };
        DockPanel.SetDock(ask, Dock.Bottom);
        messages.MaxWidth = Breadth;
        scroller = new ScrollViewer { HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Content = messages };
        messages.Children.Add(MutedText.Wrapped(Hint));
        Children.Add(ask);
        Children.Add(scroller);
    }

    /// <summary>The widest the conversation and its box run.</summary>
    public const double Breadth = 820;

    /// <summary>How wide the conversation stands beside Progress.</summary>
    public const double Beside = 400;

    public TextBox Input { get; } = new() { Name = "OrchestratorInput" };

    /// <summary>Ask me before building, ask me before landing: the project's level, in the box.</summary>
    public ApprovalSwitches Switches { get; } = new();

    /// <summary>Revert asked on a landing it did.</summary>
    public event EventHandler<int>? RevertRequested;

    public Button SendButton { get; } = new() { Content = "Send" };

    /// <summary>The conversation, once begun.</summary>
    public Conversation? Conversation => conversation;

    /// <summary>The messages, a line each, the speaker first.</summary>
    public string Text => string.Join('\n', (conversation?.Messages ?? []).Select(m => $"{(m.Who == Speaker.Person ? "You" : "Orchestrator")}: {m.Text.Trim()}"));

    /// <summary>The ticked issues of a proposal the person added, with the milestone it names.</summary>
    public event EventHandler<(Proposal Proposal, bool Start)>? ProposalAdded;

    /// <summary>The Add buttons of the proposals shown, the latest last.</summary>
    public IReadOnlyList<Button> AddButtons => [.. messages.GetLogicalDescendants().OfType<Button>().Where(b => b.Name == "AddProposal")];

    /// <summary>Whether the orchestrator's questions wait for the person's answers.</summary>
    public bool Asks => asked is not null;

    /// <summary>The orchestrator's questions, shown as a card at the thread's foot, each with its choices and a box for the
    /// person's own words; answered by Answer, or null where it stops asking first.</summary>
    public async Task<QuestionsAnswer?> AskAsync(QuestionsRequest request, CancellationToken stop)
    {
        UiThread.Check();
        asked?.Answer.TrySetResult(null);
        Asked now = new(request, new Dictionary<string, string>(StringComparer.Ordinal), new Dictionary<string, string>(StringComparer.Ordinal),
            new TaskCompletionSource<QuestionsAnswer?>(TaskCreationOptions.RunContinuationsAsynchronously));
        asked = now;
        ShowMessages();
        await using CancellationTokenRegistration stopped = stop.Register(() => now.Answer.TrySetResult(null));
        QuestionsAnswer? answer = await now.Answer.Task;
        UiThread.Post(() =>
        {
            if (asked == now)
            {
                asked = null;
                ShowMessages();
            }
        });
        return answer;
    }

    /// <summary>The waiting questions as a card: a question a block, its choices as pills (the picked one primary) and its
    /// own-words box, then Answer, enabled once every question has an answer.</summary>
    private Border QuestionsCard(Asked now)
    {
        StackPanel card = new() { Spacing = Gaps.Normal };
        TextBlock waits = new() { Classes = { StyleClasses.Strong }, Text = now.Request.Questions.Count == 1 ? "A question for you" : $"{now.Request.Questions.Count} questions for you" };
        waits.Bind(TextBlock.ForegroundProperty, waits.GetResourceObservable(TokenKeys.Warning));
        card.Children.Add(waits);
        if (now.Request.Message.Trim() is { Length: > 0 } message && now.Request.Questions.All(q => q.Text != message))
        {
            card.Children.Add(MutedText.CaptionWrapped(message));
        }
        Button answer = new() { Name = "AnswerOrchestrator", Classes = { StyleClasses.Primary }, Content = "Answer", HorizontalAlignment = HorizontalAlignment.Left };
        void Ready() => answer.IsEnabled = now.Request.Questions.All(q => now.Picked.ContainsKey(q.Id) || now.Own.GetValueOrDefault(q.Id, "").Trim().Length > 0);
        foreach (AgentQuestion question in now.Request.Questions)
        {
            card.Children.Add(new TextBlock { Text = question.Text, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, Gaps.Small, 0, 0) });
            WrapPanel choices = new() { ItemSpacing = Gaps.Normal, LineSpacing = Gaps.Normal };
            foreach (QuestionChoice choice in question.Choices)
            {
                Button pill = new() { Classes = { StyleClasses.Pill }, Content = choice.Label };
                pill.Classes.Set(StyleClasses.Primary, now.Picked.GetValueOrDefault(question.Id) == choice.Label);
                ToolTip.SetTip(pill, choice.Description);
                pill.Click += (_, _) =>
                {
                    now.Picked[question.Id] = choice.Label;
                    foreach (Button other in choices.Children.OfType<Button>())
                    {
                        other.Classes.Set(StyleClasses.Primary, other == pill);
                    }
                    Ready();
                };
                choices.Children.Add(pill);
            }
            if (choices.Children.Count > 0)
            {
                card.Children.Add(choices);
            }
            if (question.OwnWordsId is not null || question.Choices.Count == 0)
            {
                TextBox own = new() { PlaceholderText = question.Choices.Count == 0 ? "Your answer…" : "Or say it your way…", Text = now.Own.GetValueOrDefault(question.Id, "") };
                own.TextChanged += (_, _) =>
                {
                    now.Own[question.Id] = own.Text ?? "";
                    Ready();
                };
                card.Children.Add(own);
            }
        }
        answer.Click += (_, _) =>
        {
            Dictionary<string, IReadOnlyList<string>> picked = new(StringComparer.Ordinal);
            Dictionary<string, string> words = new(StringComparer.Ordinal);
            foreach (AgentQuestion question in now.Request.Questions)
            {
                if (now.Picked.TryGetValue(question.Id, out string? label))
                {
                    picked[question.Id] = [label];
                }
                if (now.Own.GetValueOrDefault(question.Id, "").Trim() is { Length: > 0 } own)
                {
                    words[question.OwnWordsId ?? question.Id] = own;
                }
            }
            now.Answer.TrySetResult(new QuestionsAnswer(picked, words));
        };
        Ready();
        card.Children.Add(answer);
        return new Border { Classes = { StyleClasses.Card, StyleClasses.Waits }, Child = card };
    }

    /// <summary>An issue named in what the orchestrator did, clicked.</summary>
    public event EventHandler<int>? IssueRequested;

    /// <summary>Takes the board as read, so what the orchestrator did shows between the messages.</summary>
    public void ShowBoard(IssueBoard read)
    {
        board = read;
        // The conversation shows the issues' History alone of the board: only a line added or a state moved draws it again.
        string key = string.Join(';', read.Issues.Select(i => $"{i.Value.Id}:{i.Value.State}:{IssueFile.HistoryOf(i.Value).Count}"));
        if (key == boardKey)
        {
            return;
        }
        boardKey = key;
        ShowMessages();
    }

    private string? boardKey;

    /// <summary>How many lines a message of the person's shows until opened whole.</summary>
    public const int SaidLines = 6;

    private readonly HashSet<int> saidOpen = [];

    /// <summary>Whether the orchestrator works on what the person said: starting, thinking or answering.</summary>
    public bool Answering => pending is not null || conversation is { Answering: true };

    /// <summary>The messages drawn again: what the orchestrator does may have moved.</summary>
    public event EventHandler? MessagesShown;

    /// <summary>What was done on the issues from <paramref name="from"/> until <paramref name="to"/> (null: until now), oldest
    /// first, from every issue's History: each line its moment, its issue and what was done.</summary>
    private List<(string When, int Issue, string What)> Done(string from, string? to)
    {
        List<(string When, int Issue, string What)> done = [];
        foreach (Issue issue in (board?.Issues ?? []).Select(i => i.Value))
        {
            foreach (string line in IssueFile.HistoryOf(issue))
            {
                int dot = line.IndexOf(" · ", StringComparison.Ordinal);
                string when = dot > 0 ? line[..dot] : "";
                if (when.Length > 0 && string.CompareOrdinal(when, from) >= 0 && (to is null || string.CompareOrdinal(when, to) < 0))
                {
                    done.Add((when, issue.Id, line[(dot + 3)..]));
                }
            }
        }
        return [.. done.OrderBy(d => d.When, StringComparer.Ordinal).ThenBy(d => d.Issue)];
    }

    /// <summary>What was done over a stretch, as one card: its heading and times, the last thing done, and the rest folded
    /// under "N more updates"; what needs the person (Answer) always shown.</summary>
    private Border Digest(string heading, IReadOnlyList<(string When, int Issue, string What)> done, int stretch)
    {
        bool open = digestsOpen.Contains(stretch);
        string from = done[0].When.Length >= 16 ? done[0].When[11..16] : done[0].When;
        string to = done[^1].When.Length >= 16 ? done[^1].When[11..16] : done[^1].When;
        TextBlock title = ListRow.Heading();
        title.Text = from == to ? $"{heading} · {from}" : $"{heading} · {from}–{to}";
        StackPanel card = new() { Spacing = Gaps.Small, Children = { title } };
        List<(string When, int Issue, string What)> shown = open ? [.. done]
            : [.. done.Where(d => d.What.Contains("stopped", StringComparison.Ordinal)).Concat([done[^1]]).Distinct()];
        foreach ((string When, int Issue, string What) did in shown)
        {
            card.Children.Add(DidLine(did));
        }
        if (done.Count > shown.Count || open)
        {
            Button fold = new() { Classes = { StyleClasses.Link }, Content = open ? "▾ Show less" : $"▸ {Passenger.Core.Plural.Of(done.Count - shown.Count, "more update")}" };
            fold.Click += (_, _) =>
            {
                if (!digestsOpen.Remove(stretch))
                {
                    digestsOpen.Add(stretch);
                }
                ShowMessages();
            };
            card.Children.Add(fold);
        }
        return new Border { Classes = { StyleClasses.Card }, Child = card };
    }

    private readonly HashSet<int> digestsOpen = [];

    /// <summary>A line of what was done, its issue a link to its page.</summary>
    private Control DidLine((string When, int Issue, string What) did)
    {
        Border dot = new() { Classes = { StyleClasses.Stage }, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, Gaps.Normal, 0) };
        dot.Classes.Set(StyleClasses.Done, did.What.StartsWith("Landed", StringComparison.Ordinal));
        dot.Classes.Set(StyleClasses.Waits, did.What.Contains("stopped", StringComparison.Ordinal));
        dot.Classes.Set(StyleClasses.Now, !dot.Classes.Contains(StyleClasses.Done) && !dot.Classes.Contains(StyleClasses.Waits));
        TextBlock time = MutedText.Caption(did.When.Length >= 16 ? did.When[11..16] : did.When);
        time.VerticalAlignment = VerticalAlignment.Center;
        Button issue = new() { Classes = { StyleClasses.Link }, Content = $"#{did.Issue}", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, Gaps.Normal, 0) };
        int id = did.Issue;
        issue.Click += (_, _) => IssueRequested?.Invoke(this, id);
        string line = Plainly.Line(did.What);
        TextBlock what = new() { Text = line, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };
        if (line != Plainly.Unmarked(did.What))
        {
            ToolTip.SetTip(what, Plainly.Unmarked(did.What));
        }
        StackPanel ends = new() { Orientation = Orientation.Horizontal, Spacing = Gaps.Normal, VerticalAlignment = VerticalAlignment.Center };
        bool stopped = did.What.Contains("stopped", StringComparison.Ordinal);
        bool landed = did.What.StartsWith("Landed", StringComparison.Ordinal);
        if (stopped && board?.IssueOf(id)?.Value is { } stuck && Dispatch.Needs(stuck))
        {
            Button answer = new() { Classes = { StyleClasses.Primary }, Content = "Answer" };
            answer.Click += (_, _) => IssueRequested?.Invoke(this, id);
            ends.Children.Add(answer);
        }
        else if (landed && board?.IssueOf(id)?.Value is { State: IssueState.Landed })
        {
            Button revert = new() { Classes = { StyleClasses.Link }, Content = "Revert…" };
            revert.Click += (_, _) => RevertRequested?.Invoke(this, id);
            ends.Children.Add(revert);
        }
        ends.Children.Add(time);
        DockPanel.SetDock(dot, Dock.Left);
        DockPanel.SetDock(issue, Dock.Left);
        DockPanel.SetDock(ends, Dock.Right);
        return new DockPanel { Children = { dot, issue, ends, what } };
    }

    /// <summary>Follows a conversation already under way (one the folder kept while Agent mode was left).</summary>
    public void Attach(Conversation kept)
    {
        if (conversation is null)
        {
            conversation = kept;
            conversation.Changed += Heard;
            ShowMessages();
        }
    }

    /// <summary>Sends words as the person's, as the start page hands them over.</summary>
    public void Ask(string words)
    {
        Input.Text = words;
        Send();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        if (conversation is not null)
        {
            conversation.Changed -= Heard;
        }
    }

    private void Heard(object? sender, EventArgs e)
    {
        lock (showing)
        {
            if (showPending)
            {
                return;
            }
            showPending = true;
        }
        UiThread.Post(() =>
        {
            lock (showing)
            {
                showPending = false;
            }
            ShowMessages();
        });
    }

    private void Send()
    {
        string words = Input.Text ?? "";
        if (words.Trim().Length == 0 || conversation is { Answering: true })
        {
            return;
        }
        Input.Text = "";
        sentAt.Add(Moments.Now());
        pending = words;
        ShowMessages();
        IdeErrors.Observe(SendAsync(words));
    }

    private async Task SendAsync(string words)
    {
        if (conversation is null)
        {
            conversation = await start();
            conversation.Changed += Heard;
        }
        await conversation.SendAsync(words);
        ShowMessages();
    }

    /// <summary>What the person said, a long message shortened to <see cref="SaidLines"/> lines with Show All under it.</summary>
    private Control PersonSaid(string text, int at)
    {
        SelectableTextBlock words = new() { Text = text, TextWrapping = TextWrapping.Wrap };
        bool longer = text.Split('\n').Length > SaidLines || text.Length > SaidLines * 70;
        if (!longer)
        {
            return words;
        }
        bool open = saidOpen.Contains(at);
        if (!open)
        {
            words.MaxLines = SaidLines;
            words.TextTrimming = TextTrimming.CharacterEllipsis;
        }
        Button more = new() { Classes = { StyleClasses.Link }, Content = open ? "Show less" : "Show all", HorizontalAlignment = HorizontalAlignment.Right };
        more.Click += (_, _) =>
        {
            if (!saidOpen.Remove(at))
            {
                saidOpen.Add(at);
            }
            ShowMessages();
        };
        return new StackPanel { Spacing = Gaps.Small, Children = { words, more } };
    }

    private void ShowMessages()
    {
        UiThread.Check();
        messages.Children.Clear();
        IReadOnlyList<Said> said = conversation?.Messages ?? [];
        // Before the first message, what it did lately; after each answer, what it did until the next message.
        List<(string When, int Issue, string What)> earlier = Done("", sentAt.FirstOrDefault());
        if (earlier.Count > 0)
        {
            messages.Children.Add(Digest(said.Count == 0 ? "What happened lately" : "Earlier", [.. earlier.TakeLast(EarlierShown)], -1));
        }
        int sent = 0;
        for (int i = 0; i < said.Count; i++)
        {
            if (said[i].Who == Speaker.Person)
            {
                sent++;
                messages.Children.Add(new Border
                {
                    Classes = { StyleClasses.Said },
                    HorizontalAlignment = HorizontalAlignment.Right,
                    Child = PersonSaid(said[i].Text, i),
                });
                continue;
            }
            StackPanel answer = new() { Spacing = Gaps.Normal };
            if (said[i].Tools.Count > 0)
            {
                // What it ran is folded to one line: the person follows its words, the steps a click away.
                int at = i;
                bool open = unfolded.Contains(at);
                Button fold = new() { Classes = { StyleClasses.Link }, Content = $"{(open ? "▾" : "▸")} Looked at the code · {Passenger.Core.Plural.Of(said[i].Tools.Count, "step")}" };
                fold.Click += (_, _) =>
                {
                    if (!unfolded.Remove(at))
                    {
                        unfolded.Add(at);
                    }
                    ShowMessages();
                };
                answer.Children.Add(fold);
                if (open)
                {
                    foreach (string tool in said[i].Tools)
                    {
                        answer.Children.Add(MutedText.CaptionWrapped("· " + tool));
                    }
                }
            }
            if (asked is null && (said[i].Text.Length == 0 || (i == said.Count - 1 && conversation is { Answering: true })))
            {
                answer.Children.Add(MutedText.Caption(said[i].Tools.Count == 0 ? "Thinking…" : "Working…"));
                answer.Children.Add(new ProgressBar { IsIndeterminate = true });
            }
            if (said[i].Text.Length > 0)
            {
                string text = said[i].Text;
                int proposed = text.IndexOf(Proposal.Heading, StringComparison.Ordinal);
                Markdown.Render([.. Markdown.Parse(proposed >= 0 ? text[..proposed] : text)], answer, browse);
                if (Proposal.Of(text) is { } proposal)
                {
                    answer.Children.Add(ProposalCard(i, proposal));
                }
            }
            messages.Children.Add(answer);
        }
        if (pending is { } waiting && !said.Any(m => m.Who == Speaker.Person && m.Text.Trim() == waiting.Trim()))
        {
            messages.Children.Add(new Border { Classes = { StyleClasses.Said }, HorizontalAlignment = HorizontalAlignment.Right, Child = new TextBlock { Text = waiting, TextWrapping = TextWrapping.Wrap } });
            messages.Children.Add(MutedText.Caption(conversation is null ? "Starting the orchestrator…" : "Thinking…"));
            messages.Children.Add(new ProgressBar { IsIndeterminate = true });
        }
        else
        {
            pending = null;
        }
        if (messages.Children.Count == 0)
        {
            messages.Children.Add(MutedText.Wrapped(Hint));
        }
        if (sent > 0 && sent <= sentAt.Count)
        {
            List<(string When, int Issue, string What)> since = Done(sentAt[sent - 1], sent < sentAt.Count ? sentAt[sent] : null);
            if (since.Count > 0)
            {
                messages.Children.Add(Digest(sent < sentAt.Count ? "Meanwhile" : "Since you wrote", since, sent));
            }
        }
        if (asked is { } now)
        {
            messages.Children.Add(QuestionsCard(now));
        }
        scroller.ScrollToEnd();
        MessagesShown?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>A proposal as a checklist, every issue ticked at first, and Add for the ticked ones; once added, said so.</summary>
    private Border ProposalCard(int message, Proposal proposal)
    {
        StackPanel list = new() { Spacing = Gaps.Small };
        list.Children.Add(new TextBlock { Classes = { StyleClasses.Strong }, Text = proposal.Milestone is { } m ? $"Proposed issues for milestone {m}" : "Proposed issues" });
        List<CheckBox> ticks = [];
        for (int i = 0; i < proposal.Issues.Count; i++)
        {
            ProposedIssue issue = proposal.Issues[i];
            CheckBox tick = new()
            {
                IsChecked = true,
                IsEnabled = !added.Contains(message),
                Content = issue.After.Count == 0 ? $"{i + 1}. {issue.Title}" : $"{i + 1}. {issue.Title} (after {string.Join(", ", issue.After)})",
            };
            ticks.Add(tick);
            list.Children.Add(tick);
            if (issue.WhatItsFor is { Length: > 0 } purpose)
            {
                TextBlock said = MutedText.CaptionWrapped(Plainly.Unmarked(issue.DoneWhen is { Length: > 0 } done ? $"{purpose} Done when: {done}" : purpose));
                said.Margin = new Thickness(Gaps.Screen, 0, 0, Gaps.Tight);
                list.Children.Add(said);
            }
        }
        if (added.Contains(message))
        {
            list.Children.Add(MutedText.Caption("Added"));
        }
        else
        {
            Button add = new() { Name = "AddProposal", Classes = { StyleClasses.Primary }, Content = $"Add {proposal.Issues.Count} and start" };
            Button backlog = new() { Name = "AddProposalToBacklog", Content = "Add to the backlog only" };
            foreach (CheckBox tick in ticks)
            {
                tick.IsCheckedChanged += (_, _) =>
                {
                    int count = ticks.Count(t => t.IsChecked == true);
                    add.Content = $"Add {count} and start";
                    add.IsEnabled = count > 0;
                    backlog.IsEnabled = count > 0;
                };
            }
            void Added(bool start)
            {
                List<ProposedIssue> kept = [];
                List<int> places = [];
                for (int i = 0; i < ticks.Count; i++)
                {
                    if (ticks[i].IsChecked == true)
                    {
                        places.Add(i + 1);
                    }
                }
                foreach (int place in places)
                {
                    ProposedIssue issue = proposal.Issues[place - 1];
                    kept.Add(issue with { After = [.. issue.After.Where(places.Contains).Select(a => places.IndexOf(a) + 1)] });
                }
                added.Add(message);
                ProposalAdded?.Invoke(this, (proposal with { Issues = kept }, start));
                ShowMessages();
            }
            add.Click += (_, _) => Added(start: true);
            backlog.Click += (_, _) => Added(start: false);
            list.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Spacing = Gaps.Normal, Children = { add, backlog } });
        }
        return new Border { Classes = { StyleClasses.Card }, Child = list };
    }
}
