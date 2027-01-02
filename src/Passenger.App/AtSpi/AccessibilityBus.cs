using System.Reflection;
using System.Runtime.CompilerServices;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.DBus;
using Avalonia.FreeDesktop.AtSpi;
using Avalonia.FreeDesktop.AtSpi.DBusXml;
using Avalonia.FreeDesktop.AtSpi.Handlers;

namespace Passenger.App.AtSpi;

/// <summary>What Avalonia's bridge to Linux's accessibility bus says otherwise than Orca needs it, mended in one place: who answers for an interface stands in a table of the
/// bridge's, whose entries for a thing's text and for its properties are put in ours before the first path is registered. All else Avalonia answers as it does. What the
/// mending stands on is looked at first: where another Avalonia has it otherwise, its own answers stay.</summary>
public static class AccessibilityBus
{
    private static readonly Lock Installed = new();

    /// <summary>Null until it was tried; then empty where it is in place, or why it isn't.</summary>
    private static string? installed;

    /// <summary>Each field's text by its peer, as the bridge makes its own answers anew now and then while the field stays.</summary>
    private static readonly ConditionalWeakTable<AutomationPeer, Field> Fields = [];

    /// <summary>The text a peer's control has, for those that have one.</summary>
    public static Func<AutomationPeer, IBusText?> TextOf { get; set; } = _ => null;

    /// <summary>The bridge itself, from the first question of a reader's on; null before.</summary>
    private static AtSpiServer? server;

    /// <summary>A field's answers and what of the bridge's own word about it is passed on, for as long as the bridge has it as this node.</summary>
    private sealed class Field
    {
        public Field(AtSpiNode node, BusText text)
        {
            (Node, Text) = (node, text);
            node.Peer.PropertyChanged -= node.OnPeerPropertyChanged;
            node.Peer.PropertyChanged += PassOn;
        }

        public AtSpiNode Node { get; }

        public BusText Text { get; }

        /// <summary>All but that the field's value changed, at which Orca reads all of it again after each letter: what changed is told by itself now.</summary>
        private void PassOn(object? sender, AutomationPropertyChangedEventArgs changed)
        {
            if (Node.IsAttached && changed.Property != ValuePatternIdentifiers.ValueProperty)
            {
                Node.OnPeerPropertyChanged(sender, changed);
            }
        }

        public void End()
        {
            Text.End();
            Node.Peer.PropertyChanged -= PassOn;
            Fields.Remove(Node.Peer);
        }
    }

