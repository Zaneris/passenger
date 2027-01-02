using Passenger.Win32;

namespace Passenger.UnitTests.Forms;

/// <summary>What the dialog for a font says of the faces Windows has, which is Windows' word whether this machine has the face or draws it in another (src/Passenger.Win32's FontScripts).</summary>
public sealed class FontScriptsTests
{
    private const int Western = 0, Greek = 161, Hebrew = 177, Arabic = 178, Japanese = 128;

    [Theory]
    [InlineData("Arial", new[] { Western, Greek, Hebrew, Arabic }, new[] { Japanese }, 0x22)]
    [InlineData("courier new", new[] { Western, Greek, Hebrew, Arabic }, new[] { Japanese }, 0x31)]
    [InlineData("Consolas", new[] { Western, Greek }, new[] { Hebrew, Arabic }, 0x31)]
    [InlineData("MS Gothic", new[] { Western, Japanese }, new[] { Arabic }, 0x31)]
    [InlineData("Symbol", new[] { (int)FontScripts.Symbols }, new[] { Western }, 0x12)]
    public void A_face_of_windows_is_as_windows_has_it_on_every_machine(string family, int[] has, int[] lacks, int pitch)
    {
        int[] sets = [.. FontScripts.Of(family).Select(script => (int)script.Set)];
        Assert.Empty(has.Except(sets));
        Assert.Empty(lacks.Intersect(sets));
        Assert.Equal((pitch, pitch == 0x31), ((int)FontScripts.PitchOf(family), FontScripts.IsEvenlySpaced(family)));
    }

    [Fact]
    public void A_family_nobody_has_said_anything_of_is_for_western_writing() => Assert.NotEmpty(FontScripts.Of("No such family"));
}
