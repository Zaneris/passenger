using System.Diagnostics;
using Avalonia.Threading;
using Passenger.Win32;
using Tmds.DBus.Protocol;

namespace Passenger.FormsWindows;

/// <summary>Icons as Linux desktops show them, by freedesktop.org's StatusNotifierItem: each is an object on the session's bus, which a
/// watcher is told of and a panel draws and says presses of. A desktop may have no watcher, or one that comes later, as with an
/// extension turned on. Notes go to org.freedesktop.Notifications.</summary>
internal sealed class LinuxIcons : TrayIcons
{
    private const string Watcher = "org.kde.StatusNotifierWatcher", WatcherPath = "/StatusNotifierWatcher", Bus = "org.freedesktop.DBus", BusPath = "/org/freedesktop/DBus", Properties = Bus + ".Properties";
    private const string Notes = "org.freedesktop.Notifications", NotesPath = "/org/freedesktop/Notifications";

    private readonly ManualResetEventSlim known = new();
    private readonly Dictionary<IconKey, LinuxIcon> icons = [];
    private readonly Dictionary<uint, IconKey> notes = [];
    private DBusConnection? bus;
    private volatile bool isThere;
    private int made;

    /// <summary>Whether the panel is GNOME's, which tells a program of a double click alone, as one Activate, and shows a menu itself:
    /// measured on Ubuntu 26.04.</summary>
    public static volatile bool IsGnome;

    public LinuxIcons() => Unawaited.Observe(Task.Run(BeginAsync));

    /// <summary>The first who asks waits until the bus has been asked, for a while.</summary>
    public override bool IsThere
    {
        get
        {
            const int AWhile = 1000;
            known.Wait(AWhile);
            return isThere;
        }
    }

    private async Task BeginAsync()
    {
        try
        {
            if (DBusAddress.Session is not { } address)
            {
                return;
            }
            DBusConnection connection = new(address);
            await connection.ConnectAsync();
            bus = connection;
            await connection.AddMatchAsync(new MatchRule { Type = MessageType.Signal, Sender = Bus, Path = BusPath, Interface = Bus, Member = "NameOwnerChanged", Arg0 = Watcher },
                static (message, _) => message.GetBodyReader().ReadString(), (Notification<string> _) => LookAsync(), emitOnCapturedContext: false, ObserverFlags.None, null);
            await connection.AddMatchAsync(new MatchRule { Type = MessageType.Signal, Path = WatcherPath, Interface = Watcher, Member = "StatusNotifierHostRegistered" },
                static (_, _) => string.Empty, (Notification<string> _) => LookAsync(), emitOnCapturedContext: false, ObserverFlags.None, null);
            await FollowNotesAsync(connection);
            await LookAsync();
        }
        catch (Exception e) when (e is DBusConnectionException or DBusErrorReplyException or IOException)
        {
            Answers.Log?.Invoke($"no session bus to show icons by: {e.Message}");
        }
        finally
        {
            known.Set();
        }
    }

    /// <summary>Looks whether a panel shows icons now: a watcher alone shows none.</summary>
    private async ValueTask LookAsync()
    {
        bool now = false;
        try
        {
            if (bus is { } connection)
            {
                IsGnome = await connection.CallMethodAsync(AsksOfShell(connection), static (message, _) => message.GetBodyReader().ReadBool(), null);
                now = await connection.CallMethodAsync(Asks(connection), static (message, _) => message.GetBodyReader().ReadVariantValue().GetBool(), null);
            }
        }
        catch (DBusErrorReplyException)
        {
            // Nobody has the watcher's name.
        }
        if (isThere == now)
        {
            return;
        }
        isThere = now;
        if (known.IsSet)
        {
            Dispatcher.UIThread.Post(EndAll);
            Heard.IconsCame();
        }

        static MessageBuffer AsksOfShell(DBusConnection connection)
        {
            using MessageWriter writer = connection.GetMessageWriter();
            writer.WriteMethodCallHeader(Bus, BusPath, Bus, "NameHasOwner", "s", MessageFlags.None);
            writer.WriteString("org.gnome.Shell");
            return writer.CreateMessage();
        }

        static MessageBuffer Asks(DBusConnection connection)
        {
            using MessageWriter writer = connection.GetMessageWriter();
            writer.WriteMethodCallHeader(Watcher, WatcherPath, Properties, "Get", "ss", MessageFlags.NoAutoStart);
            writer.WriteString(Watcher);
            writer.WriteString("IsStatusNotifierHostRegistered");
            return writer.CreateMessage();
        }
    }

