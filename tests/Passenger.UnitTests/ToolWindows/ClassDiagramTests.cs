using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Text;
using Passenger.App.DependencyMap;
using Passenger.Roslyn.Extension;
using Passenger.TestTables;

namespace Passenger.UnitTests.ToolWindows;

/// <summary>The class diagram: a .cd read as Visual Studio's Class Designer writes it and changed only where a change
/// reaches, every other byte kept; its types read as the compiler binds them (Roslyn's own workspace), a type renamed or
/// moved found by its file; and the diagram's nodes, lines and places made from the two.</summary>
public sealed class ClassDiagramTests
{
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    /// <summary>A diagram as Class Designer writes one: a byte-order mark, CRLF, a comment's box, a collapsed type hiding a
    /// member and routing a line by hand, a generic type with a folded compartment, an interface, an enum it places with no
    /// width and names no file of, the font last and no line break at the end.</summary>
    private const string Designed = "﻿<?xml version=\"1.0\" encoding=\"utf-8\"?>\r\n"
        + "<ClassDiagram MajorVersion=\"1\" MinorVersion=\"1\" MembersFormat=\"NameAndType\">\r\n"
        + "  <Comment CommentText=\"Shapes &amp; gauges\">\r\n"
        + "    <Position X=\"4.5\" Y=\"0.5\" Height=\"0.75\" Width=\"1.7\" />\r\n"
        + "  </Comment>\r\n"
        + "  <Class Name=\"Shop.Square\" Collapsed=\"true\">\r\n"
        + "    <Position X=\"0.5\" Y=\"2.75\" Width=\"1.5\" />\r\n"
        + "    <Members>\r\n"
        + "      <Field Name=\"kept\" Hidden=\"true\" />\r\n"
        + "    </Members>\r\n"
        + "    <AssociationLine Name=\"Gauge\" Type=\"Shop.IGauge\" FixedToPoint=\"true\">\r\n"
        + "      <Path>\r\n"
        + "        <Point X=\"1.25\" Y=\"3.5\" />\r\n"
        + "        <Point X=\"2.5\" Y=\"3.5\" />\r\n"
        + "      </Path>\r\n"
        + "    </AssociationLine>\r\n"
        + "    <TypeIdentifier>\r\n"
        + "      <HashCode>AAACAAAAAAAAAAAAAAAAAAQAAAAAAAAAAAAAAAAAAAA=</HashCode>\r\n"
        + "      <FileName>Shapes\\Square.cs</FileName>\r\n"
        + "    </TypeIdentifier>\r\n"
        + "    <ShowAsAssociation>\r\n"
        + "      <Property Name=\"Gauge\" />\r\n"
        + "    </ShowAsAssociation>\r\n"
        + "    <Lollipop Position=\"0.2\" />\r\n"
        + "  </Class>\r\n"
        + "  <Class Name=\"Shop.Box&lt;T&gt;\">\r\n"
        + "    <Position X=\"2.75\" Y=\"0.5\" Width=\"2\" />\r\n"
        + "    <Compartments>\r\n"
        + "      <Compartment Name=\"Methods\" Collapsed=\"true\" />\r\n"
        + "    </Compartments>\r\n"
        + "    <TypeIdentifier>\r\n"
        + "      <HashCode>AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA=</HashCode>\r\n"
        + "      <FileName>Box.cs</FileName>\r\n"
        + "    </TypeIdentifier>\r\n"
        + "    <ShowAsCollectionAssociation>\r\n"
        + "      <Field Name=\"items\" />\r\n"
        + "    </ShowAsCollectionAssociation>\r\n"
        + "  </Class>\r\n"
        + "  <Interface Name=\"Shop.IShape\">\r\n"
        + "    <Position X=\"0.5\" Y=\"0.5\" Width=\"1.5\" />\r\n"
        + "    <TypeIdentifier>\r\n"
        + "      <HashCode>AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA=</HashCode>\r\n"
        + "      <FileName>Shapes\\IShape.cs</FileName>\r\n"
        + "    </TypeIdentifier>\r\n"
        + "  </Interface>\r\n"
        + "  <Enum Name=\"Shop.Kind\">\r\n"
        + "    <Position X=\"6.5\" Y=\"2\" />\r\n"
        + "    <TypeIdentifier />\r\n"
        + "  </Enum>\r\n"
        + "  <Font Name=\"Segoe UI\" Size=\"9\" />\r\n"
        + "</ClassDiagram>";

