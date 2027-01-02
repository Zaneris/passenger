using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Passenger.Win32;
using Passenger.WindowsForms;
using Tmds.DBus.Protocol;

namespace Passenger.FormsWindows;

/// <summary>Keys below a Wayland desktop, which gives a program none by itself: its portal asks the person (org.freedesktop.portal.GlobalShortcuts), once for all the keys the program has asked for
/// by then, and they may choose others there. Until they agree, and where there is no such portal, the X server's do, which are heard with a window of an X program in front alone.</summary>
internal sealed class PortalKeys : SystemKeys
{
    /// <summary>A program asks for its keys one after another as it starts, and lets go of one as it asks for the next.</summary>
    private static readonly TimeSpan Quiet = TimeSpan.FromSeconds(0.7);

    /// <summary>When the last key was pressed, by the desktop's own time and by the program's.</summary>
    private static (uint Desktops, long Ours)? pressed;

    /// <summary>The desktop's time of a key it told of a moment ago, by which it lets the program take the front.</summary>
    public static uint? PressedAt
    {
        get
        {
            TimeSpan moment = TimeSpan.FromSeconds(3);
            return pressed is var (at, ours) && Stopwatch.GetElapsedTime(ours) < moment ? at : null;
        }
    }

    /// <param name="Name">What the portal and the person know it by, the same at each start.</param>
    private sealed record Wish(string Name, string Trigger, int Key, HeldKeys Held, bool WithSystems);

    private readonly XKeys near = new();
    private readonly Dictionary<int, Wish> wishes = [];
    private readonly SemaphoreSlim turn = new(1);
    private readonly PortalAnswers answers = PortalAnswers.Read(Path.Combine(Here.Places.Drives, "hotkeys.json"));

    /// <summary>The keys the portal was last asked about, whatever became of it, and those of them it tells of.</summary>
    private HashSet<string> settled = [], granted = [];
    private ShortcutPortal? portal;
    private int asked;

    public override KeyTaken Take(int number, int key, HeldKeys held, bool withSystems)
    {
        KeyTaken taken = near.Take(number, key, held, withSystems);
        if (taken == KeyTaken.Refused || KeyPlaces.OnX(key) is not { } sign || NameOf(sign) is not { } name)
        {
            return taken;
        }
        string trigger = string.Concat(held.HasFlag(HeldKeys.Control) ? "CTRL+" : string.Empty, held.HasFlag(HeldKeys.Alt) ? "ALT+" : string.Empty, held.HasFlag(HeldKeys.Shift) ? "SHIFT+" : string.Empty, withSystems ? "LOGO+" : string.Empty, name);
        lock (wishes)
        {
            wishes[number] = new Wish(trigger.ToLowerInvariant().Replace('+', '-'), trigger, key, held, withSystems);
            if (granted.Contains(wishes[number].Name))
            {
                near.LetGo(number);
            }
        }
        Settle();
        return KeyTaken.Asked;
    }

    public override void LetGo(int number)
    {
        near.LetGo(number);
        lock (wishes)
        {
            wishes.Remove(number);
        }
        Settle();
    }

    /// <summary>Brings what the portal has in line with what the program wants, once that has stood for a while.</summary>
    private void Settle() => Unawaited.Observe(SettleAsync(Interlocked.Increment(ref asked)));

    private async Task SettleAsync(int mine)
    {
        await Task.Delay(Quiet).ConfigureAwait(false);
        await turn.WaitAsync().ConfigureAwait(false);
        try
        {
            if (mine == Volatile.Read(ref asked))
            {
                await AskAsync().ConfigureAwait(false);
            }
        }
        catch (Exception nobody) when (nobody is DBusConnectionException or DBusConnectionClosedException or DBusErrorReplyException or IOException)
        {
            Near(nobody is DBusErrorReplyException { ErrorName: ShortcutPortal.NotAllowed }
                ? "the desktop's portal gives keys to an app among the person's own alone, where its install.sh puts it" : $"this desktop's portal gives a program none ({nobody.Message})");
        }
        finally
        {
            turn.Release();
        }
    }

