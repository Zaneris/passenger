using System.Diagnostics;
using System.Runtime.CompilerServices;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Passenger.App.AtSpi;
using Passenger.Core;
using Passenger.Editor;

namespace Passenger.App;

/// <summary>How a screen reader takes words it is told: after what it is saying (what was done, a stage, a question), or
/// at once, cutting it short (a failure, a refusal).</summary>
public enum Urgency
{
    Polite,
    Assertive,
}

/// <summary>Words a screen reader may read as a live region whose changes it is told of only by the window's
/// <see cref="Announcer"/>, never by the words changing: a key typed on Vim's command line or the file's path put in the
/// status bar's place is shown, not heard. Styled as the TextBlock it is.</summary>
public sealed class LiveText : TextBlock
{
    protected override Type StyleKeyOverride => typeof(TextBlock);

    protected override AutomationPeer OnCreateAutomationPeer() => new LiveTextPeer(this);

    private sealed class LiveTextPeer(LiveText owner) : ControlAutomationPeer(owner)
    {
        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Text;

        protected override string? GetNameCore() => ((LiveText)Owner).Text;
    }
}

/// <summary>The one place what a window tells the person reaches a screen reader (VoiceOver, Narrator, NVDA, Orca): what
/// the status bar says, a work's stages and what it came to (<see cref="Working.Tell"/>), a window opened without the
/// keys (a notification, an agent's question), a popup at the code (<see cref="CSharp.PopupPlacement.Tell"/>). Words told
/// within a moment are gathered and heard once each, the most
/// urgent way they were told, in the order told; a stage that changes only its numbers (a progress tick) is not heard.
/// It takes Words, never a string, so words written in the code for a reader alone, which no window shows, fail the build.
/// Each is heard through the window's one announcing region, a live region its words are put in, whose name change
/// Avalonia's bridges turn into the system's own: UI Automation's LiveRegionChanged on Windows, AXLiveRegionChanged with an
/// announcement on macOS; on Linux as the bus' announcement (<see cref="AccessibilityBus.Announce"/>). UI thread
/// only.</summary>
public sealed class Announcer
{
    /// <summary>How long words told are gathered, so the status bar's words and the same words told as a work's end are
    /// heard once.</summary>
    private static readonly TimeSpan Gathering = TimeSpan.FromMilliseconds(150);

    /// <summary>How long what changes by itself stands before it is told (<see cref="TellOnceStood"/>): a change soon after
    /// another is heard with it, and never over what the person is still hearing of it.</summary>
    private static readonly TimeSpan Standing = TimeSpan.FromSeconds(1);

    /// <summary>How long a reader takes a window in as the person comes to it, dropping what is told meanwhile: Narrator passed
    /// over words told 2.4 s after the window came in front and said those told after 5.3 s.</summary>
    private static readonly TimeSpan TakenIn = TimeSpan.FromSeconds(5);

    /// <summary>How long VoiceOver takes to say where the person is as a window opens, over which words told meanwhile are lost.</summary>
    private static readonly TimeSpan Opening = TimeSpan.FromSeconds(1);

    private static readonly ConditionalWeakTable<TopLevel, Announcer> windows = [];

    private readonly LiveText region = new()
    {
        Width = 1,
        Height = 1,
        Opacity = 0,
        IsHitTestVisible = false,
        HorizontalAlignment = HorizontalAlignment.Left,
        VerticalAlignment = VerticalAlignment.Bottom,
    };

    private readonly List<(Words Words, Urgency Urgency, object? About)> told = [];
    private readonly Debounce later;

    /// <summary>What changed by itself and has yet to stand, each with what asks its words once it has.</summary>
    private readonly List<(Func<Words?> Words, object About)> changed = [];
    private readonly Debounce stood;

    /// <summary>When the window last came in front, a timestamp of <see cref="Stopwatch.GetTimestamp"/>'s, until a key pressed in
    /// it says its reader has it.</summary>
    private long? came;

    /// <summary>The last stage heard with its numbers left out, which a tick of it is not heard against.</summary>
    private string? stageHeard;