    [Fact]
    public Task A_cd_is_read_and_changed_as_Class_Designer_writes_it_and_its_types_are_read_as_the_compiler_binds_them() => Cases.AllAsync(
        ("a .cd's types are read with their places, widths, folds, hidden members, lines and files", () =>
        {
            ReadsTheTypes();
            return Task.CompletedTask;
        }),
        ("a move changes the type's place alone, every other byte kept, with CRLF or LF", () =>
        {
            MovesThePlaceAlone();
            return Task.CompletedTask;
        }),
        ("folding, collapsing, adding and renaming write as Class Designer does, another project's type added naming no file, and undoing each gives the file back", () =>
        {
            ChangesAndGivesBack();
            return Task.CompletedTask;
        }),
        ("text that is no XML, or no class diagram, is refused", () =>
        {
            RefusesWhatIsNone();
            return Task.CompletedTask;
        }),
        ("each type is found by its name, its id, or, renamed, its file, with its members, bases, held types and derived types", FindsTheTypesAsync),
        ("the diagram joins its types by inheritance, implementation and what their members hold, places them as the file says and says the type gone", () =>
        {
            JoinsAndPlaces();
            return Task.CompletedTask;
        }),
        ("a refactoring the diagram runs acts on the nodes its target names, never a compartment", () =>
        {
            RefactoringsTakeTheirTargets();
            return Task.CompletedTask;
        }));

    /// <summary>A refactoring a diagram runs acts on the nodes of its target: a type or member (Rename, Safe Delete), a
    /// type (Move, Extract Interface, Generate), a member (Pull and Push), a method, constructor or delegate (Change
    /// Signature) or a field (Encapsulate Field); never a compartment.</summary>
    private static void RefactoringsTakeTheirTargets()
    {
        MapNode disc = new(new DependencyNode("d|Shop.Disc", "Disc", "class", "Disc.cs", new Place(0, 6), Expands: true), null);
        MapNode fields = new(new DependencyNode("d|Shop.Disc|Fields", "Fields", MapDiagram.CompartmentKind, "Disc.cs", new Place(0, 6), Expands: true), disc);
        MapNode[] nodes =
        [
            disc,
            new(new DependencyNode("d|Shop.Draw", "Draw", "delegate", "Draw.cs", new Place(0, 21), Expands: false), null),
            fields,
            new(new DependencyNode("F:Shop.Disc.radius", "radius", "field", "Disc.cs", new Place(2, 11), Expands: false), fields),
            new(new DependencyNode("P:Shop.Disc.Area", "Area", "property", "Disc.cs", new Place(3, 18), Expands: false), fields),
            new(new DependencyNode("M:Shop.Disc.Grow(System.Int32)", "Grow(int)", "method", "Disc.cs", new Place(4, 16), Expands: false), fields),
            new(new DependencyNode("M:Shop.Disc.#ctor", "Disc()", "constructor", "Disc.cs", new Place(5, 11), Expands: false), fields),
        ];
        Assert.Equal(
        [
            "TypeOrMember: Disc Draw radius Area Grow(int) Disc()",
            "Type: Disc Draw",
            "Member: radius Area Grow(int) Disc()",
            "Method: Draw Grow(int) Disc()",
            "Field: radius",
        ], Enum.GetValues<DiagramTarget>().Select(target => $"{target}: {string.Join(' ', nodes.Where(n => MapDiagram.Takes(target, n)).Select(n => n.Name))}"));
    }

