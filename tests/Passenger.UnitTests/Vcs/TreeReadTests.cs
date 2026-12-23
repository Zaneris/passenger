using System.Text;
using Passenger.Vcs;

namespace Passenger.UnitTests.Vcs;

/// <summary>A file looked for through the trees git's batch gave: there with its mode and blob, or not there where a tree
/// read whole lacks it; and not known, never "not there", where a tree on the way was not given or is cut short.</summary>
public class TreeReadTests
{
    private const string Blob = "587be6b4c3f93f93c489c0111bba5596147a26cb";

    [Fact]
    public void A_name_is_there_not_there_or_not_known_as_the_trees_over_it_say()
    {
        byte[] top = Tree(("100644", "Shop.cs"), ("120000", "link"), ("40000", "src"), ("160000", "module"));
        byte[] src = Tree(("100755", "run me.sh"), ("40000", "deep"));
        Assert.Equal(["", "src", "src/deep"], TreeRead.FoldersOver("src/deep/File.cs"));

        byte[] whole = [.. Object("tree", top), .. Object("tree", src), .. Encoding.ASCII.GetBytes("HEAD:src/deep missing\n")];
        foreach ((string name, bool known, string? mode) in ((string, bool, string?)[])[
            ("Shop.cs", true, "100644"), ("link", true, "120000"), ("src/run me.sh", true, "100755"), ("None.cs", true, null), ("src/None.cs", true, null),
            ("src", true, null), ("module", true, null), ("module/inside.cs", true, null), ("Shop.cs/below", true, null), ("none/below.cs", true, null), ("src/deep/File.cs", false, null)])
        {
            Check(whole, name, known, mode);
        }
        // Nothing is known of a revision whose own tree git did not give, nor of a tree cut short.
        Check([.. Encoding.ASCII.GetBytes("feature^{tree} missing\nfeature:src missing\nfeature:src/deep missing\n")], "None.cs", false, null);
        Check([.. Encoding.ASCII.GetBytes($"{Blob} tree {top.Length}\n"), .. top[..^5]], "None.cs", false, null);
        Check([.. Object("tree", top[..^5])], "None.cs", false, null);
        Check([], "None.cs", false, null);
    }

    private static void Check(byte[] output, string name, bool known, string? mode)
    {
        string[] folders = ["", "src", "src/deep"];
        IReadOnlyList<TreeBytes?> read = TreeRead.Trees(output, folders.Length);
        Dictionary<string, TreeBytes?> trees = folders.Select((f, i) => (f, read[i])).ToDictionary(t => t.f, t => t.Item2, StringComparer.Ordinal);
        bool said = TreeRead.TryFind(trees, name, out (string Mode, string Blob)? entry);
        Assert.True(said == known && entry?.Mode == mode && (mode is null || entry?.Blob == Blob),
            $"\"{name}\" is {(!said ? "not known" : entry is { } there ? $"there as {there.Mode} {there.Blob}" : "not there")}, not {(!known ? "not known" : mode ?? "not there")}");
    }

    private static byte[] Object(string type, byte[] bytes) => [.. Encoding.ASCII.GetBytes($"{Blob} {type} {bytes.Length}\n"), .. bytes, (byte)'\n'];

    private static byte[] Tree(params (string Mode, string Name)[] entries) =>
        [.. entries.SelectMany(e => (byte[])[.. Encoding.UTF8.GetBytes($"{e.Mode} {e.Name}\0"), .. Convert.FromHexString(Blob)])];
}
