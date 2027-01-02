using Microsoft.Web.WebView2.Core;

namespace Passenger.UnitTests.Forms;

/// <summary>The cookies of the pages a Windows Forms app answers itself in a WebView2, over two copies of the app that run at once and share one file, as Edge's share one store.</summary>
public sealed class OwnCookiesTests
{
    private const string Lasts = "; max-age=600";

    private static readonly Uri Page = new("https://app.example/page.html");

    [Fact]
    public void Two_copies_of_an_app_agree_on_what_is_kept()
    {
        string folder = Directory.CreateTempSubdirectory("own-cookies-").FullName, file = Path.Combine(folder, "data", "own-cookies.json");
        try
        {
            OwnCookies one = new(file), other = new(file);
            one.Set(Page, "signed=in" + Lasts, byScript: false);
            Assert.Equal("signed=in", other.Of(Page, forScript: false));
            other.Set(Page, "theme=dark" + Lasts, byScript: true);
            one.Set(Page, "here=1", byScript: true);
            Assert.Equal(["here=1", "signed=in", "theme=dark"], Said(one));
            Assert.Equal(["signed=in", "theme=dark"], Said(other));
            one.Set(Page, "signed=; max-age=0", byScript: false);
            other.Set(Page, "theme=light" + Lasts, byScript: true);
            Assert.Equal(["here=1", "theme=light"], Said(one));
            Assert.Equal(["theme=light"], Said(other));
            Assert.Equal(["theme=light"], Said(new OwnCookies(file)));
            // One with no end in the place of a kept one is its own copy's from then on.
            other.Set(Page, "theme=none", byScript: true);
            Assert.Equal(["here=1"], Said(one));
            Assert.Equal(["theme=none"], Said(other));
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Fact]
    public void Cookies_kept_by_several_copies_at_once_are_all_there()
    {
        const int Copies = 4, Each = 25;
        string folder = Directory.CreateTempSubdirectory("own-cookies-").FullName, file = Path.Combine(folder, "own-cookies.json");
        try
        {
            Thread[] copies = [.. Enumerable.Range(0, Copies).Select(copy => new Thread(() =>
            {
                OwnCookies own = new(file);
                for (int i = 0; i < Each; i++)
                {
                    own.Set(Page, $"c{copy}x{i}=1{Lasts}", byScript: false);
                }
            }))];
            Array.ForEach(copies, copy => copy.Start());
            Array.ForEach(copies, copy => copy.Join());
            Assert.Equal(Copies * Each, Said(new OwnCookies(file)).Length);
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    private static string[] Said(OwnCookies cookies) => [.. cookies.Of(Page, forScript: false).Split("; ").Order(StringComparer.Ordinal)];
}