    private void EndAll()
    {
        foreach (LinuxIcon icon in icons.Values)
        {
            icon.Dispose();
        }
        icons.Clear();
    }

    public override void Put(ShownIcon icon)
    {
        if (icons.TryGetValue(icon.Key, out LinuxIcon? shown))
        {
            shown.Change(icon);
            return;
        }
        icons[icon.Key] = shown = new LinuxIcon(icon, ++made);
        Unawaited.Observe(shown.BeginAsync());
    }

    public override void End(IconKey icon)
    {
        if (icons.Remove(icon, out LinuxIcon? shown))
        {
            shown.Dispose();
        }
    }

    private async Task FollowNotesAsync(DBusConnection connection)
    {
        await connection.AddMatchAsync(new MatchRule { Type = MessageType.Signal, Path = NotesPath, Interface = Notes, Member = "ActionInvoked" },
            static (message, _) => message.GetBodyReader().ReadUInt32(), (Notification<uint> of) => Told(of, NoteEvent.Clicked), emitOnCapturedContext: false, ObserverFlags.None, null);
        await connection.AddMatchAsync(new MatchRule { Type = MessageType.Signal, Path = NotesPath, Interface = Notes, Member = "NotificationClosed" }, static (message, _) =>
        {
            Reader reader = message.GetBodyReader();
            return (Id: reader.ReadUInt32(), Why: reader.ReadUInt32());
        }, (Notification<(uint Id, uint Why)> of) =>
        {
            const uint Expired = 1;
            if (of.HasValue)
            {
                Told(of.Value.Id, of.Value.Why == Expired ? NoteEvent.TimedOut : NoteEvent.Hidden, isLast: true);
            }
        }, emitOnCapturedContext: false, ObserverFlags.None, null);
    }

    private void Told(Notification<uint> of, NoteEvent what)
    {
        if (of.HasValue)
        {
            Told(of.Value, what, isLast: false);
        }
    }

    private void Told(uint id, NoteEvent what, bool isLast)
    {
        IconKey from;
        lock (notes)
        {
            if (!notes.TryGetValue(id, out from))
            {
                return;
            }
            if (isLast)
            {
                notes.Remove(id);
            }
        }
        Heard.OfNote(from, what);
    }

    public override void Note(ShownNote note) => Unawaited.Observe(NoteAsync(note));

    private async Task NoteAsync(ShownNote note)
    {
        try
        {
            if (bus is not { } connection)
            {
                return;
            }
            uint id = await connection.CallMethodAsync(Says(connection), static (message, _) => message.GetBodyReader().ReadUInt32(), null);
            lock (notes)
            {
                notes[id] = note.From;
            }
            Heard.OfNote(note.From, NoteEvent.Shown);
        }
        catch (Exception e) when (e is DBusConnectionException or DBusErrorReplyException or DBusConnectionClosedException)
        {
            Answers.Log?.Invoke($"a note to the person could not be shown: {e.Message}");
        }

        MessageBuffer Says(DBusConnection connection)
        {
            const int SystemsTime = -1;
            using MessageWriter writer = connection.GetMessageWriter();
            writer.WriteMethodCallHeader(Notes, NotesPath, Notes, "Notify", "susssasa{sv}i");
            writer.WriteString(Name);
            writer.WriteUInt32(0);
            writer.WriteString(note.Kind switch { NoteKind.Warning => "dialog-warning", NoteKind.Error => "dialog-error", NoteKind.Information => "dialog-information", _ => string.Empty });
            writer.WriteString(note.Title);
            // A desktop may read marks in the text; the program means none.
            writer.WriteString(note.Text.Replace("&", "&amp;", StringComparison.Ordinal).Replace("<", "&lt;", StringComparison.Ordinal));
            writer.WriteArray(new string[] { "default", string.Empty });
            writer.WriteDictionary(new Dictionary<string, VariantValue> { ["urgency"] = (byte)1 });
            writer.WriteInt32(SystemsTime);
            return writer.CreateMessage();
        }
    }

