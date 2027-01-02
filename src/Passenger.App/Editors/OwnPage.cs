using Avalonia.Platform;

namespace Passenger.App.Editors;

/// <summary>What the HTML preview's page may go to: itself, by the addresses it has (<see cref="Is"/>), and a jump within it. From
/// everywhere else it is kept, however it goes there, and <paramref name="kept"/> is told of where that was. Asked on any
/// thread, and waiting for none.</summary>
/// <param name="kept">Told on the thread that asks.</param>
public sealed class OwnPage(Action<Uri> kept)
{
    private volatile Uri[] addresses = [];

    /// <summary>The addresses the page has from now on, which its own load may go to.</summary>
    public void Is(params IEnumerable<Uri?> own) => addresses = [.. own.OfType<Uri>()];

    /// <summary>Whether going to <paramref name="to"/> leaves the page, which is then told of.</summary>
    public bool Leaves(Uri to)
    {
        if (!to.IsAbsoluteUri || to.Scheme is "about" or "data" || Array.Exists(addresses, own => SamePage(to, own)))
        {
            return false;
        }
        kept(to);
        return true;
    }

    /// <summary>Has a page of WebKitGTK's ask here where it goes, each time and before it does, its own windows too, of which there are
    /// none: answered on GTK's thread there and then, as that one waits for the window's nowhere (<see cref="PagePolicy"/>).
    /// <paramref name="failed"/> is told of a library that lacks what this calls.</summary>
    public void Hear(IPlatformHandle? handle, Action<Exception> failed)
    {
        PagePolicy.Hear(handle, (to, isNew, _, answers) =>
        {
            if (isNew)
            {
                kept(to);
            }
            answers(!isNew && !Leaves(to));
        }, _ => true, failed, before: null);
        PagePolicy.Hold(handle, Leaves, failed);
    }

    private static bool SamePage(Uri to, Uri page) =>
        to.IsFile == page.IsFile && string.Equals(to.GetLeftPart(UriPartial.Path), page.GetLeftPart(UriPartial.Path), StringComparison.Ordinal);
}
