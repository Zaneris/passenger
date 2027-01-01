using Passenger.Win32;

namespace Passenger.UnitTests.Forms;

/// <summary>Which address a page is believed to be at: one of the origin that speaks, by the web view's word, and never another's (#3916).</summary>
public sealed class PageSpeakerTests
{
    [Fact]
    public void A_page_is_at_an_address_of_the_origin_that_speaks_or_nowhere() => Cases.Each(
        new (string Speaks, string Shown, string Came, string? At)[]
        {
            ("http://a.example/", "http://a.example/two#x", "http://a.example/one", "http://a.example/two#x"),
            // The view has the next page's address already.
            ("http://a.example/", "https://own.example/", "http://a.example/one", "http://a.example/one"),
            ("http://a.example/", "https://a.example/", "https://a.example/", null),
            ("http://a.example/", "http://a.example:81/", "http://b.a.example/", null),
            ("http://a.example:81/", "http://a.example:81/two", "http://a.example/", "http://a.example:81/two"),
            ("passenger-https://own.example/", "passenger-https://own.example/p", "https://own.example/p", "passenger-https://own.example/p"),
            ("https://own.example/", "passenger-https://own.example/p", "about:blank", null),
            ("http://a.example/", "blob:http://a.example/0f3c", "about:blank", "blob:http://a.example/0f3c"),
            ("http://a.example/", "blob:https://own.example/0f3c", "about:blank", null),
            // One of no origin, as a text is.
            ("about:blank", "https://own.example/", "about:blank", "about:blank"),
            ("about:blank", "https://own.example/", "data:text/html,x", "data:text/html,x"),
            ("about:blank", "https://own.example/", "https://own.example/", null),
        },
        row => Assert.Equal(row.At is null ? null : new Uri(row.At), PageSpeaker.At(PageSpeaker.OriginOf(new Uri(row.Speaks)), new Uri(row.Shown), new Uri(row.Came))), row => $"{row.Speaks} with {row.Shown} and {row.Came}");
}
