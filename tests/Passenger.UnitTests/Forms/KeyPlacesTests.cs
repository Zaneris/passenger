using Passenger.FormsWindows;

namespace Passenger.UnitTests.Forms;

/// <summary>Where a Windows Forms app's hot keys are on a Mac's keyboard: on the keys labeled with them, whatever the layout.</summary>
public sealed class KeyPlacesTests
{
    /// <summary>A Mac's numbers of the places that type, row by row from the top left.</summary>
    private static readonly uint[] Places = [50, 18, 19, 20, 21, 23, 22, 26, 28, 25, 29, 27, 24, 12, 13, 14, 15, 17, 16, 32, 34, 31, 35, 33, 30, 42, 0, 1, 2, 3, 5, 4, 38, 40, 37, 41, 39, 6, 7, 8, 9, 11, 45, 46, 43, 47, 44];

    private const string Us = "`1234567890-=qwertyuiop[]\\asdfghjkl;'zxcvbnm,./", UsShifted = "~!@#$%^&*()_+QWERTYUIOP{}|ASDFGHJKL:\"ZXCVBNM<>?",
        German = "<1234567890ß´qwertzuiopü+#asdfghjklöäyxcvbnm,.-", GermanShifted = ">!\"§$%&/()=?`QWERTZUIOPÜ*'ASDFGHJKLÖÄYXCVBNM;:_",
        French = "<&é\"'(§è!çà)-azertyuiop^$`qsdfghjklmùwxcvbn,;:=", FrenchShifted = ">1234567890°_AZERTYUIOP¨*£QSDFGHJKLM%WXCVBN?./+",
        Russian = "]1234567890-=йцукенгшщзхъёфывапролджэячсмитьбю/", RussianShifted = "[!\"№%:,.;()_+ЙЦУКЕНГШЩЗХЪЁФЫВАПРОЛДЖЭЯЧСМИТЬБЮ?";

    [Fact]
    public void A_hot_key_is_the_key_labeled_with_it() => Cases.Each<(string Name, string Plain, string Shifted, string Keys, string At)>(
        [
            ("US", Us, UsShifted, "AZYM17", "azym17"), ("German", German, GermanShifted, "AZYM17", "azym17"), ("French", French, FrenchShifted, "AQZWM17", "aqzwm&è"), ("Russian", Russian, RussianShifted, "AZ17", "фя17"),
        ],
        row =>
        {
            Assert.Equal(Places.Length, row.Plain.Length);
            Assert.Equal(Places.Length, row.Shifted.Length);
            Assert.Equal(row.At, string.Concat(row.Keys.Select(key => KeyPlaces.OnMac(key, Typed(row.Plain, row.Shifted)) is { } place ? row.Plain[Array.IndexOf(Places, place)] : '-')));
            Assert.Equal(row.Keys, string.Concat(row.Keys.Select(key => (char)KeyPlaces.KeyAtMacs(KeyPlaces.OnMac(key, Typed(row.Plain, row.Shifted)) ?? uint.MaxValue, Typed(row.Plain, row.Shifted)))));
        },
        row => row.Name);

    [Fact]
    public void Every_key_has_a_place_of_its_own_and_those_that_type_nothing_keep_theirs()
    {
        const int F1 = 0x70, Comma = 0xBC, Plus = 0xBB;
        foreach ((string plain, string shifted) in new[] { (Us, UsShifted), (German, GermanShifted), (French, FrenchShifted), (Russian, RussianShifted) })
        {
            uint[] places = [.. Enumerable.Range(1, 254).Select(key => KeyPlaces.OnMac(key, Typed(plain, shifted))).OfType<uint>()];
            Assert.Equal(places.Length, places.Distinct().Count());
            Assert.Equal(122u, KeyPlaces.OnMac(F1, Typed(plain, shifted)));
        }
        Assert.Equal((46u, 30u), (KeyPlaces.OnMac(Comma, Typed(French, FrenchShifted)), KeyPlaces.OnMac(Plus, Typed(German, GermanShifted))));
    }

    private static Func<uint, bool, char> Typed(string plain, string shifted) => (place, withShift) => Array.IndexOf(Places, place) is >= 0 and var at ? (withShift ? shifted : plain)[at] : '\0';
}
