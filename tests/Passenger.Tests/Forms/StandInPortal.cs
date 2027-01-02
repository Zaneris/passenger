using System.Diagnostics;
using Passenger.Core;
using Tmds.DBus.Protocol;

namespace Passenger.Tests.Forms;

/// <summary>A desktop's portal for shortcuts, on a bus of the test's own that starts nothing by itself: what an app asks the person, and their answer. Written from what GNOME's did when it was
/// asked by hand.</summary>
internal sealed class StandInPortal : IPathMethodHandler, IAsyncDisposable
{
    private const string Name = "org.freedesktop.portal.Desktop", At = "/org/freedesktop/portal/desktop", Shortcuts = "org.freedesktop.portal.GlobalShortcuts", Request = "org.freedesktop.portal.Request";

    private readonly Process daemon;
    private readonly DBusConnection bus;

    private StandInPortal(Process daemon, DBusConnection bus, string address) => (this.daemon, this.bus, Address) = (daemon, bus, address);

    public string Address { get; }

    /// <summary>Whether the person agrees to what they are asked.</summary>
    public bool Agrees { get; set; } = true;

    /// <summary>Whether it takes what it is asked and answers nothing, as one that can't start; and whether it becomes so once it is to show a dialog for files.</summary>
    public bool IsSilent { get; set; }

    public bool IsSilentOnceAsked { get; set; }

    /// <summary>How often an app without a name asked, which is told that it needs one.</summary>
    public int Refused { get; private set; }

    /// <summary>The app as it named itself, and each question it asked since: the keys wished for, by the name each has.</summary>
    public string? App { get; private set; }

    public List<Dictionary<string, string>> Questions { get; } = [];

    private readonly HashSet<string> named = [];

    /// <summary>The sessions that are open, by the keys each has.</summary>
    private readonly Dictionary<string, string[]> open = [];

    public static async Task<StandInPortal?> StartAsync()
    {
        const string Program = "dbus-daemon";
        if (Programs.OnPath(Program) is not { } path)
        {
            return null;
        }
        string folder = PathNames.Canonical(TestFolders.Create("bus-")), settings = Path.Combine(folder, "bus.conf"), socket = Path.Combine(folder, "bus");
        await File.WriteAllTextAsync(settings, $"""
            <!DOCTYPE busconfig PUBLIC "-//freedesktop//DTD D-Bus Bus Configuration 1.0//EN" "http://www.freedesktop.org/standards/dbus/1.0/busconfig.dtd">
            <busconfig><type>session</type><listen>unix:path={socket}</listen>
            <policy context="default"><allow send_destination="*" eavesdrop="true"/><allow eavesdrop="true"/><allow own="*"/></policy></busconfig>
            """, TestContext.Current.CancellationToken);
        Process daemon = await ChildProcesses.StartAsync(ChildProcesses.Command(path, [$"--config-file={settings}", "--nofork", "--nopidfile"]));
        await Waiting.UntilAsync(() => File.Exists(socket), TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);
        string address = $"unix:path={socket}";
        DBusConnection bus = new(address);
        await bus.ConnectAsync();
        StandInPortal portal = new(daemon, bus, address);
        bus.AddMethodHandler(portal);
        await bus.RequestNameAsync(Name);
        return portal;
    }

    string IPathMethodHandler.Path => At;

    bool IPathMethodHandler.HandlesChildPaths => true;

    /// <summary>Whether a key is the app's now.</summary>
    public bool Has(string key)
    {
        lock (open)
        {
            return open.Values.Any(each => each.Contains(key));
        }
    }

    /// <summary>The person presses the key they have for one of the app's, wherever they are.</summary>
    public void Press(string key)
    {
        string session;
        lock (open)
        {
            session = open.Single(each => each.Value.Contains(key)).Key;
        }
        using MessageWriter writer = bus.GetMessageWriter();
        writer.WriteSignalHeader(null, At, Shortcuts, "Activated", "osta{sv}");
        writer.WriteObjectPath(session);
        writer.WriteString(key);
        writer.WriteUInt64(1);
        writer.WriteDictionary(new Dictionary<string, VariantValue>());
        bus.TrySendMessage(writer.CreateMessage());
    }