    private async Task AskAsync()
    {
        Dictionary<string, Wish> wanted;
        lock (wishes)
        {
            wanted = wishes.Values.DistinctBy(each => each.Name).ToDictionary(each => each.Name, StringComparer.Ordinal);
        }
        if (settled.SetEquals(wanted.Keys))
        {
            return;
        }
        settled = [.. wanted.Keys];
        portal ??= await ShortcutPortal.OpenAsync(Pressed, () => Give([])).ConfigureAwait(false);
        await portal.EndAsync().ConfigureAwait(false);
        Give([]);
        // The person who said no isn't asked the same again: what they agreed to before is taken then, which the portal gives with no question.
        bool isRefused = answers.IsRefused(wanted.Keys);
        for (string[] these = [.. wanted.Keys.Where(each => !isRefused || answers.Agreed.Contains(each))]; these.Length > 0; these = [.. these.Where(answers.Agreed.Contains)])
        {
            string[]? given = await portal.AskAsync([.. these.Select(each => (each, $"{Starting.Title}: {Said(wanted[each].Trigger)}", wanted[each].Trigger))]).ConfigureAwait(false);
            if (given is not null)
            {
                answers.Agree(these, isRefused);
                Give(given);
                break;
            }
            answers.Refuse(wanted.Keys, these);
            isRefused = true;
        }
        if (isRefused)
        {
            Near("the person said no. They are asked again once the app wants other keys, or once its install.sh has run again");
        }
    }

    private static void Near(string why) => Failures.Tell($"{HotkeyCalls.InFrontAlone}: {why}");

    /// <summary>What the portal tells of from now on: the X server is asked for the others alone, or a key would be heard twice, or where the person put another in its place.</summary>
    private void Give(string[] names)
    {
        lock (wishes)
        {
            HashSet<string> before = granted;
            granted = [.. names];
            foreach ((int number, Wish wish) in wishes)
            {
                if (granted.Contains(wish.Name))
                {
                    near.LetGo(number);
                }
                else if (before.Contains(wish.Name))
                {
                    near.Take(number, wish.Key, wish.Held, wish.WithSystems);
                }
            }
        }
    }

    private void Pressed(string name, uint at)
    {
        int number;
        pressed = (at, Stopwatch.GetTimestamp());
        lock (wishes)
        {
            number = wishes.FirstOrDefault(each => each.Value.Name == name).Key;
        }
        if (number != 0)
        {
            Heard.Hotkey(number);
        }
    }

    private static string Said(string trigger) => string.Join('+', trigger.Split('+').Select(each => each switch { "CTRL" => "Ctrl", "ALT" => "Alt", "SHIFT" => "Shift", "LOGO" => "Super", _ => each.Length == 1 ? each.ToUpperInvariant() : each }));

    /// <summary>A key's name as the portal has it, which is X's (xkbcommon-keysyms.h); null where the library that knows them isn't there.</summary>
    private static unsafe string? NameOf(uint sign)
    {
        const int Room = 64;
        byte* name = stackalloc byte[Room];
        try
        {
            return PortalNames.xkb_keysym_get_name(sign, name, Room) is > 0 and < Room and var length ? Encoding.ASCII.GetString(name, length) : null;
        }
        catch (Exception missing) when (missing is DllNotFoundException or EntryPointNotFoundException)
        {
            return null;
        }
    }
}

internal static unsafe partial class PortalNames
{
    [LibraryImport("libxkbcommon.so.0")]
    public static partial int xkb_keysym_get_name(uint sign, byte* into, nuint room);
}

/// <summary>What the person answered about the program's keys, kept with its data, as the portal keeps a yes alone.</summary>
internal sealed class PortalAnswers
{
    public HashSet<string> Agreed { get; init; } = [];

