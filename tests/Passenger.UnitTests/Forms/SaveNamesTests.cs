using Passenger.Win32;

namespace Passenger.UnitTests.Forms;

/// <summary>What a name typed in a save panel is saved as, which is the name a person must be asked about.</summary>
public sealed class SaveNamesTests
{
    /// <summary>What Windows' own dialog showed of the same names (2026-12-25), but for "sub/inside.csv", which it refuses: here a program joins its paths with that slash.</summary>
    [Theory]
    [InlineData("plain.csv", "", "plain.csv")]
    [InlineData("Report 25/12/2026.csv", "", "Report 25/12/2026.csv")]
    [InlineData(@"Report 25\12\2026.csv", "", @"Report 25\12\2026.csv")]
    [InlineData(@"no\inside.csv", "", @"no\inside.csv")]
    [InlineData("last/", "", "last/")]
    [InlineData(@"sub\inside.csv", "sub", "inside.csv")]
    [InlineData("sub/inside.csv", "sub", "inside.csv")]
    [InlineData("FOLDER/sub/whole.csv", "sub", "whole.csv")]
    [InlineData("FOLDER/no/whole.csv", "", "whole.csv")]
    public void What_a_program_proposes_stands_whole_unless_it_is_a_path_whose_folder_is_there(string proposed, string opens, string name)
    {
        string folder = Directory.CreateTempSubdirectory("save-names-").FullName;
        try
        {
            Directory.CreateDirectory(Path.Combine(folder, "sub"));
            Assert.Equal((Path.TrimEndingDirectorySeparator(Path.Combine(folder, opens)), name), SaveNames.Proposed(proposed.Replace("FOLDER", folder, StringComparison.Ordinal), folder, path => path));
            Assert.Equal((null, "25/12.csv"), SaveNames.Proposed("25/12.csv", null, path => path));
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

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