    private static void ReadsTheTypes()
    {
        ClassDiagramFile file = ClassDiagramFile.Read(Designed);
        Assert.Equal(["Class Shop.Square", "Class Shop.Box<T>", "Interface Shop.IShape", "Enum Shop.Kind"], file.Shapes.Select(s => $"{s.Element} {s.Name}"));
        Assert.Equal([new DiagramPlace(0.5, 2.75, 1.5), new DiagramPlace(2.75, 0.5, 2), new DiagramPlace(0.5, 0.5, 1.5), new DiagramPlace(6.5, 2, null)],
            file.Shapes.Select(s => s.Place));
        DiagramShape square = file.Shapes[0];
        Assert.True(square.Collapsed && square.Hidden.SetEquals(["kept"]) && square.Associations.SetEquals(["Gauge"]) && square.FileName == "Shapes\\Square.cs",
            "Square is collapsed, hides kept, shows Gauge as a line and is in Shapes\\Square.cs");
        Assert.True(file.Shapes[1].Folded.SetEquals(["Methods"]) && file.Shapes[1].Collections.SetEquals(["items"]), "Box<T> folds its methods and shows items as a collection's line");
        Assert.Null(file.Shapes[3].FileName);
        // Without the byte-order mark and with LF, as an editor holds the file, it reads alike.
        Assert.Equal(file.Shapes.Select(s => s.Name), ClassDiagramFile.Read(Designed[1..].Replace("\r\n", "\n", StringComparison.Ordinal)).Shapes.Select(s => s.Name));
    }

    private static void MovesThePlaceAlone()
    {
        string moved = ClassDiagramFile.Changed(Designed, [new DiagramChange.Move("Shop.IShape", 1, 0.75)]);
        Assert.Equal(Designed.Replace("<Interface Name=\"Shop.IShape\">\r\n    <Position X=\"0.5\" Y=\"0.5\"",
            "<Interface Name=\"Shop.IShape\">\r\n    <Position X=\"1\" Y=\"0.75\"", StringComparison.Ordinal), moved);
        string lf = Designed.Replace("\r\n", "\n", StringComparison.Ordinal);
        Assert.Equal(lf.Replace("<Position X=\"6.5\" Y=\"2\" />", "<Position X=\"7.125\" Y=\"2.333\" />", StringComparison.Ordinal),
            ClassDiagramFile.Changed(lf, [new DiagramChange.Move("Shop.Kind", 7.125, 2.3333333)]));
        // A type with no place is given one as its first element.
        string unplaced = "<ClassDiagram MajorVersion=\"1\" MinorVersion=\"1\">\n  <Class Name=\"A\">\n    <TypeIdentifier />\n  </Class>\n</ClassDiagram>";
        Assert.Equal("<ClassDiagram MajorVersion=\"1\" MinorVersion=\"1\">\n  <Class Name=\"A\">\n    <Position X=\"0.5\" Y=\"1\" />\n    <TypeIdentifier />\n  </Class>\n</ClassDiagram>",
            ClassDiagramFile.Changed(unplaced, [new DiagramChange.Move("A", 0.5, 1)]));
    }