    /// <summary>All the keys of the question they said no to, some of which they may have agreed to before.</summary>
    public HashSet<string> Refused { get; set; } = [];

    /// <summary>When the app was put among the person's own, as that no was said: put there again, it may ask again.</summary>
    public DateTime Installed { get; set; }

    [JsonIgnore]
    public string File { get; private set; } = string.Empty;

    public static PortalAnswers Read(string file)
    {
        PortalAnswers? read = null;
        try
        {
            read = System.IO.File.Exists(file) ? JsonSerializer.Deserialize<PortalAnswers>(System.IO.File.ReadAllText(file)) : null;
        }
        catch (Exception unread) when (unread is IOException or UnauthorizedAccessException or JsonException)
        {
            // Whose answer can't be read is asked again.
        }
        read ??= new PortalAnswers();
        read.File = file;
        return read;
    }

    public bool IsRefused(IEnumerable<string> names) => Refused.SetEquals(names) && Refused.Count > 0 && Installed == AppEntry.Installed;

    /// <param name="isPart">Whether they are what is left of a question that was answered by a no.</param>
    public void Agree(IEnumerable<string> names, bool isPart)
    {
        Agreed.UnionWith(names);
        Refused = isPart ? Refused : [];
        Write();
    }

    /// <param name="asked">Those of them the portal asked about: of what it gives unasked, the person has taken back their yes.</param>
    public void Refuse(IEnumerable<string> names, string[] asked)
    {
        (Refused, Installed) = ([.. names], AppEntry.Installed);
        if (asked.All(Agreed.Contains))
        {
            Agreed.ExceptWith(asked);
        }
        Write();
    }

    private void Write()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(File)!);
            System.IO.File.WriteAllText(File, JsonSerializer.Serialize(this));
        }
        catch (Exception unkept) when (unkept is IOException or UnauthorizedAccessException)
        {
            Failures.Tell($"what the person answered about the program's keys can't be kept: {unkept.Message}");
        }
    }
}

/// <summary>The desktop entry of the app, which a publish lays beside it and its install.sh puts among the person's own by the same name: that is what the desktop knows it by.</summary>
internal static class AppEntry
{
    private const string Kind = ".desktop";

    /// <summary>Its name; null for an app that was not published, whose own name may be another's.</summary>
    public static string? Id { get; } = Directory.EnumerateFiles(AppContext.BaseDirectory, $"*{Kind}").FirstOrDefault(each => File.ReadLines(each).Contains($"StartupWMClass={Starting.AppName}")) is { } file ? Path.GetFileNameWithoutExtension(file) : null;

    /// <summary>When install.sh ran last; a time before any for never.</summary>
    public static DateTime Installed => Id is null ? default
        : File.GetLastWriteTimeUtc(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolderOption.DoNotVerify), "applications", Id + Kind));
}

/// <summary>The desktop's portal for shortcuts, on a connection of its own, by which it knows the program.</summary>
internal sealed class ShortcutPortal
{
    public const string NotAllowed = "org.freedesktop.portal.Error.NotAllowed";

    private const string Portal = "org.freedesktop.portal.Desktop", At = "/org/freedesktop/portal/desktop", Shortcuts = "org.freedesktop.portal.GlobalShortcuts", Request = "org.freedesktop.portal.Request", Session = "org.freedesktop.portal.Session",
        Registry = "org.freedesktop.host.portal.Registry";

    private readonly DBusConnection bus;
    private readonly Dictionary<string, TaskCompletionSource<(uint Code, Dictionary<string, VariantValue> Results)>> waiting = new(StringComparer.Ordinal);
    private string? session;
    private int made;

    private ShortcutPortal(DBusConnection bus) => this.bus = bus;

