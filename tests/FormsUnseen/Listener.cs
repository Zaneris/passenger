using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Automation.Provider;
using Avalonia.Controls;
using Passenger.FormsWindows;

namespace FormsUnseen;

/// <summary>Who reads the screen, in place of VoiceOver and Orca: it meets the windows by the peers their bridges do, asks what those ask, and hears what they hear as it
/// happens. Until it has listened once nobody reads.</summary>
internal static class Listener
{
    private static readonly HashSet<AutomationPeer> Met = [];
    private static readonly List<string> Told = [];

    /// <summary>Whether it is there: one that has gone asks nothing, whatever it is still told.</summary>
    private static bool listens;

    public static Watched Watch { get; } = new();

    public sealed class Watched : ReaderWatch
    {
        public void Go() => Is(false);
    }

    public static string Go()
    {
        listens = false;
        Watch.Go();
        return "done";
    }

    /// <summary>All there is in the windows that show, each thing with what is in it between brackets.</summary>
    public static string Listen(IEnumerable<Window> windows)
    {
        listens = true;
        return string.Join(" / ", windows.Where(window => window.IsVisible).Select(window => Meet(ControlAutomationPeer.CreatePeerForElement(window))));
    }

    /// <summary>The way from what has the keys in a window up to the window, as VoiceOver goes it, which asks for no more: its last is the window where all is well.</summary>
    public static string Up(IEnumerable<Window> windows, string name)
    {
        AutomationPeer? at = windows.Where(window => window.IsVisible).Select(window => (ControlAutomationPeer.CreatePeerForElement(window) as ShellPeer)?.KeysAt).FirstOrDefault(keys => keys?.GetName() == name);
        if (at is null)
        {
            return "nothing yet";
        }
        List<AutomationPeer> way = [at];
        while (way[^1].GetParent() is { } holds)
        {
            way.Add(holds);
        }
        return string.Join(" in ", way.Select(each => each is ShellPeer ? "the window" : Named(each)));
    }

    private static string Meet(AutomationPeer peer)
    {
        if (Met.Add(peer))
        {
            peer.PropertyChanged += (_, changed) =>
            {
                if (changed.Property != AutomationElementIdentifiers.BoundingRectangleProperty)
                {
                    Told.Add($"{Named(peer)}: {(changed.NewValue is string or bool or Enum ? changed.NewValue : "changed")}");
                }
            };
            peer.ChildrenChanged += (_, _) =>
            {
                if (listens)
                {
                    Meet(peer);
                }
            };
            if (peer is ShellPeer window)
            {
                window.FocusChanged += (_, _) => Told.Add($"keys at {(window.KeysAt is { } at ? Named(at) : "nothing")}");
            }
        }
        string inside = string.Join(", ", peer.GetChildren().Select(Meet).Where(said => said.Length > 0));
        return !peer.IsControlElement() ? inside : inside.Length > 0 ? $"{Said(peer)} [{inside}]" : Said(peer);
    }

    private static string Named(AutomationPeer peer) => $"{peer.GetAutomationControlType()} '{peer.GetName()}'";

    private static string Said(AutomationPeer peer)
    {
        List<string> parts = [Named(peer)];
        parts.AddRange(peer.GetProvider<IValueProvider>() is { } written ? [$"holds '{written.Value?.ReplaceLineEndings("|")}'"] : []);
        parts.AddRange(peer.GetProvider<IToggleProvider>() is { } marked ? [marked.ToggleState.ToString()] : []);
        parts.AddRange(peer.GetProvider<ISelectionItemProvider>() is { IsSelected: true } ? ["chosen"] : []);
        parts.AddRange(peer.GetProvider<IExpandCollapseProvider>() is { } opens ? [opens.ExpandCollapseState.ToString()] : []);
        parts.AddRange(peer.GetSizeOfSet() > 0 ? [$"{peer.GetPositionInSet()} of {peer.GetSizeOfSet()}"] : []);
        parts.AddRange(peer.IsEnabled() ? [] : ["off"]);
        parts.AddRange(peer.IsPassword() ? ["secret"] : []);
        parts.AddRange(peer.GetHelpText() is { Length: > 0 } help ? [$"help '{help}'"] : []);
        parts.AddRange(peer.HasKeyboardFocus() ? ["with the keys"] : []);
        parts.AddRange(peer.GetAcceleratorKey() is { Length: > 0 } keys ? [$"by {keys}"] : []);
        return string.Join(' ', parts);
    }

    /// <summary>What was told since it was asked last.</summary>
    public static string Heard()
    {
        string told = string.Join(" / ", Told);
        Told.Clear();
        return told;
    }

    /// <summary>Has a thing do something by its name, as a person asks their reader to: press, focus, choose, open, shut, or write WORDS. Blanks of a name are lines.</summary>
    public static string Do(IEnumerable<Window> windows, string deed, string name, string words) => Keep(windows, deed, name, words) is "done" ? Kept() : $"nothing named {name} lets a reader {deed} it";

    private static Action? kept;

    /// <summary>Does what was kept, by what the reader knew of the thing then.</summary>
    public static string Kept()
    {
        kept?.Invoke();
        kept = null;
        return "done";
    }

    /// <summary>Finds what a reader would do, and keeps it until it is done.</summary>
    public static string Keep(IEnumerable<Window> windows, string deed, string name, string words)
    {
        Func<AutomationPeer, Action?> does = deed switch
        {
            "press" => peer => peer.GetProvider<IInvokeProvider>() is { } pressed ? pressed.Invoke : peer.GetProvider<IToggleProvider>() is { } marked ? marked.Toggle : null,
            "choose" => peer => peer.GetProvider<ISelectionItemProvider>() is { } row ? row.Select : null,
            "open" => peer => peer.GetProvider<IExpandCollapseProvider>() is { } opens ? opens.Expand : null,
            "shut" => peer => peer.GetProvider<IExpandCollapseProvider>() is { } shuts ? shuts.Collapse : null,
            "write" => peer => peer.GetProvider<IValueProvider>() is { IsReadOnly: false } written ? () => written.SetValue(words) : null,
            _ => peer => peer.IsKeyboardFocusable() ? peer.SetFocus : null,
        };
        kept = windows.Where(window => window.IsVisible).SelectMany(window => All(ControlAutomationPeer.CreatePeerForElement(window))).Where(peer => peer is ThingPeer && peer.GetName().Replace(' ', '_') == name).Select(does).FirstOrDefault(does => does is not null);
        return kept is null ? "nothing" : "done";
    }

    private static IEnumerable<AutomationPeer> All(AutomationPeer peer) => peer.GetChildren().SelectMany(All).Prepend(peer);
}