    private static void ChangesAndGivesBack()
    {
        // Each change, then the one undoing it, gives the file back byte for byte.
        (DiagramChange Change, DiagramChange Undone)[] pairs =
        [
            (new DiagramChange.Collapse("Shop.Square", false), new DiagramChange.Collapse("Shop.Square", true)),
            (new DiagramChange.Fold("Shop.IShape", "Methods", true), new DiagramChange.Fold("Shop.IShape", "Methods", false)),
            (new DiagramChange.Fold("Shop.Box<T>", "Fields", true), new DiagramChange.Fold("Shop.Box<T>", "Fields", false)),
            (new DiagramChange.Add("Struct", "Shop.Point", 3, 4, 1.5, "Point.cs"), new DiagramChange.Remove("Shop.Point")),
            (new DiagramChange.Rename("Shop.Square", "Shop.Shapes.Square", "Shapes\\Shapes\\Square.cs"), new DiagramChange.Rename("Shop.Shapes.Square", "Shop.Square", "Shapes\\Square.cs")),
        ];
        foreach ((DiagramChange change, DiagramChange undone) in pairs)
        {
            string changed = ClassDiagramFile.Changed(Designed, [change]);
            Assert.NotEqual(Designed, changed);
            Assert.Equal(Designed, ClassDiagramFile.Changed(changed, [undone]));
        }

        Assert.Contains("  <Class Name=\"Shop.Square\">\r\n", ClassDiagramFile.Changed(Designed, [new DiagramChange.Collapse("Shop.Square", false)]), StringComparison.Ordinal);
        Assert.Contains("    <Position X=\"0.5\" Y=\"0.5\" Width=\"1.5\" />\r\n    <Compartments>\r\n      <Compartment Name=\"Methods\" Collapsed=\"true\" />\r\n    </Compartments>\r\n    <TypeIdentifier>",
            ClassDiagramFile.Changed(Designed, [new DiagramChange.Fold("Shop.IShape", "Methods", true)]), StringComparison.Ordinal);
        // The last compartment opened takes its list with it.
        Assert.DoesNotContain("<Compartments>", ClassDiagramFile.Changed(Designed, [new DiagramChange.Fold("Shop.Box<T>", "Methods", false)]), StringComparison.Ordinal);
        // A struct goes after the classes, as Class Designer groups each kind; a name and a file written as it writes them.
        string added = ClassDiagramFile.Changed(Designed, [new DiagramChange.Add("Struct", "Shop.Pair<K, V>", 3, 4.25, 1.75, "Pair.cs")]);
        Assert.Contains("  </Class>\r\n  <Struct Name=\"Shop.Pair&lt;K, V&gt;\">\r\n    <Position X=\"3\" Y=\"4.25\" Width=\"1.75\" />\r\n    <TypeIdentifier>\r\n"
            + "      <HashCode>AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA=</HashCode>\r\n      <FileName>Pair.cs</FileName>\r\n    </TypeIdentifier>\r\n  </Struct>\r\n  <Interface",
            added, StringComparison.Ordinal);
        Assert.Equal("Shop.Pair<K, V>", ClassDiagramFile.Read(added).Shapes[2].Name);
        Assert.Contains("<Class Name=\"Shop.Shapes.Square\" Collapsed=\"true\">", ClassDiagramFile.Changed(Designed, [new DiagramChange.Rename("Shop.Square", "Shop.Shapes.Square", null)]),
            StringComparison.Ordinal);

        // A new diagram, and a type added to it, as Class Designer writes them: no line break after the last.
        string made = ClassDiagramFile.Changed(ClassDiagramFile.Empty("\r\n"), [new DiagramChange.Add("Class", "Shop.Disc", 0.5, 0.5, 1.5, "Disc.cs")]);
        Assert.Equal("<?xml version=\"1.0\" encoding=\"utf-8\"?>\r\n<ClassDiagram MajorVersion=\"1\" MinorVersion=\"1\">\r\n  <Class Name=\"Shop.Disc\">\r\n"
            + "    <Position X=\"0.5\" Y=\"0.5\" Width=\"1.5\" />\r\n    <TypeIdentifier>\r\n      <HashCode>AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA=</HashCode>\r\n"
            + "      <FileName>Disc.cs</FileName>\r\n    </TypeIdentifier>\r\n  </Class>\r\n  <Font Name=\"Segoe UI\" Size=\"9\" />\r\n</ClassDiagram>", made);
        // A diagram written as one tag is opened for the type added, one naming no file with Class Designer's empty TypeIdentifier.
        string opened = ClassDiagramFile.Changed("<ClassDiagram MajorVersion=\"1\" MinorVersion=\"1\" />", [new DiagramChange.Add("Class", "A", 1, 1, 1.5, null)]);
        Assert.Equal("<ClassDiagram MajorVersion=\"1\" MinorVersion=\"1\">\n  <Class Name=\"A\">\n    <Position X=\"1\" Y=\"1\" Width=\"1.5\" />\n"
            + "    <TypeIdentifier />\n  </Class>\n</ClassDiagram>", opened);
        Assert.Null(ClassDiagramFile.Read(opened).Shapes[0].FileName);
        // A diagram of a project names the files of its own project's types alone; one of no project, every type's.
        string shop = Path.Combine(Path.GetTempPath(), "Shop", "Shop.csproj");
        string tools = Path.Combine(Path.GetTempPath(), "Tools", "Tools.csproj");
        DiagramType ofShop = new("Shop.Disc", DependencyIds.Type(shop, "T:Shop.Disc"), "Disc", "class", "public", null, null, "Disc.cs", [], []);
        DiagramType ofTools = ofShop with { Name = "Tools.Ruler", Id = DependencyIds.Type(tools, "T:Tools.Ruler"), File = "Ruler.cs" };
        Assert.Equal<string?[]>(["Disc.cs", null, "Disc.cs", "Ruler.cs"],
            [MapDiagram.FileNamed(ofShop, shop), MapDiagram.FileNamed(ofTools, shop), MapDiagram.FileNamed(ofShop, null), MapDiagram.FileNamed(ofTools, null)]);
        // A change naming a type the diagram lacks, or adding one it shows, changes nothing.
        Assert.Equal(Designed, ClassDiagramFile.Changed(Designed, [new DiagramChange.Move("Shop.Gone", 1, 1), new DiagramChange.Add("Class", "Shop.Square", 1, 1, 1.5, null)]));
    }

