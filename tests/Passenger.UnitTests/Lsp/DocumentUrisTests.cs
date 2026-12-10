using Passenger.Core;
using Passenger.Lsp;

namespace Passenger.UnitTests.Lsp;

/// <summary>Usages a server answered and those Passenger found beside it, put together: one the server named already is
/// kept once however each URI spells its file (through a link, in other letter case where the file system ignores it, a
/// Windows drive as vscode-uri writes it), and one at another place or in another file is kept beside it; one place given
/// twice by two spellings of its file's URI (an escaped @, a drive as vscode-uri writes it) is listed once.</summary>
public sealed class DocumentUrisTests : IDisposable
{
    private readonly string root = PathNames.Canonical(Directory.CreateTempSubdirectory("passenger-unit-").FullName);

    public void Dispose() => Directory.Delete(root, recursive: true);

    [Fact]
    public void A_usage_the_server_named_is_kept_once_however_its_uri_spells_its_file_and_another_beside_it() => Cases.All(
        ("a usage the server named by another spelling of its file is kept once", A_usage_the_server_named_by_another_spelling_of_its_file_is_kept_once),
        ("a usage at another place or in another file is kept beside the servers", A_usage_at_another_place_or_in_another_file_is_kept_beside_the_servers),
        ("usages given by two spellings of one files uri are listed once without asking the disk", Usages_given_by_two_spellings_of_one_files_uri_are_listed_once_without_asking_the_disk));

    private void A_usage_the_server_named_by_another_spelling_of_its_file_is_kept_once()
    {
        string game = Directory.CreateDirectory(Path.Combine(root, "Game")).FullName;
        string player = Path.Combine(game, "Player.gd");
        File.WriteAllText(player, "extends Node\n");
        LspLocation served = At(new Uri(player).AbsoluteUri, 3, 4);
        List<(string Spelling, string Uri)> spellings = [("the same URI", served.Uri), ("the path's own URI", DocumentUris.FromPath(player))];
        if (!OperatingSystem.IsWindows())
        {
            string link = Path.Combine(root, "linked");
            Directory.CreateSymbolicLink(link, game);
            spellings.Add(("a link to its folder", new Uri(Path.Combine(link, "Player.gd")).AbsoluteUri));
        }
        if (PathNames.CaseIgnoredIn(game))
        {
            spellings.Add(("other letter case", new Uri(Path.Combine(root, "game", "player.gd")).AbsoluteUri));
        }
        if (OperatingSystem.IsWindows())
        {
            // vscode-uri's spelling: a lowercase drive, its colon escaped.
            spellings.Add(("a drive as vscode-uri writes it", $"file:///{char.ToLowerInvariant(player[0])}%3A{new Uri(player).AbsolutePath[(new Uri(player).AbsolutePath.IndexOf(':') + 1)..]}"));
        }
        foreach ((string spelling, string uri) in spellings)
        {
            Assert.True(DocumentUris.Besides([At(uri, 3, 4)], [served]).Count == 0,
                $"A usage the server named, given again by {spelling} ({uri} beside {served.Uri}), was kept, so Find Usages would list it twice");
        }
    }

    private void A_usage_at_another_place_or_in_another_file_is_kept_beside_the_servers()
    {
        string player = Path.Combine(root, "player.gd");
        string enemy = Path.Combine(root, "enemy.gd");
        LspLocation served = At(DocumentUris.FromPath(player), 3, 4);
        IReadOnlyList<LspLocation> own = [At(DocumentUris.FromPath(player), 3, 5), At(DocumentUris.FromPath(player), 4, 4), At(DocumentUris.FromPath(enemy), 3, 4)];

        IReadOnlyList<LspLocation> kept = DocumentUris.Besides(own, [served]);
        Assert.True(kept.SequenceEqual(own), $"Usages the server did not name were dropped, so Find Usages would miss them: kept {string.Join(", ", kept)}");
    }

    /// <summary>A Unity package's file, its folder named for its version, as Roslyn's server and Passenger's extension each
    /// spell its URI: one place of it given twice is listed once, the file never made, so no disk is asked where it leads.</summary>
    private void Usages_given_by_two_spellings_of_one_files_uri_are_listed_once_without_asking_the_disk()
    {
        string kit = Path.Combine(root, "Library", "PackageCache", "com.example.kit@1.2.0", "Kit.cs");
        string uri = new Uri(kit).AbsoluteUri;
        string other = new Uri(Path.Combine(root, "Assets", "Mover.cs")).AbsoluteUri;
        List<string> spellings = [uri.Replace("@", "%40", StringComparison.Ordinal)];
        if (OperatingSystem.IsWindows())
        {
            // vscode-uri's spelling: a lowercase drive, its colon escaped.
            spellings.Add($"file:///{char.ToLowerInvariant(kit[0])}%3A{new Uri(kit).AbsolutePath[(new Uri(kit).AbsolutePath.IndexOf(':') + 1)..]}");
        }
        LspLocation[] kept = [At(uri, 2, 24), At(uri, 4, 4), At(other, 2, 24)];
        IReadOnlyList<LspLocation> listed = DocumentUris.Once([.. kept, .. spellings.Select(spelling => At(spelling, 2, 24))]);
        Assert.True(listed.SequenceEqual(kept), $"Usages given by {string.Join(" and ", spellings)} beside {uri} were listed as {string.Join(", ", listed)}, where each place is listed once");
        Assert.True(spellings.All(spelling => PathNames.Same(DocumentUris.WrittenPath(spelling), kit)),
            $"{string.Join(" and ", spellings)} read as {string.Join(" and ", spellings.Select(DocumentUris.WrittenPath))}, not {kit}, so a package's file a server names so is not known as one");
    }

    private static LspLocation At(string uri, int line, int character) => new(uri, new LspRange(new LspPosition(line, character), new LspPosition(line, character + 4)));
}