    /// <param name="pressed">A shortcut was pressed, by its name and the desktop's time.</param>
    /// <param name="ended">The desktop took them all back.</param>
    public static async Task<ShortcutPortal> OpenAsync(Action<string, uint> pressed, Action ended)
    {
        DBusConnection connection = new(DBusAddress.Session ?? throw new DBusConnectionException("no session bus"));
        await connection.ConnectAsync().ConfigureAwait(false);
        ShortcutPortal made = new(connection);
        await made.FollowAsync(pressed, ended).ConfigureAwait(false);
        await made.NameAsync().ConfigureAwait(false);
        AppDomain.CurrentDomain.ProcessExit += (_, _) => made.LeaveQuestion();
        return made;
    }

    private async Task FollowAsync(Action<string, uint> pressed, Action ended)
    {
        await bus.AddMatchAsync(new MatchRule { Type = MessageType.Signal, Sender = Portal, Interface = Request, Member = "Response" }, static (message, _) =>
        {
            Reader reader = message.GetBodyReader();
            return (Path: message.PathAsString!, Code: reader.ReadUInt32(), Results: reader.ReadDictionaryOfStringToVariantValue());
        }, (Notification<(string Path, uint Code, Dictionary<string, VariantValue> Results)> told) =>
        {
            if (told.HasValue)
            {
                WaitingFor(told.Value.Path).TrySetResult((told.Value.Code, told.Value.Results));
            }
        }, emitOnCapturedContext: false, ObserverFlags.None, null).ConfigureAwait(false);
        await bus.AddMatchAsync(new MatchRule { Type = MessageType.Signal, Sender = Portal, Path = At, Interface = Shortcuts, Member = "Activated" }, static (message, _) =>
        {
            Reader reader = message.GetBodyReader();
            return (Session: reader.ReadObjectPathAsString(), Name: reader.ReadString(), At: reader.ReadUInt64());
        }, (Notification<(string Session, string Name, ulong At)> told) =>
        {
            if (told.HasValue && told.Value.Session == Volatile.Read(ref session))
            {
                pressed(told.Value.Name, (uint)told.Value.At);
            }
        }, emitOnCapturedContext: false, ObserverFlags.None, null).ConfigureAwait(false);
        await bus.AddMatchAsync(new MatchRule { Type = MessageType.Signal, Sender = Portal, Interface = Session, Member = "Closed" }, static (message, _) => message.PathAsString!, (Notification<string> told) =>
        {
            if (told.HasValue && Interlocked.CompareExchange(ref session, null, told.Value) == told.Value)
            {
                ended();
            }
        }, emitOnCapturedContext: false, ObserverFlags.None, null).ConfigureAwait(false);
    }

    /// <summary>Says which app this is, by its desktop entry. One that the desktop started is known already.</summary>
    private async Task NameAsync()
    {
        if (AppEntry.Id is not { } id)
        {
            return;
        }
        try
        {
            await bus.CallMethodAsync(Says()).ConfigureAwait(false);
        }
        catch (DBusErrorReplyException)
        {
            // No such app is known, or none can be told: the portal says itself whether it needs one.
        }

        MessageBuffer Says()
        {
            using MessageWriter writer = bus.GetMessageWriter();
            writer.WriteMethodCallHeader(Portal, At, Registry, "Register", "sa{sv}", MessageFlags.None);
            writer.WriteString(id);
            writer.WriteDictionary(new Dictionary<string, VariantValue>());
            return writer.CreateMessage();
        }
    }

