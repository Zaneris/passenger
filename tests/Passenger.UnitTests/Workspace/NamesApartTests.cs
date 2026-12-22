using Passenger.App.Workspace;

namespace Passenger.UnitTests.Workspace;

/// <summary>What tells the entries of a list apart that share a name of their own, as recent solutions do
/// (<see cref="NamesApart.OfNamed"/>): the folder each is in, by where it differs.</summary>
public class NamesApartTests
{
    private static readonly string Root = OperatingSystem.IsWindows() ? @"C:\Games\" : "/games/";

    [Fact]
    public void Entries_of_one_name_are_told_apart_by_where_they_are() => Cases.All(
        ("by as few of their folders last names as differ", Entries_of_one_name_are_told_apart_by_as_few_of_their_folders_last_names_as_differ),
        ("in one folder by their own names after it", Entries_of_one_name_in_one_folder_are_told_apart_by_their_own_names_after_it));

    private void Entries_of_one_name_are_told_apart_by_as_few_of_their_folders_last_names_as_differ()
    {
        string[] paths = [In("shop", "Api", "Api.sln"), In("Notes"), In("garden", "Api", "Api.sln"), In("Tools", "Api")];

        string[] titles = Titles(paths, ["Api", "Notes", "Api", "Api"]);

        string[] expected = ["Api – " + Path.Combine("shop", "Api"), "Notes", "Api – " + Path.Combine("garden", "Api"), "Api – Tools"];
        Assert.True(titles.SequenceEqual(expected),
            $"The list would title them [{string.Join(", ", titles)}], where [{string.Join(", ", expected)}] tells each Api from the others by the folder it is in, and leaves Notes alone");
    }

    private void Entries_of_one_name_in_one_folder_are_told_apart_by_their_own_names_after_it()
    {
        string[] paths = [In("work", "Api", "Api.sln"), In("work", "Api", "Api.csproj"), In("play", "Api", "Api.sln")];

        string[] titles = Titles(paths, ["Api", "Api", "Api"]);

        string[] expected = ["Api – " + Path.Combine("work", "Api", "Api.sln"), "Api – " + Path.Combine("work", "Api", "Api.csproj"), "Api – " + Path.Combine("play", "Api")];
        Assert.True(titles.SequenceEqual(expected),
            $"The list would title them [{string.Join(", ", titles)}], where [{string.Join(", ", expected)}] tells the solution from the project beside it, which the folder alone cannot");
    }

    private static string In(params string[] names) => Path.Combine([Root, .. names]);

    private static string[] Titles(string[] paths, string[] names) =>
        [.. NamesApart.OfNamed([.. paths.Zip(names)]).Zip(names, (where, name) => where is null ? name : $"{name} – {where}")];
}
