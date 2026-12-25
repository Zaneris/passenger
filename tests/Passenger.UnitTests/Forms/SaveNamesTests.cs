using Passenger.Win32;

namespace Passenger.UnitTests.Forms;

/// <summary>What a name typed in a save panel is saved as, which is the name a person must be asked about.</summary>
public sealed class SaveNamesTests
{
    [Theory]
    [InlineData("list", "txt", "*.txt", "list.txt")]
    [InlineData("list", "txt", "*.csv;*.tsv", "list.csv")]
    [InlineData("list", "txt", "*.*", "list.txt")]
    [InlineData("list", "txt", "", "list.txt")]
    [InlineData("list", "", "*.csv;*.tsv", "list.csv")]
    [InlineData("list", "", "*.tar.gz", "list.gz")]
    [InlineData("list", "", "*.*", "list")]
    [InlineData("list", "", "*.htm?", "list")]
    [InlineData("list", "", "", "list")]
    [InlineData("list.", "txt", "*.txt", "list.txt")]
    [InlineData("list.old", "txt", "*.txt", "list.old")]
    [InlineData("in.d/list", "txt", "*.txt", "in.d/list.txt")]
    public void A_name_typed_without_an_extension_gets_the_programs_or_the_chosen_kinds(string typed, string extension, string patterns, string saved)
    {
        FileKind? kind = patterns.Length == 0 ? null : new FileKind("Kind", patterns.Split(';'));
        string named = SaveNames.Named(typed, extension.Length == 0 ? null : extension, kind);
        Assert.Equal(saved, SaveNames.Foreseen(named, kind));
        Assert.True(extension.Length > 0 || named == typed, "a program that gives no extension is answered with one it may not want");
    }
}
