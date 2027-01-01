using System.Text.RegularExpressions;
using Microsoft.Data.Sqlite;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using Passenger.App.Mcp;
using SkiaSharp;

namespace Passenger.Tests;

/// <summary>An agent in a Passenger of its own shown each other kind of file that is drawn by naming it (ui_show): a drawing,
/// an image, a font, a Markdown page with its diagrams, a class diagram, the solution and a database, each a picture of its
/// size and in words what it holds, where and from which line, and what of it could not be drawn.</summary>
[Collection(Beside.Name)]
public sealed class McpShowFilesTests(RestoredFolders folders) : McpRig(folders), IClassFixture<RestoredFolders>
{
    private const string Drawing = """
        <svg xmlns="http://www.w3.org/2000/svg" width="200" height="100" viewBox="0 0 400 200">
          <title>Till</title>
          <style>.pale { fill: #dddddd }</style>
          <defs><path id="tick" d="M0 0 L10 10"/></defs>
          <g id="body" transform="translate(20,10)">
            <rect id="box" width="100" height="60" fill="#336699"/>
            <text id="label" x="10" y="150" font-size="40" class="pale">Total 12</text>
            <circle id="coin" cx="360" cy="50" r="40" fill="orange"/>
          </g>
        </svg>
        """;

    private const string Page = """
        # The till

        ![The till](mark.png) and ![Lost](lost.png)

        ## Paying

        ```mermaid
        graph TD
          Scan --> Pay
        ```

        ```mermaid
        graph TD
          Scan -->> ((
        ```

        ## Connecting

        `Server=db;User Id=shop;Password=hunter2secret`

        """;

    private const string Orders = """
        namespace Shop;

        public class Order
        {
            public Customer? Buyer { get; set; }
        }

        public class Customer
        {
            public string Name { get; set; } = "";
        }

        """;

    private const string Classes = """
        <?xml version="1.0" encoding="utf-8"?>
        <ClassDiagram MajorVersion="1" MinorVersion="1">
          <Class Name="Shop.Order"><Position X="0.5" Y="0.5" Width="1.5" /></Class>
          <Class Name="Shop.Customer"><Position X="3" Y="0.5" Width="1.5" /></Class>
          <Class Name="Shop.Gone"><Position X="6" Y="0.5" Width="1.5" /></Class>
        </ClassDiagram>
        """;

