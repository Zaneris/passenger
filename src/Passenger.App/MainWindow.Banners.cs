using Avalonia.Controls;
using Passenger.App.State;
using Passenger.Core;

namespace Passenger.App;

/// <summary>The banners over the window's middle (the folder's trust, .NET, the mobile projects' needs), one way: their words
/// wrap, read whole, and a banner that may be hidden has one Hide, which hides what it says now in this window and, for
/// the window a person uses, in every window from now on (the store's banners.json), until it says something else.</summary>
public partial class MainWindow
{
    /// <summary>What this window hid, each by its banner and what it said (<see cref="HiddenBanner.Key"/>).</summary>
    private readonly HashSet<string> bannersHidden = new(StringComparer.Ordinal);

    /// <summary>A banner's Hide, hiding what <paramref name="key"/> names it saying now (null while it says nothing it hides),
    /// then showing it again as it now stands (<paramref name="shown"/>).</summary>
    private Button HideLink(Banner banner, Func<string?> key, Action shown) => HideLink(banner, () => key() is { } one ? [one] : [], shown);

    /// <summary>As the other, for a banner about several things (projects), each hidden by its own key, so another of them brings it back.</summary>
    private Button HideLink(Banner banner, Func<IReadOnlyList<string>> keys, Action shown) => banner.Link(WindowWords.HideBanner, () =>
    {
        foreach (string hidden in keys())
        {
            HideBanner(hidden);
        }
        shown();
    });

    /// <summary>Whether the person hid a banner saying what <paramref name="key"/> names, here or, kept, in any window.</summary>
    private bool BannerHidden(string key) => bannersHidden.Contains(key) || (keepsWorkspace && state?.Banners.Value.Hides(key) == true);

    /// <summary>What this window put off, each with when it may be said again.</summary>
    private readonly Dictionary<string, DateTimeOffset> bannersPutOff = new(StringComparer.Ordinal);

    /// <summary>Whether the person put off a banner saying what <paramref name="key"/> names beyond <paramref name="at"/>.</summary>
    private bool BannerPutOff(string key, DateTimeOffset at) => bannersPutOff.GetValueOrDefault(key) > at || (keepsWorkspace && state?.Banners.Value.PutsOff(key, at) == true);

    private void PutOffBanner(string key, TimeSpan time)
    {
        DateTimeOffset now = DateTimeOffset.UtcNow;
        bannersPutOff[key] = now + time;
        if (keepsWorkspace && state is not null)
        {
            state.Banners.Set(state.Banners.Value.With(key, now + time, now));
        }
    }

    private void HideBanner(string key)
    {
        bannersHidden.Add(key);
        if (keepsWorkspace && state is not null && !state.Banners.Value.Hides(key))
        {
            state.Banners.Set(state.Banners.Value with { Hidden = [.. state.Banners.Value.Hidden, key] });
        }
    }
}