    [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "<node>P")]
    private static extern ref AtSpiNode NodeOf(AtSpiTextHandler handler);

    [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "<node>P")]
    private static extern ref AtSpiNode NodeOf(AtSpiAccessibleHandler handler);

    [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "<server>P")]
    private static extern ref AtSpiServer ServerOf(ApplicationAccessibleHandler handler);

    /// <summary>Puts ours in place, once in the process; why it can't be, in English for the log, where this Avalonia isn't the one they were written for.</summary>
    public static string? Install()
    {
        lock (Installed)
        {
            if (installed is null)
            {
                try
                {
                    Replace();
                    installed = string.Empty;
                }
                catch (Exception e) when (e is MissingMemberException or TypeLoadException or TypeInitializationException or InvalidCastException or KeyNotFoundException or FileNotFoundException)
                {
                    installed = $"Avalonia's bridge to the accessibility bus is another than the one known: {e.Message}";
                }
            }
            return installed.Length == 0 ? null : installed;
        }
    }

    private static void Replace()
    {
        // The bridge fills its table as its assembly is first used.
        RuntimeHelpers.RunModuleConstructor(typeof(IOrgA11yAtspiText).Module.ModuleHandle);
        NodeOf(new AtSpiTextHandler(null!));
        NodeOf(new AtSpiAccessibleHandler(null!, null!));
        ServerOf(new ApplicationAccessibleHandler(null!, null!));
        lock (DBusInteropMetadataRegistry.Gate)
        {
            Dictionary<Type, DBusInteropMetadata> all = new(DBusInteropMetadataRegistry.s_snapshot.ByClrType);
            DBusInteropMetadata text = Whole(all[typeof(IOrgA11yAtspiText)]), thing = Whole(all[typeof(IOrgA11yAtspiAccessible)]);
            all[typeof(IOrgA11yAtspiText)] = text with { CreateHandler = () => new Answers(text.CreateHandler!()), GetAllPropertiesFactory = target => text.GetAllPropertiesFactory!(Ours(target)) };
            all[typeof(IOrgA11yAtspiAccessible)] = thing with { CreateHandler = () => new Things(thing.CreateHandler!()), GetAllPropertiesFactory = target => Mended(target, thing.GetAllPropertiesFactory!(target)) };
            DBusInteropMetadataRegistry.s_snapshot = new DBusInteropMetadataRegistry.RegistrySnapshot(all);
        }
    }

    private static DBusInteropMetadata Whole(DBusInteropMetadata entry) =>
        entry is { CreateHandler: not null, GetAllPropertiesFactory: not null } ? entry : throw new MissingMethodException(entry.InterfaceName, nameof(entry.CreateHandler));

    /// <summary>Whether ours are what the bridge asks from now on.</summary>
    public static bool Stands => DBusInteropMetadataRegistry.s_snapshot.ByClrType[typeof(IOrgA11yAtspiText)].CreateHandler!() is Answers;

    /// <summary>Hands a question about a text to who answers it, in the bridge's own way of reading and writing it.</summary>
    private sealed class Answers(IDBusInterfaceCallDispatcher theirs) : IDBusInterfaceCallDispatcher
    {
        public Task<DBusMessage> Handle(IDBusConnection connection, object? target, DBusMessage message) => theirs.Handle(connection, target is null ? null : Ours(target), message);
    }

    /// <summary>Says what kind of thing a text of ours is; all else about a thing the bridge says.</summary>
    private sealed class Things(IDBusInterfaceCallDispatcher theirs) : IDBusInterfaceCallDispatcher
    {
        public Task<DBusMessage> Handle(IDBusConnection connection, object? target, DBusMessage message)
        {
            BusKind kind = message.Member is "GetRole" or "GetRoleName" or "GetLocalizedRoleName" && target is AtSpiAccessibleHandler thing ? TextOf(NodeOf(thing).Peer)?.Kind ?? BusKind.Field : BusKind.Field;
            return kind == BusKind.Field ? theirs.Handle(connection, target, message)
                : Task.FromResult(message.Member == "GetRole" ? message.CreateReplyWithSignature("u", (uint)(kind == BusKind.Terminal ? AtSpiRole.Terminal : AtSpiRole.Text)) : message.CreateReplyWithSignature("s", kind == BusKind.Terminal ? "terminal" : "text"));
        }
    }

    /// <summary>Our answers for a field that has a text we know; the bridge's own object for any other.</summary>
    private static object Ours(object target)
    {
        if (target is not AtSpiTextHandler theirs)
        {
            return target;
        }
        AtSpiNode node = NodeOf(theirs);
        if (Fields.TryGetValue(node.Peer, out Field? field))
        {
            if (field.Node == node)
            {
                return field.Text;
            }
            field.End();
        }
        if (TextOf(node.Peer) is not { } text)
        {
            return target;
        }
        BusText made = new(text, (what, detail, first, second, words) => Tell(node, what, detail, first, second, words)) { Placed = (place, of) => Placed(node, place, of), InWindow = (at, of) => InWindow(node, at, of) };
        Fields.Add(node.Peer, new Field(node, made));
        return made;
    }

    private static void Tell(AtSpiNode node, string what, string detail, int first, int second, string? words)
    {
        if (node.IsAttached)
        {
            node.EventObjectHandler?.EmitSignal(what, detail, first, second, words is null ? new DBusVariant(0) : new DBusVariant(words), AtSpiEventObjectHandler.EmptyProperties());
            return;
        }
        if (Fields.TryGetValue(node.Peer, out Field? field) && field.Node == node)
        {
            field.End();
        }
    }

    private static RootAtSpiNode? WindowOf(AtSpiNode node)
    {
        for (AtSpiNode? at = node; at is not null; at = at.Parent)
        {
            if (at is RootAtSpiNode window)
            {
                return window;
            }
        }
        return null;
    }

    private const uint OfScreen = 0;

    private static Rect Placed(AtSpiNode node, Rect inWindow, uint of) => of == OfScreen && WindowOf(node) is { } window ? window.ToScreen(inWindow) : inWindow;

    private static Point InWindow(AtSpiNode node, Point at, uint of) => of == OfScreen && WindowOf(node) is { } window ? window.PointToClient(new PixelPoint((int)at.X, (int)at.Y)) : at;

    /// <summary>A thing's properties as the bridge has them, but for three: the application is the desktop's, without which Orca passes over all of it from 51 on (AvaloniaUI/Avalonia#22697);
    /// what has no name says none, where its class' came in its place; and a help text that is the description's is said once.</summary>
    private static IReadOnlyDictionary<string, DBusVariant> Mended(object target, IReadOnlyDictionary<string, DBusVariant> theirs)
    {
        const string Desktop = "org.a11y.atspi.Registry", DesktopAt = "/org/a11y/atspi/accessible/root";
        Dictionary<string, DBusVariant> all = new(theirs, StringComparer.Ordinal);
        if (target is ApplicationAccessibleHandler application)
        {
            Met(ServerOf(application));
            all["Parent"] = new DBusVariant(new AtSpiObjectReference(Desktop, new DBusObjectPath(DesktopAt)).ToDbusStruct(), "(so)");
        }
        else if (target is AtSpiAccessibleHandler thing)
        {
            AutomationPeer peer = NodeOf(thing).Peer;
            all["Name"] = new DBusVariant(peer.GetName(), "s");
            all["HelpText"] = new DBusVariant(string.Empty, "s");
        }
        return all;
    }

    private static void Met(AtSpiServer found) => server = found;

    /// <summary>Whether the bridge says itself what a live region says anew, as Avalonia's next does (AvaloniaUI/Avalonia#22863): then it is told by that alone.</summary>
    private static bool SaysAnnouncements { get; } = typeof(AtSpiEventObjectHandler).GetMethod("EmitAnnouncementSignal", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic) is not null;

    /// <summary>Has Orca say words a program tells, from the region they stand in, at once where they are urgent.</summary>
    public static void Announce(AutomationPeer from, string words, bool isUrgent)
    {
        const int Polite = 1, Assertive = 2;
        if (SaysAnnouncements || words.Length == 0 || server is not { HasEventListeners: true } bridge)
        {
            return;
        }
        for (AutomationPeer? at = from; at is not null; at = at.GetParent())
        {
            // The region itself may never have been met; its window has.
            if (bridge.TryGetAttachedNode(at) is { EventObjectHandler: { } tells })
            {
                tells.EmitSignal("Announcement", string.Empty, isUrgent ? Assertive : Polite, 0, new DBusVariant(words), AtSpiEventObjectHandler.EmptyProperties());
                return;
            }
        }
    }

    /// <summary>Has a window's keys told wherever they go: the bridge tells of a thing only where a reader has met it, which for most of a window's is never, so the way down to
    /// it is made known first. Called before the window is shown, so that this hears of the keys before the bridge does.</summary>
    public static void Follow(Window window)
    {
        if (installed is { Length: 0 } && ControlAutomationPeer.CreatePeerForElement(window) is WindowBaseAutomationPeer peer)
        {
            peer.FocusChanged += (_, _) => MakeKnown(peer, peer.GetFocus());
        }
    }

    /// <summary>Makes the way from a window down to what has its keys known to the bridge.</summary>
    public static void MakeKnown(AutomationPeer window, AutomationPeer? focus)
    {
        if (server is not { HasEventListeners: true } bridge || focus is null || bridge.TryGetAttachedNode(window) is null)
        {
            return;
        }
        Stack<AutomationPeer> way = new();
        for (AutomationPeer? at = focus; at is not null && at != window; at = at.GetParent())
        {
            way.Push(at);
        }
        for (AutomationPeer? at = window; at is not null; at = way.TryPop(out AutomationPeer? next) ? next : null)
        {
            // One the bridge leaves out, as what lies between a list and its rows, has none.
            bridge.TryGetAttachedNode(at)?.EnsureChildren();
        }
    }
}