    /// <summary>What the program is called, as a desktop names it.</summary>
    internal static string Name => System.Reflection.Assembly.GetEntryAssembly()?.GetName().Name ?? AppDomain.CurrentDomain.FriendlyName;
}

/// <summary>One icon on the bus, by a connection and a name of its own, as every panel takes it.</summary>
internal sealed class LinuxIcon(ShownIcon icon, int number) : IPathMethodHandler, IDisposable
{
    private const string Item = "org.kde.StatusNotifierItem", Properties = "org.freedesktop.DBus.Properties", NoMenu = "/NO_DBUSMENU";

    private static readonly ReadOnlyMemory<byte> Described = """
        <interface name="org.kde.StatusNotifierItem">
          <method name="Activate"><arg name="x" type="i" direction="in"/><arg name="y" type="i" direction="in"/></method>
          <method name="SecondaryActivate"><arg name="x" type="i" direction="in"/><arg name="y" type="i" direction="in"/></method>
          <method name="ContextMenu"><arg name="x" type="i" direction="in"/><arg name="y" type="i" direction="in"/></method>
          <method name="Scroll"><arg name="delta" type="i" direction="in"/><arg name="orientation" type="s" direction="in"/></method>
          <signal name="NewIcon"/><signal name="NewToolTip"/><signal name="NewTitle"/>
          <property name="Category" type="s" access="read"/><property name="Id" type="s" access="read"/><property name="Title" type="s" access="read"/>
          <property name="Status" type="s" access="read"/><property name="WindowId" type="i" access="read"/><property name="ItemIsMenu" type="b" access="read"/>
          <property name="Menu" type="o" access="read"/><property name="IconName" type="s" access="read"/><property name="IconPixmap" type="a(iiay)" access="read"/>
          <property name="ToolTip" type="(sa(iiay)ss)" access="read"/>
        </interface>
        """u8.ToArray();

    private readonly DBusConnection connection = new(DBusAddress.Session!);
    private readonly LinuxMenu menu = new(icon.Key);
    private volatile bool hasMenu;
    private volatile ShownIcon shown = icon;
    private long pressedAt;

    public string Path => "/StatusNotifierItem";

    public bool HandlesChildPaths => false;

    public async Task BeginAsync()
    {
        try
        {
            string name = $"{Item}-{Environment.ProcessId}-{number}";
            await connection.ConnectAsync();
            connection.AddMethodHandlers([this, menu]);
            hasMenu = LinuxIcons.IsGnome && await menu.ReadAsync(opens: false);
            await connection.RequestNameAsync(name, RequestNameOptions.None);
            await connection.CallMethodAsync(Registers(name));
        }
        catch (Exception e) when (e is DBusConnectionException or DBusErrorReplyException or DBusConnectionClosedException or IOException)
        {
            Answers.Log?.Invoke($"an icon could not be shown: {e.Message}");
        }

        MessageBuffer Registers(string name)
        {
            const string Watcher = "org.kde.StatusNotifierWatcher";
            using MessageWriter writer = connection.GetMessageWriter();
            writer.WriteMethodCallHeader(Watcher, "/StatusNotifierWatcher", Watcher, "RegisterStatusNotifierItem", "s");
            writer.WriteString(name);
            return writer.CreateMessage();
        }
    }

    public void Change(ShownIcon now)
    {
        ShownIcon before = shown;
        shown = now;
        if (now.Picture != before.Picture)
        {
            Say("NewIcon");
        }
        if (now.Tip != before.Tip)
        {
            Say("NewToolTip");
            Say("NewTitle");
        }
    }

    private void Say(string signal)
    {
        if (connection.UniqueName is null)
        {
            return;
        }
        using MessageWriter writer = connection.GetMessageWriter();
        writer.WriteSignalHeader(null, Path, Item, signal);
        connection.TrySendMessage(writer.CreateMessage());
    }