    /// <summary>Puts the window's announcing region in <paramref name="root"/>, the window's top panel, where a reader that
    /// reached the window has reached it, taking no room there.</summary>
    public Announcer(TopLevel window, Panel root)
    {
        UiThread.Check();
        Live(region, Urgency.Polite);
        // What was told in one language is never heard in another: a change of language takes it away.
        ShownWords.Follow(region, Forget);
        if (root is DockPanel)
        {
            // Along the foot of a dialog's page, whose last child takes the room left.
            DockPanel.SetDock(region, Dock.Bottom);
            region.Margin = new Avalonia.Thickness(0, -region.Height, 0, 0);
            root.Children.Insert(0, region);
        }
        else
        {
            root.Children.Add(region);
        }
        windows.AddOrUpdate(window, this);
        later = new Debounce(Gathering, () =>
        {
            Hear();
            return Task.CompletedTask;
        }, unheld: "what a screen reader is told draws nothing");
        stood = new Debounce(Standing, () =>
        {
            if (window is Window at && !InFront(at))
            {
                // A reader passes over what a window not in front tells: told as the person comes to it, where it still stands.
                return Task.CompletedTask;
            }
            if (changed.Count > 0 && came is { } since && Stopwatch.GetElapsedTime(since) < TakenIn)
            {
                stood!.Restart();
                return Task.CompletedTask;
            }
            (Func<Words?> Words, object About)[] now = [.. changed];
            changed.Clear();
            // What went from its window meanwhile (a popup answered) is told no more.
            foreach ((Func<Words?> words, object about) in now.Where(each => each.About is not Avalonia.Visual shown || TopLevel.GetTopLevel(shown) is not null))
            {
                Tell(words(), Urgency.Polite, about);
            }
            return Task.CompletedTask;
        }, unheld: "what a screen reader is told draws nothing");
        if (window is Window coming)
        {
            coming.Activated += (_, _) =>
            {
                came = Stopwatch.GetTimestamp();
                if (changed.Count > 0)
                {
                    stood.Restart();
                }
            };
            coming.AddHandler(InputElement.KeyDownEvent, (_, _) => came = null, RoutingStrategies.Tunnel, handledEventsToo: true);
        }
    }

    /// <summary>The announcer of a window or of the window that owns it, through its owners; null where none has one. A dialog
    /// is given its own as it first tells something, since a reader passes over what a window behind the one with the keys
    /// tells.</summary>
    public static Announcer? Of(TopLevel? window)
    {
        for (TopLevel? at = window; at is not null; at = (at as Window)?.Owner as TopLevel)
        {
            if (windows.TryGetValue(at, out Announcer? announcer))
            {
                return announcer;
            }
            if (at is IdeWindow { IsVisible: true, Content: DockPanel page })
            {
                return new Announcer(at, page);
            }
        }
        return null;
    }

    /// <summary>Whether the person is in a window, or in one of its own that tells through its announcer.</summary>
    private static bool InFront(Window window) => window.IsActive || window.OwnedWindows.Any(owned => !windows.TryGetValue(owned, out _) && InFront(owned));

    /// <summary>Marks words a screen reader may take as a live region, read the way <paramref name="urgency"/> says.</summary>
    public static void Live(Avalonia.StyledElement words, Urgency urgency) =>
        AutomationProperties.SetLiveSetting(words, urgency == Urgency.Assertive ? AutomationLiveSetting.Assertive : AutomationLiveSetting.Polite);

    /// <summary>The window's announcing region, as a screen reader meets it: its name the words heard last.</summary>
    public Control Region => region;

    /// <summary>Whether words told are being gathered, or wait for what they are of to stand, not yet heard: the wait draws
    /// nothing, so it holds no screenshot or test, and what hears the region waits for it.</summary>
    public bool IsGathering => later.IsWaiting || stood.IsWaiting;

    /// <summary>Whether words told <paramref name="about"/> one thing are being gathered, not yet heard.</summary>
    public bool Gathers(object about) => told.Any(t => ReferenceEquals(t.About, about));