    private static void RefusesWhatIsNone()
    {
        Assert.Throws<System.Xml.XmlException>(() => ClassDiagramFile.Read("<ClassDiagram><Class"));
        Assert.Throws<Passenger.Core.MalformedException>(() => ClassDiagramFile.Read("<?xml version=\"1.0\"?>\n<Project Sdk=\"Microsoft.NET.Sdk\" />"));
        Assert.Throws<System.Xml.XmlException>(() => ClassDiagramFile.Read("<!DOCTYPE x [<!ENTITY e \"e\">]><ClassDiagram />"));
    }

    private const string Core = "/shop/Core/Core.csproj";
    private const string App = "/shop/App/App.csproj";

    private const string CoreCode = "namespace Shop.Core;\n\npublic interface IShape\n{\n    int Sides();\n}\n\npublic class Base\n{\n}\n";

    private const string AppCode = "using System.Collections.Generic;\nusing Shop.Core;\n\nnamespace Shop.App;\n\n"
        + "public class Square : Base, IShape\n{\n    private Base kept = new();\n    public int Sides() => 4;\n    public List<IShape> Inside { get; } = [];\n"
        + "    public event System.Action Spoke;\n    public Square(int sides) { }\n}\n\n"
        + "internal sealed class Disc : Base\n{\n    protected internal int? Radius;\n}\n";