    /// <summary>Asks the person for keys, unless they agreed to them before; those there are now, null for a no.</summary>
    public async Task<string[]?> AskAsync((string Name, string Said, string Trigger)[] keys)
    {
        const uint Agreed = 0;
        string token = Token();
        (uint code, Dictionary<string, VariantValue> results) = await RequestAsync(token, () =>
        {
            using MessageWriter writer = bus.GetMessageWriter();
            writer.WriteMethodCallHeader(Portal, At, Shortcuts, "CreateSession", "a{sv}", MessageFlags.None);
            writer.WriteDictionary(new Dictionary<string, VariantValue> { ["handle_token"] = token, ["session_handle_token"] = token });
            return writer.CreateMessage();
        }).ConfigureAwait(false);
        if (code != Agreed || !results.TryGetValue("session_handle", out VariantValue handle))
        {
            return null;
        }
        string opened = handle.Type == VariantValueType.ObjectPath ? handle.GetObjectPathAsString() : handle.GetString();
        Volatile.Write(ref session, opened);
        string bind = Token();
        (code, results) = await RequestAsync(bind, () =>
        {
            using MessageWriter writer = bus.GetMessageWriter();
            writer.WriteMethodCallHeader(Portal, At, Shortcuts, "BindShortcuts", "oa(sa{sv})sa{sv}", MessageFlags.None);
            writer.WriteObjectPath(opened);
            ArrayStart all = writer.WriteArrayStart(DBusType.Struct);
            foreach ((string name, string said, string trigger) in keys)
            {
                writer.WriteStructureStart();
                writer.WriteString(name);
                writer.WriteDictionary(new Dictionary<string, VariantValue> { ["description"] = said, ["preferred_trigger"] = trigger });
            }
            writer.WriteArrayEnd(all);
            writer.WriteString(string.Empty);
            writer.WriteDictionary(new Dictionary<string, VariantValue> { ["handle_token"] = bind });
            return writer.CreateMessage();
        }).ConfigureAwait(false);
        if (code != Agreed)
        {
            await EndAsync().ConfigureAwait(false);
            return null;
        }
        // One the person left without a key is none.
        return results.TryGetValue("shortcuts", out VariantValue given)
            ? [.. Enumerable.Range(0, given.Count).Select(given.GetItem).Where(each => each.GetItem(1).GetDictionary<string, VariantValue>().TryGetValue("trigger_description", out VariantValue by) && by.GetString().Length > 0).Select(each => each.GetItem(0).GetString())]
            : [];
    }

    /// <summary>Gives the keys back to whoever wants them.</summary>
    public async Task EndAsync()
    {
        if (Interlocked.Exchange(ref session, null) is { } open)
        {
            await bus.CallMethodAsync(Closing(open, Session)).ConfigureAwait(false);
        }
    }

    private MessageBuffer Closing(string what, string face)
    {
        using MessageWriter writer = bus.GetMessageWriter();
        writer.WriteMethodCallHeader(Portal, what, face, "Close", null, MessageFlags.None);
        return writer.CreateMessage();
    }

    /// <summary>Takes a question back that the person has not answered as the program ends: the desktop leaves it open else, with nobody to answer to.</summary>
    private void LeaveQuestion()
    {
        const int Moment = 500;
        string[] open;
        lock (waiting)
        {
            open = [.. waiting.Where(each => !each.Value.Task.IsCompleted).Select(each => each.Key)];
        }
        foreach (string question in open)
        {
            using ManualResetEventSlim taken = new();
            bus.CallMethodAsync(Closing(question, Request)).GetAwaiter().OnCompleted(taken.Set);
            taken.Wait(Moment);
        }
    }

    private string Token() => $"passenger{Interlocked.Increment(ref made)}";

    /// <summary>Asks something the portal answers by a signal, whose path is known before.</summary>
    private async Task<(uint Code, Dictionary<string, VariantValue> Results)> RequestAsync(string token, Func<MessageBuffer> asks)
    {
        string path = $"{At}/request/{bus.UniqueName!.TrimStart(':').Replace('.', '_')}/{token}";
        Task<(uint, Dictionary<string, VariantValue>)> answered = WaitingFor(path).Task;
        await bus.CallMethodAsync(asks()).ConfigureAwait(false);
        return await answered.ConfigureAwait(false);
    }

    private TaskCompletionSource<(uint Code, Dictionary<string, VariantValue> Results)> WaitingFor(string path)
    {
        lock (waiting)
        {
            return waiting.TryGetValue(path, out TaskCompletionSource<(uint Code, Dictionary<string, VariantValue> Results)>? there) ? there : waiting[path] = new(TaskCreationOptions.RunContinuationsAsynchronously);
        }
    }
}
