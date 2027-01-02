using Avalonia.Threading;
using Passenger.App;
using Passenger.Win32;
using Tmds.DBus.Protocol;

namespace Passenger.FormsWindows;

/// <summary>Whether somebody reads the screen, which is when a program's windows are read at all; by itself, from the first question about what is in a window on. All of
/// it on the windows' own thread.</summary>
internal class ReaderWatch
{
    public static ReaderWatch It { get; set; } = new();

    public bool IsThere { get; private set; }

    /// <summary>Hears that a reader came, or that the last has gone.</summary>
    public Action<bool>? Changed { get; set; }

    /// <summary>A question about what is in a window came from the system, which may come of no reader too.</summary>
    public virtual void Asked() => Is(true);

    protected void Is(bool there)
    {
        if (IsThere != there)
        {
            IsThere = there;
            Changed?.Invoke(there);
        }
    }

    public virtual void Begin()
    {
    }
}

/// <summary>On a Mac nothing asks but who reads, VoiceOver or another: one that came so stays until VoiceOver, once it was on, is off, which is looked at while
/// one is there. Another that goes gives no sign of it, so the windows are read on for it until the program ends.</summary>
internal sealed class MacReaders : ReaderWatch
{
    private static readonly TimeSpan Between = TimeSpan.FromSeconds(3);

    private DispatcherTimer? looks;
    private bool wasOn;

    public override void Begin() => MacParts.Follow();

    public override void Asked()
    {
        // Asked again once it is off, by who takes note that the windows hold nothing any more, it is on no more either.
        if (IsThere || (wasOn && !IsOn()))
        {
            return;
        }
        wasOn = IsOn();
        looks ??= new DispatcherTimer(Between, DispatcherPriority.Background, (_, _) => Look());
        looks.Start();
        Is(true);
    }

    private void Look()
    {
        bool isOn = IsOn();
        if (wasOn && !isOn)
        {
            looks!.Stop();
            Is(false);
        }
        wasOn |= isOn;
    }

    private static bool IsOn()
    {
        nint pool = MacObjC.PoolPush();
        try
        {
            return MacObjC.IsTrue(MacObjC.Send(MacObjC.Class("NSWorkspace"), MacObjC.Selector("sharedWorkspace")), MacObjC.Selector("isVoiceOverEnabled"));
        }
        finally
        {
            MacObjC.PoolPop(pool);
        }
    }
}

/// <summary>On Linux the desktop's accessibility service says whether a reader is there, or that anything is that may be one (org.a11y.Status); that second word stays
/// once a reader has ever been, so then it is who listens on the accessibility bus itself that counts. Avalonia answers on that bus whether or not anybody does.</summary>
internal sealed class LinuxReaders : ReaderWatch
{
    private const string Bus = "org.a11y.Bus", At = "/org/a11y/bus", Status = "org.a11y.Status", Properties = "org.freedesktop.DBus.Properties";
    private const string Registry = "org.a11y.atspi.Registry", RegistryAt = "/org/a11y/atspi/registry";

    private DBusConnection? session;
    private DBusConnection? readers;

    public override void Begin() => Unawaited.Observe(Task.Run(BeginAsync));

    /// <summary>A question alone says nothing: Avalonia asks itself, as the keys go from window to window.</summary>
    public override void Asked()
    {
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
            session = connection;
            await FollowAsync(connection, At, Properties, "PropertiesChanged");
            await LookAsync();
        }
        catch (Exception e) when (IsNobodys(e))
        {
            Failures.Tell($"no session bus to hear of a screen reader by: {e.Message}");
        }
    }

    private static bool IsNobodys(Exception e) => e is DBusConnectionException or DBusErrorReplyException or IOException;

    private ValueTask<IDisposable> FollowAsync(DBusConnection connection, string path, string face, string member) => connection.AddMatchAsync(new MatchRule { Type = MessageType.Signal, Path = path, Interface = face, Member = member },
        static (_, _) => string.Empty, (Notification<string> _) => LookAsync(), emitOnCapturedContext: false, ObserverFlags.None, null);

    private async ValueTask LookAsync()
    {
        bool isThere = false;
        try
        {
            isThere = session is { } connection && (await SaysAsync(connection, "ScreenReaderEnabled") || (await SaysAsync(connection, "IsEnabled") && await IsListenedToAsync(connection)));
        }
        catch (Exception e) when (IsNobodys(e))
        {
            // Nobody keeps an accessibility bus, so nobody reads by it.
        }
        Dispatcher.UIThread.Post(() => Is(isThere));
    }

    private static Task<bool> SaysAsync(DBusConnection connection, string what)
    {
        return connection.CallMethodAsync(Asks(), static (message, _) => message.GetBodyReader().ReadVariantValue().GetBool(), null);

        MessageBuffer Asks()
        {
            using MessageWriter writer = connection.GetMessageWriter();
            writer.WriteMethodCallHeader(Bus, At, Properties, "Get", "ss", MessageFlags.None);
            writer.WriteString(Status);
            writer.WriteString(what);
            return writer.CreateMessage();
        }
    }

    /// <summary>Whether any program has asked to be told of what happens in others' windows, which is followed from the first time it is looked at.</summary>
    private async Task<bool> IsListenedToAsync(DBusConnection connection)
    {
        if (readers is null)
        {
            DBusConnection found = new(await connection.CallMethodAsync(Asks(connection, Bus, At, Bus, "GetAddress"), static (message, _) => message.GetBodyReader().ReadString(), null));
            await found.ConnectAsync();
            readers = found;
            await FollowAsync(found, RegistryAt, Registry, "EventListenerRegistered");
            await FollowAsync(found, RegistryAt, Registry, "EventListenerDeregistered");
        }
        return await readers.CallMethodAsync(Asks(readers, Registry, RegistryAt, Registry, "GetRegisteredEvents"), static (message, _) =>
        {
            Reader answer = message.GetBodyReader();
            ArrayEnd end = answer.ReadArrayStart(DBusType.Struct);
            return answer.HasNext(end);
        }, null);

        static MessageBuffer Asks(DBusConnection of, string whose, string where, string face, string what)
        {
            using MessageWriter writer = of.GetMessageWriter();
            writer.WriteMethodCallHeader(whose, where, face, what, null, MessageFlags.None);
            return writer.CreateMessage();
        }
    }
}