    /// <summary>Tells the person <paramref name="words"/>, heard within a moment unless said already then. Words
    /// <paramref name="about"/> one thing that changes (a list's choice) stand in place of those told of it and not yet
    /// heard, and put the moment off, so a key held down is heard at its first step and where it came to, never queued.</summary>
    public void Tell(Words? words, Urgency urgency, object? about = null)
    {
        UiThread.Check();
        if (words is null || string.IsNullOrWhiteSpace(words.Shown))
        {
            return;
        }
        if (about is not null && changed.RemoveAll(c => ReferenceEquals(c.About, about)) > 0 && changed.Count == 0)
        {
            stood.Stop();
        }
        bool moves = false;
        for (int i = told.Count - 1; about is not null && i >= 0; i--)
        {
            if (ReferenceEquals(told[i].About, about))
            {
                told.RemoveAt(i);
                moves = true;
            }
        }
        told.Add((words, urgency, about));
        if (moves || !later.IsWaiting)
        {
            later.Restart();
        }
    }

    /// <summary>Tells what changed by itself <paramref name="about"/> one thing (rows that joined an open list) once it has
    /// stood a moment, by its <paramref name="words"/> then, null for nothing to tell any more; words told of it meanwhile
    /// (the person moved in the list) stand in its place; in a window not in front, or just come there, once its reader has
    /// taken it in.</summary>
    public void TellOnceStood(Func<Words?> words, object about)
    {
        UiThread.Check();
        changed.RemoveAll(c => ReferenceEquals(c.About, about));
        changed.Add((words, about));
        stood.Restart();
    }

    /// <summary>Tells a work's stage, unless it is the stage heard last with only its numbers changed.</summary>
    public void TellStage(Words stage)
    {
        string shape = string.Concat(stage.Shown.Where(c => !char.IsAsciiDigit(c)));
        if (stageHeard == shape)
        {
            return;
        }
        stageHeard = shape;
        Tell(stage, Urgency.Polite);
    }

    /// <summary>Tells a window opened without the keys, its title and what it says.</summary>
    public static void TellOpened(Window opened)
    {
        string? words = AutomationProperties.GetHelpText(opened);
        Of(opened.Owner as TopLevel)?.Tell(string.IsNullOrWhiteSpace(words) ? opened.Title : Words.Joined(". ", opened.Title ?? string.Empty, words), Urgency.Polite);
    }

    /// <summary>What a question asks, told once VoiceOver has said its title and the button with the keys, which is all it says of one by itself.</summary>
    public static void TellAsked(Window asked) =>
        new Debounce(Opening, () =>
        {
            Of(asked)?.Tell(Words.Verbatim(AutomationProperties.GetHelpText(asked) ?? string.Empty), Urgency.Polite);
            return Task.CompletedTask;
        }, unheld: "what a screen reader is told draws nothing").Restart();

    /// <summary>Words heard, or told and still gathered, in the language before, which none reads any more.</summary>
    private void Forget()
    {
        told.Clear();
        changed.Clear();
        stood.Stop();
        region.Text = null;
    }

    private void Hear()
    {
        List<(string Words, Urgency Urgency)> heard = [];
        foreach ((Words said, Urgency urgency, _) in told)
        {
            string words = said.Shown;
            int same = heard.FindIndex(h => h.Words == words);
            if (same < 0)
            {
                heard.Add((words, urgency));
            }
            else if (urgency > heard[same].Urgency)
            {
                heard[same] = (words, urgency);
            }
        }
        told.Clear();
        PeerChanges.PassOn(region);
        AutomationPeer peer = ControlAutomationPeer.CreatePeerForElement(region);
        foreach ((string words, Urgency urgency) in heard)
        {
            string? before = region.Text;
            Live(region, urgency);
            region.Text = words;
            PeerChanges.Tell(peer, AutomationElementIdentifiers.NameProperty, before, words);
            if (OperatingSystem.IsLinux())
            {
                AccessibilityBus.Announce(peer, words, urgency == Urgency.Assertive);
            }
        }
    }
}
