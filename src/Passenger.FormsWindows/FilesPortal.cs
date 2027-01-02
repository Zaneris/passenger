using System.Runtime.CompilerServices;
using Avalonia.Controls;
using Avalonia.Platform.Storage;
using Passenger.App;
using Passenger.Win32;
using Tmds.DBus.Protocol;

namespace Passenger.FormsWindows;

/// <summary>A Linux desktop's own dialogs for files, which its portal shows (org.freedesktop.portal.FileChooser). Where that doesn't answer, as in a session it can't show anything in, D-Bus lets
/// an app wait for minutes: it is asked first whether it is there, and looked after while a person chooses. Without it the dialog is GTK's own, as where there is no bus at all.</summary>
internal static class FilesPortal
{
    private const string Portal = "org.freedesktop.portal.Desktop", At = "/org/freedesktop/portal/desktop", Chooser = "org.freedesktop.portal.FileChooser";

    /// <summary>How long it may take to start and answer, and how often it is asked again while its dialog is up.</summary>
    private static readonly TimeSpan AMoment = TimeSpan.FromSeconds(4), Between = TimeSpan.FromSeconds(3);

    /// <summary>The windows that have asked it: Avalonia's provider of each stays with it.</summary>
    private static readonly ConditionalWeakTable<TopLevel, object> askedIt = [];

    /// <summary>Asks by the portal's dialog, or GTK's, over a window; on the windows' own thread.</summary>
    public static async Task<T> AskAsync<T>(TopLevel over, Func<IStorageProvider, Task<T>> ask)
    {
        if (PanelKeys.Over(over) == 0)
        {
            return await ask(over.StorageProvider);
        }
        Starting.X11.UseDBusFilePicker = await AnswersAsync();
        if (!Starting.X11.UseDBusFilePicker)
        {
            return askedIt.TryGetValue(over, out _) ? await WithoutAsync(ask) : await ask(over.StorageProvider);
        }
        askedIt.AddOrUpdate(over, over);
        Task<T> chosen = ask(over.StorageProvider);
        for (bool missed = false; await Task.WhenAny(chosen, Task.Delay(Between)) != chosen;)
        {
            if (await AnswersAsync())
            {
                missed = false;
                continue;
            }
            if (missed)
            {
                Failures.Tell("the desktop's dialog for files stopped answering, so GTK's own is shown");
                return await WithoutAsync(ask);
            }
            missed = true;
        }
        return await chosen;
    }

    /// <summary>Asks by GTK's dialog from a window that is never shown, where the one before has the portal's for good.</summary>
    private static async Task<T> WithoutAsync<T>(Func<IStorageProvider, Task<T>> ask)
    {
        Starting.X11.UseDBusFilePicker = false;
        Avalonia.Controls.Window unshown = new();
        try
        {
            return await ask(unshown.StorageProvider);
        }
        finally
        {
            unshown.Close();
        }
    }

    private static async Task<bool> AnswersAsync()
    {
        if (DBusAddress.Session is not { } address)
        {
            return false;
        }
        DBusConnection bus = new(address);
        try
        {
            return await VersionAsync(bus).WaitAsync(AMoment).ConfigureAwait(false) > 0;
        }
        catch (Exception e) when (e is TimeoutException or DBusConnectionException or DBusErrorReplyException or DBusConnectionClosedException or IOException)
        {
            return false;
        }
        finally
        {
            bus.Dispose();
        }
    }

    private static async Task<uint> VersionAsync(DBusConnection bus)
    {
        await bus.ConnectAsync().ConfigureAwait(false);
        return await bus.CallMethodAsync(Asks(), static (message, _) => message.GetBodyReader().ReadVariantValue().GetUInt32(), null).ConfigureAwait(false);

        MessageBuffer Asks()
        {
            using MessageWriter writer = bus.GetMessageWriter();
            writer.WriteMethodCallHeader(Portal, At, "org.freedesktop.DBus.Properties", "Get", "ss");
            writer.WriteString(Chooser);
            writer.WriteString("version");
            return writer.CreateMessage();
        }
    }
}