    [Fact]
    public async Task An_agent_is_shown_every_kind_of_file_that_is_drawn_with_what_it_holds_and_what_of_it_is_not_drawn()
    {
        await TakeFolderAsync();
        (string program, string helper) = SnapshotSum();
        ResetSum(program, helper, ("Orders.cs", Orders), ("Shop.cd", Classes), ("Sum.slnx", "<Solution>\n  <Project Path=\"Sum.csproj\" />\n</Solution>\n"),
            ("docs/mark.svg", Drawing), ("docs/guide.md", Page), ("docs/sale.mmd", "sequenceDiagram\n  Clerk->>Till: scan\n"));
        using (SKBitmap mark = new(16, 8))
        {
            mark.Erase(SKColors.Crimson);
            using SKData png = mark.Encode(SKEncodedImageFormat.Png, 100);
            File.WriteAllBytes(Path.Combine(Folder, "docs", "mark.png"), png.ToArray());
        }
        File.Copy(Path.Combine(XamlTests.Repository, "src", "Passenger.Editor", "Fonts", "JetBrainsMono-Regular.ttf"), Path.Combine(Folder, "docs", "face.ttf"), overwrite: true);
        MakeDatabase(Path.Combine(Folder, "shop.db"));
        await TestGit.InitAsync(Folder);
        await using McpClient client = await Start(["--mcp", Folder]);

        // Half its view box a unit: the circle passes the drawing's right edge, 200, by 10.
        string drawing = Text(await Shown("docs/mark.svg", size: (400, 200)));
        Assert.Matches(@"\bbox rect 10,5 50x30 :6\b", drawing);
        Assert.Matches(@"\bcoin circle 170,10 40x40 :8\b", drawing);
        Assert.DoesNotContain("tick", drawing, StringComparison.Ordinal);
        Assert.True(Pointed(drawing, "coin", "10") && Pointed(drawing, "label", "#dddddd"), $"An SVG with a circle past its edge and a pale text is told as: {drawing}");

        CallToolResult image = await Shown("docs/mark.png");
        Assert.True(SizeOf(image) is { Width: > 16 } large && large.Width == 2 * large.Height && Text(image).Contains("16x8", StringComparison.Ordinal), $"An icon of 16 by 8 is shown as {SizeOf(image)}: {Text(image)}");

        CallToolResult font = await Shown("docs/face.ttf");
        Assert.Contains("JetBrains Mono", Text(font), StringComparison.Ordinal);

        CallToolResult guide = await Shown("docs/guide.md");
        string page = Text(guide);
        Assert.True(Regex.IsMatch(page, @"\bHeading ""Paying"" [^\n]* :5\b") && Regex.IsMatch(page, @"\bImage ""The till"" [^\n]*mark\.png") && Regex.IsMatch(page, @"\bDiagram ""[^""]*Scan[^""]*Pay[^""]*"" [^\n]* :7\b"),
            $"A page's heading, image and diagram are told as: {page}");
        string[] undrawn = [.. page.Split('\n').Where(line => line.StartsWith("- Line ", StringComparison.Ordinal))];
        Assert.True(undrawn is [var lost, var unread] && lost.Contains("3:", StringComparison.Ordinal) && lost.Contains("lost.png", StringComparison.Ordinal) && unread.Contains("14:", StringComparison.Ordinal),
            $"An image that is not there on line 3 and a diagram that doesn't read on line 14 are told as: {page}");
        Assert.DoesNotContain("hunter2secret", page, StringComparison.Ordinal);
        CallToolResult section = await Shown("docs/guide.md", ("element", "Paying"));
        Assert.True(SizeOf(section).Height < SizeOf(guide).Height && Text(section).Contains("Diagram", StringComparison.Ordinal) && !Text(section).Contains("Connecting", StringComparison.Ordinal),
            $"A heading asked for is not shown with what stands under it alone: {Text(section)}");
        Assert.Contains("Clerk", Text(await Shown("docs/sale.mmd")), StringComparison.Ordinal);

        string classes = Text(await Shown("Shop.cd"));
        Assert.True(Regex.IsMatch(classes, @"\bOrder class [^\n]* Orders\.cs:3\b") && Regex.IsMatch(classes, @"\bBuyer property ""[^""]*Customer\??"" [^\n]* Orders\.cs:5\b")
            && Regex.IsMatch(classes, @"Order\.Buyer -> Customer") && classes.Contains("Shop.Gone", StringComparison.Ordinal), $"A class diagram is told as: {classes}");

        Assert.Matches(@"\bSum project ", Text(await Shown("Sum.slnx")));

        string tables = Text(await Shown("shop.db"));
        Assert.True(Regex.IsMatch(tables, @"\bOrders Table \d") && Regex.IsMatch(tables, @"\bCustomerId Column ""INTEGER") && tables.Contains("Orders(CustomerId) -> Customers(Id)", StringComparison.Ordinal),
            $"A database's tables are told as: {tables}");

        // A Godot scene, which nothing here draws, is told by its text: its nodes under one another, what each has and what it connects.
        TestFolders.Write(Folder, "levels/till.tscn", """
            [gd_scene load_steps=2 format=3]

            [ext_resource type="Script" path="res://till.gd" id="1"]

            [node name="Till" type="Node2D"]
            script = ExtResource("1")

            [node name="Coin" type="Sprite2D" parent="."]
            position = Vector2(12, 30)
            metadata/connection = "Server=db;User Id=shop;Password=hunter2secret"

            [node name="Clock" type="Timer" parent="Coin"]

            [connection signal="timeout" from="Coin/Clock" to="." method="_on_clock"]
            """);
        CallToolResult scene = await Result(client, McpTools.UiShow, new() { ["path"] = "levels/till.tscn" });
        string nodes = Text(scene);
        Assert.True(scene.IsError != true && !scene.Content.OfType<ImageContentBlock>().Any() && Regex.IsMatch(nodes, @"\nTill Node2D :5 \[script res://till\.gd\]\n  Coin Sprite2D :8 \[position = Vector2\(12, 30\)[^\n]*\]\n    Clock Timer :12\n")
            && nodes.Contains("Coin/Clock.timeout -> Till._on_clock", StringComparison.Ordinal), $"A Godot scene is told as: {nodes}");
        Assert.DoesNotContain("hunter2secret", nodes, StringComparison.Ordinal);

        // A file's changes side by side, unsaved or not, and none of one that has none.
        File.WriteAllText(Path.Combine(Folder, "Orders.cs"), Orders + "// Added since.\n");
        string changes = Text(await Shown("diff Orders.cs"));
        string[] sides = changes.Split("\nEditor ");
        Assert.True(sides.Length == 3 && !sides[1].Contains("Added since", StringComparison.Ordinal) && sides[2].Contains("Added since", StringComparison.Ordinal), $"A file's diff is told as: {changes}");
        Assert.True((await Result(client, McpTools.UiShow, new() { ["path"] = "diff Helper.cs" })).IsError, "A file with no changes has a diff");

        CallToolResult code = await Result(client, McpTools.UiShow, new() { ["path"] = "Helper.cs" });
        Assert.True(code.IsError == true && !code.Content.OfType<ImageContentBlock>().Any(), $"A file that isn't drawn is answered: {Text(code)}");
        CallToolResult sized = await Result(client, McpTools.UiShow, new() { ["path"] = "Shop.cd", ["size"] = "phone" });
        Assert.True(sized.IsError == true, $"A class diagram asked for at a phone's size is answered as if it had been: {Text(sized)}");

        async Task<CallToolResult> Shown(string path, (string Name, object Value)? how = null, (int Width, int Height)? size = null)
        {
            Dictionary<string, object?> asked = new() { ["path"] = path };
            if (how is var (name, value))
            {
                asked[name] = value;
            }
            CallToolResult shown = await Result(client, McpTools.UiShow, asked);
            Assert.True(shown.IsError != true && shown.Content.OfType<ImageContentBlock>().Count() == 1, $"{path} was not drawn: {Text(shown)}");
            Assert.True(size is null || SizeOf(shown) == size, $"{path} is drawn {SizeOf(shown)}, not {size}");
            return shown;
        }
    }

    private static (int Width, int Height) SizeOf(CallToolResult shown) => PngSize(Assert.Single(shown.Content.OfType<ImageContentBlock>()).DecodedData.ToArray());

    /// <summary>Whether something pointed out is of a part and says a thing.</summary>
    private static bool Pointed(string said, string part, string what) =>
        said.Split('\n').Any(line => line.StartsWith("- " + part, StringComparison.Ordinal) && line.Contains(what, StringComparison.Ordinal));

    private static void MakeDatabase(string file)
    {
        File.Delete(file);
        using SqliteConnection connection = new($"Data Source={file};Pooling=False");
        connection.Open();
        using SqliteCommand making = connection.CreateCommand();
        making.CommandText = "CREATE TABLE Customers (Id INTEGER PRIMARY KEY, Name TEXT NOT NULL);"
            + "CREATE TABLE Orders (Id INTEGER PRIMARY KEY, CustomerId INTEGER REFERENCES Customers(Id));";
        making.ExecuteNonQuery();
    }
}