    ValueTask IPathMethodHandler.HandleMethodAsync(MethodContext context)
    {
        Message asked = context.Request;
        Reader reader = asked.GetBodyReader();
        string sender = asked.SenderAsString!.TrimStart(':').Replace('.', '_');
        IsSilent |= IsSilentOnceAsked && asked.MemberAsString is "OpenFile" or "SaveFile";
        if (IsSilent)
        {
            // Kept with no answer: one that ends here is answered that there is no such method.
            context.DisposesAsynchronously = true;
            return ValueTask.CompletedTask;
        }
        switch (asked.MemberAsString)
        {
            case "Get" when reader.ReadString() == "org.freedesktop.portal.FileChooser":
                using (MessageWriter writer = context.CreateReplyWriter("v"))
                {
                    writer.WriteVariantUInt32(4);
                    context.Reply(writer.CreateMessage());
                }
                break;
            case "Register":
                App = reader.ReadString();
                named.Add(sender);
                Answer(context, null);
                break;
            case "CreateSession" when !named.Contains(sender):
                Refused++;
                context.ReplyError("org.freedesktop.portal.Error.NotAllowed", "An app id is required");
                break;
            case "CreateSession":
                Dictionary<string, VariantValue> how = reader.ReadDictionaryOfStringToVariantValue();
                string session = $"{At}/session/{sender}/{how["session_handle_token"].GetString()}", first = $"{At}/request/{sender}/{how["handle_token"].GetString()}";
                Have(session, []);
                Answer(context, first);
                Respond(first, 0, new Dictionary<string, VariantValue> { ["session_handle"] = session });
                break;
            case "BindShortcuts":
                Bind(context, sender);
                break;
            case "Close":
                Have(asked.PathAsString!, null);
                Answer(context, null);
                break;
            default:
                context.ReplyUnknownMethodError();
                break;
        }
        return ValueTask.CompletedTask;
    }

    private void Bind(MethodContext context, string sender)
    {
        const uint Agreed = 0, Refused = 2;
        Reader reader = context.Request.GetBodyReader();
        string session = reader.ReadObjectPathAsString();
        Dictionary<string, string> keys = [];
        ArrayEnd end = reader.ReadArrayStart(DBusType.Struct);
        while (reader.HasNext(end))
        {
            reader.AlignStruct();
            keys[reader.ReadString()] = reader.ReadDictionaryOfStringToVariantValue()["preferred_trigger"].GetString();
        }
        reader.ReadString();
        string request = $"{At}/request/{sender}/{reader.ReadDictionaryOfStringToVariantValue()["handle_token"].GetString()}";
        Questions.Add(keys);
        Answer(context, request);
        if (!Agrees)
        {
            Respond(request, Refused, []);
            return;
        }
        Have(session, [.. keys.Keys]);
        Array<Struct<string, Dict<string, VariantValue>>> given = new(keys.Select(each => Struct.Create(each.Key, new Dict<string, VariantValue> { ["trigger_description"] = $"Press {each.Value}" })));
        Respond(request, Agreed, new Dictionary<string, VariantValue> { ["shortcuts"] = given.AsVariantValue() });
    }

    private void Have(string session, string[]? keys)
    {
        lock (open)
        {
            open.Remove(session);
            if (keys is not null)
            {
                open[session] = keys;
            }
        }
    }

    private static void Answer(MethodContext context, string? request)
    {
        using MessageWriter writer = context.CreateReplyWriter(request is null ? null : "o");
        if (request is not null)
        {
            writer.WriteObjectPath(request);
        }
        context.Reply(writer.CreateMessage());
    }

    private void Respond(string request, uint code, Dictionary<string, VariantValue> results)
    {
        using MessageWriter writer = bus.GetMessageWriter();
        writer.WriteSignalHeader(null, request, Request, "Response", "ua{sv}");
        writer.WriteUInt32(code);
        writer.WriteDictionary(results);
        bus.TrySendMessage(writer.CreateMessage());
    }

    public ValueTask DisposeAsync()
    {
        bus.Dispose();
        ChildProcesses.Kill(daemon);
        daemon.Dispose();
        return ValueTask.CompletedTask;
    }
}