    public ValueTask HandleMethodAsync(MethodContext context)
    {
        if (context.IsDBusIntrospectRequest)
        {
            context.ReplyIntrospectXml([Described], ReadOnlySpan<string>.Empty);
            return default;
        }
        Reader reader = context.Request.GetBodyReader();
        switch (context.Request.InterfaceAsString, context.Request.MemberAsString)
        {
            case (Item, "Activate"):
                Pressed(PointerButton.Left, ref reader);
                break;
            case (Item, "ContextMenu"):
                Pressed(PointerButton.Right, ref reader);
                break;
            case (Item, "SecondaryActivate"):
                Pressed(PointerButton.Middle, ref reader);
                break;
            case (Item, "Scroll"):
                break;
            case (Properties, "Get"):
                reader.ReadString();
                if (All().TryGetValue(reader.ReadString(), out VariantValue value))
                {
                    using MessageWriter one = context.CreateReplyWriter("v");
                    one.WriteVariant(value);
                    context.Reply(one.CreateMessage());
                    return default;
                }
                context.ReplyError("org.freedesktop.DBus.Error.UnknownProperty", "no such property");
                return default;
            case (Properties, "GetAll"):
                using (MessageWriter all = context.CreateReplyWriter("a{sv}"))
                {
                    all.WriteDictionary(All());
                    context.Reply(all.CreateMessage());
                }
                return default;
            default:
                context.ReplyUnknownMethodError();
                return default;
        }
        using (MessageWriter done = context.CreateReplyWriter(null!))
        {
            context.Reply(done.CreateMessage());
        }
        return default;
    }

    /// <summary>A press at a point of the screen; a second of the left button within the system's time makes a double click.</summary>
    private void Pressed(PointerButton button, ref Reader reader)
    {
        Passenger.Win32.Point at = new(reader.ReadInt32(), reader.ReadInt32());
        if (LinuxIcons.IsGnome && button == PointerButton.Left)
        {
            Heard.IconPressed(shown.Key, button, twice: false, at);
            Heard.IconPressed(shown.Key, button, twice: true, at);
            return;
        }
        bool twice = button == PointerButton.Left && pressedAt != 0 && Stopwatch.GetElapsedTime(pressedAt).TotalMilliseconds < ThreadInput.DoubleClickTime;
        pressedAt = button != PointerButton.Left || twice ? 0 : Stopwatch.GetTimestamp();
        Heard.IconPressed(shown.Key, button, twice, at);
    }

    private Dictionary<string, VariantValue> All()
    {
        ShownIcon now = shown;
        string title = now.Tip.Length > 0 ? now.Tip : LinuxIcons.Name;
        VariantValue picture = Picture(now.Picture);
        return new Dictionary<string, VariantValue>
        {
            ["Category"] = "ApplicationStatus", ["Id"] = LinuxIcons.Name, ["Title"] = title, ["Status"] = "Active", ["WindowId"] = 0, ["ItemIsMenu"] = false, ["Menu"] = new ObjectPath(hasMenu ? LinuxMenu.At : NoMenu),
            ["IconName"] = string.Empty, ["IconPixmap"] = picture, ["ToolTip"] = VariantValue.Struct(string.Empty, picture, title, string.Empty),
        };
    }

    /// <summary>A picture as the specification has it: its width, its height, and its pixels of alpha, red, green and blue in turn.</summary>
    private static VariantValue Picture(SkiaSharp.SKBitmap? picture)
    {
        if (picture is null)
        {
            return new Array<Struct<int, int, Array<byte>>>().AsVariantValue();
        }
        byte[] bytes = new byte[picture.Width * picture.Height * 4];
        foreach ((int at, SkiaSharp.SKColor color) in picture.Pixels.Index())
        {
            (bytes[at * 4], bytes[(at * 4) + 1], bytes[(at * 4) + 2], bytes[(at * 4) + 3]) = (color.Alpha, color.Red, color.Green, color.Blue);
        }
        return new Array<Struct<int, int, Array<byte>>>([Struct.Create(picture.Width, picture.Height, new Array<byte>(bytes))]).AsVariantValue();
    }

    public void Dispose() => connection.Dispose();
}