    private static async Task FindsTheTypesAsync()
    {
        using AdhocWorkspace workspace = new();
        ProjectId core = Add(workspace, "Core", Core, [], ("Core.cs", CoreCode));
        Add(workspace, "App", App, [new ProjectReference(core)], ("Shapes\\All.cs".Replace('\\', Path.DirectorySeparatorChar), AppCode));
        Solution solution = workspace.CurrentSolution;
        DiagramFound found = await DiagramReads.TypesAsync(solution, new DiagramAsked(
        [
            new DiagramTypeAsked("Shop.App.Square"),
            new DiagramTypeAsked(null, Id: DependencyIds.Type(Core, "T:Shop.Core.IShape")),
            new DiagramTypeAsked("Shop.App.Round", File: "Shapes\\All.cs"),
            new DiagramTypeAsked("Shop.Gone", File: "Gone.cs"),
        ], new Dictionary<string, string>(), "Shop.Core.Base"), new HashSet<ProjectId>(), Cancel);
        Assert.Equal(["Shop.App.Square", "Shop.Core.IShape", "Shop.App.Disc", "-"], found.Types.Select(t => t?.Name ?? "-"));
        Assert.Equal(["Shop.App.Disc", "Shop.App.Square"], found.Derived.Order(StringComparer.Ordinal));

        DiagramType square = found.Types[0]!;
        Assert.Equal(("class", "public", "Shapes\\All.cs"), (square.Kind, square.Access, square.File));
        Assert.Equal(["Shop.Core.Base", "Shop.Core.IShape"], square.Bases);
        Assert.Equal(["field kept: Base private holds Shop.Core.Base", "method Sides: int public", "property Inside: List<IShape> public holds many Shop.Core.IShape",
            "event Spoke: Action public", "constructor Square: - public"],
            square.Members.Select(m => $"{m.Kind} {m.Name}: {m.Type ?? "-"} {m.Access}{(m.Holds is { } held ? $" holds {(m.Many ? "many " : string.Empty)}{held}" : string.Empty)}"));
        DiagramMember radius = Assert.Single(found.Types[2]!.Members);
        Assert.Equal(("int?", "protected internal", null), (radius.Type, radius.Access, radius.Holds));
        Assert.Equal("interface", found.Types[1]!.Kind);
    }

    private static void JoinsAndPlaces()
    {
        string text = "<ClassDiagram MajorVersion=\"1\" MinorVersion=\"1\">\n"
            + "  <Class Name=\"Shop.Square\">\n    <Position X=\"0.5\" Y=\"2.5\" Width=\"2\" />\n"
            + "    <Members>\n      <Method Name=\"Sides\" Hidden=\"true\" />\n    </Members>\n"
            + "    <Compartments>\n      <Compartment Name=\"Fields\" Collapsed=\"true\" />\n    </Compartments>\n    <TypeIdentifier />\n  </Class>\n"
            + "  <Class Name=\"Shop.Base\">\n    <Position X=\"0.5\" Y=\"0.5\" />\n    <TypeIdentifier />\n  </Class>\n"
            + "  <Class Name=\"Shop.Gone\">\n    <TypeIdentifier>\n      <FileName>Gone.cs</FileName>\n    </TypeIdentifier>\n  </Class>\n"
            + "  <Interface Name=\"Shop.IShape\">\n    <TypeIdentifier>\n      <FileName>IShape.cs</FileName>\n    </TypeIdentifier>\n  </Interface>\n</ClassDiagram>";
        MapDiagram diagram = new("/shop/Shapes.cd", text);
        Assert.Empty(diagram.Missing);
        Assert.Equal(["Shop.Square", "Shop.Base", "Shop.Gone", "Shop.IShape"], diagram.Asked.Select(a => a.Name));
        DiagramType square = new("Shop.Square", "t|A|T:Shop.Square", "Square", "class", "public", "/shop/Square.cs", null, "Square.cs", ["Shop.Base", "Shop.Shapes.IShape"],
        [
            Member("kept", "field", "Base", "Shop.Base"),
            Member("Inside", "property", "List<IShape>", "Shop.Shapes.IShape", many: true),
            Member("Sides", "method", "int"),
            Member("Turn", "method", "void"),
        ]);
        DiagramType basis = new("Shop.Base", "t|A|T:Shop.Base", "Base", "class", "public", "/shop/Base.cs", null, "Base.cs", [], []);
        DiagramType shape = new("Shop.Shapes.IShape", "t|A|T:Shop.Shapes.IShape", "IShape", "interface", "public", "/shop/IShape.cs", null, "Shapes\\IShape.cs", [], []);
        diagram.Take([square, basis, null, shape]);

        Assert.Equal(["Shop.Gone"], diagram.Missing);
        Assert.Equal([new DiagramChange.Rename("Shop.IShape", "Shop.Shapes.IShape", "Shapes\\IShape.cs")], diagram.Followed);
        MapNode squareNode = diagram.Graph[MapDiagram.IdOf("Shop.Square")]!;
        // Its compartments by kind, Fields folded as the file says, the hidden method left out.
        Assert.Equal(["Fields:closed kept", "Properties:open Inside", "Methods:open Turn"],
            (squareNode.Children ?? []).Select(c => $"{c.Name}:{(c.IsOpen ? "open" : "closed")} {string.Join(' ', (c.Children ?? []).Select(m => m.Name))}"));
        Assert.Equal(["Shop.Square -> Shop.Base: inherits", "Shop.Square -> Shop.IShape: implements", "kept -> Shop.Base: fieldType", "Inside -> Shop.IShape: fieldType many"],
            diagram.Lines.Select(l => $"{Named(l.From)} -> {Named(l.To)}: {l.Kind}{(l.Many ? " many" : string.Empty)}"));
        Assert.True(diagram.IsMissing(diagram.Graph[MapDiagram.IdOf("Shop.Gone")]!) && !diagram.IsMissing(squareNode), "Gone is missing, Square is not");

        // Placed types stand at their places, an inch to every 96 units; those placed nowhere under them.
        (IReadOnlyDictionary<MapNode, MapBox> boxes, _, _) = ClassDiagramLayout.Of(diagram, _ => 144);
        MapBox squareBox = boxes[squareNode];
        Assert.Equal((ClassDiagramLayout.Margin + 48, ClassDiagramLayout.Margin + 240, 192.0), (squareBox.X, squareBox.Y, squareBox.Width));
        Assert.Equal(ClassDiagramLayout.Margin + 48, boxes[diagram.Graph[MapDiagram.IdOf("Shop.Base")]!].Y);
        Assert.True(boxes[diagram.Graph[MapDiagram.IdOf("Shop.Gone")]!].Y >= squareBox.Bottom, "a type placed nowhere stands under those placed");
        // Added beside a type: above it where there is room, clear of every box, on the quarter-inch grid.
        IReadOnlyList<(double X, double Y)> above = ClassDiagramLayout.PlacesBeside([.. boxes.Where(b => b.Key.Parent is null).Select(b => b.Value)], squareBox, [144, 144], above: true);
        Assert.All(above, p => Assert.True(p.X * 4 == Math.Round(p.X * 4) && p.Y * 4 == Math.Round(p.Y * 4) && p.Y >= 0, $"{p} stands on the grid"));

        string Named(string id) => diagram.Graph[id] is { } node ? node.Parent is null ? diagram.ShapeOf(node)!.Name : node.Name : id;
    }

    private static DiagramMember Member(string name, string kind, string type, string? holds = null, bool many = false) =>
        new(name, $"m|A|{name}", name, kind, "public", type, "/shop/Square.cs", null, holds, many);

    private static ProjectId Add(AdhocWorkspace workspace, string name, string path, IReadOnlyList<ProjectReference> references, (string Name, string Text) file)
    {
        ProjectId id = ProjectId.CreateNewId();
        workspace.AddProject(ProjectInfo.Create(id, VersionStamp.Create(), name, name, LanguageNames.CSharp, filePath: path,
            compilationOptions: new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary), parseOptions: new CSharpParseOptions(LanguageVersion.Latest),
            projectReferences: references, metadataReferences: [MetadataReference.CreateFromFile(typeof(object).Assembly.Location)]));
        workspace.AddDocument(DocumentInfo.Create(DocumentId.CreateNewId(id), file.Name, filePath: Path.Combine(Path.GetDirectoryName(path)!, file.Name),
            loader: TextLoader.From(TextAndVersion.Create(SourceText.From(file.Text), VersionStamp.Create()))));
        return id;
    }
}
