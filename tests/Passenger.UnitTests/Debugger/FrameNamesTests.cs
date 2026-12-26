using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Emit;
using Passenger.Debugger;

namespace Passenger.UnitTests.Debugger;

/// <summary>A frame's method named as its code names it: a lambda by the method it is written in, then "lambda", and a local
/// function by that method, then its own name, whichever type the compiler keeps its closure in, with the type arguments
/// the frame runs with given to the type, the method and the local function each declaring them; a program's top-level
/// statements named as such, as is what is written in them; and the profiler naming them alike from a trace's names.</summary>
public class FrameNamesTests
{
    [Fact]
    public void A_frames_method_is_named_as_its_code_names_it() => Cases.All(
        ("a lambda and a local function are named by the method they are written in", () => Cases.Each(
        [
            ("var app = new Router();\napp.MapGet(\"/add/{a}/{b}\", (int a, int b) => a + b);\nclass Router { public void MapGet(string route, System.Func<int, int, int> handler) { } }",
                "", "lambda(int a, int b) in top-level statements"),
            ("System.Console.WriteLine(Beat(1));\nint Beat(int beat) => beat * 2;", "", "Beat(int beat) in top-level statements"),
            ("namespace Shop;\nclass Basket { int Total(int[] prices) { int tax = 2; return prices.Sum(p => p + tax); } }", "", "Shop.Basket.Total.lambda(int p)"),
            ("class Basket { System.Func<System.Func<int>> Nested() => () => () => 1; }", "", "Basket.Nested.lambda()|Basket.Nested.lambda()"),
            ("class Basket { int Sum(int x) { int k = 1; return Add(x); int Add(int y) => y + k; } }", "", "Basket.Sum.Add(int y)"),
            ("class Box<T> { public U Made<U>(T item) where U : new() { return New<int>(1); static U New<V>(V v) => new U(); } }", "int,string,long", "Box<int>.Made<string>.New<long>(long v)"),
        ], row =>
        {
            (string code, string arguments, string expected) = row;
            using PEReader image = Built(code);
            MetadataReader reader = image.GetMetadataReader();
            string[] given = arguments.Length == 0 ? [] : arguments.Split(',');
            List<string> named = [.. reader.MethodDefinitions
                .Where(handle => reader.GetString(reader.GetMethodDefinition(handle).Name) is ['<', ..] name && (name.Contains(">b__", StringComparison.Ordinal) || name.Contains(">g__", StringComparison.Ordinal)))
                .Select(handle => Named(reader, handle, given))
                .Order(StringComparer.Ordinal)];
            Assert.True(string.Join('|', named) == expected, $"The compiler's methods of\n{code}\nare named [{string.Join(", ", named)}], where the code names them [{expected.Replace('|', ',')}]");
        }, row => row.Item3)),
        ("a method of the code's own is named by its type and its name, a by-reference parameter as declared, each type as C# writes it, and in a sentence without them", () => Cases.Each(
        [
            ("namespace Shop;\nclass Outer<T> { public class Inner { public void Run(T value) { } } }", "Run", "int", "Shop.Outer<int>.Inner.Run(int value)", "Outer<int>.Inner.Run"),
            ("System.Console.WriteLine(1);", "<Main>$", "", "Program (top-level statements)", "Program (top-level statements)"),
            ("struct Point { public int X; }\nclass Reader { int Read(in Point point, ref int count, out int sum, ref readonly int limit) { sum = 0; return 0; } }",
                "Read", "", "Reader.Read(in Point point, ref int count, out int sum, ref readonly int limit)", "Reader.Read"),
            ("namespace Shop;\nclass Item { }\nclass Pricing<T> { decimal Ratio(decimal total, int? count, List<Item> items, (int, string) pair, ref System.Span<T> left) => total; }",
                "Ratio", "System.Collections.Generic.List<Shop.Item>",
                "Shop.Pricing<List<Item>>.Ratio(decimal total, int? count, List<Item> items, (int, string) pair, ref Span<List<Item>> left)", "Pricing<List<Item>>.Ratio"),
            ("namespace Shop;\nstruct Money { public static Money operator +(Money a, Money b) => a; }", "op_Addition", "", "Shop.Money.operator +(Money a, Money b)", "Money.operator +"),
            ("namespace Shop;\nstruct Money { public static explicit operator decimal(Money a) => 0; }", "op_Explicit", "", "Shop.Money.explicit operator decimal(Money a)",
                "Money.explicit operator decimal"),
        ], row =>
        {
            (string code, string method, string arguments, string expected, string inSentence) = row;
            using PEReader image = Built(code);
            MetadataReader reader = image.GetMetadataReader();
            MethodDefinitionHandle handle = reader.MethodDefinitions.Single(h => reader.StringComparer.Equals(reader.GetMethodDefinition(h).Name, method));
            string[] given = arguments.Length == 0 ? [] : arguments.Split(',');
            Assert.Equal(expected, Named(reader, handle, given));
            Assert.Equal(inSentence, FrameNames.Short(reader, handle, given, []).English);
        }, row => row.Item4)),
        ("the profiler names what the compiler made as the frames do, from the name a trace gives it", () => Cases.Each(
        [
            "var app = new Router();\napp.MapGet(\"/add/{a}/{b}\", (int a, int b) => a + b);\nclass Router { public void MapGet(string route, System.Func<int, int, int> handler) { } }",
            "System.Console.WriteLine(Beat(1));\nint Beat(int beat) => beat * 2;",
            "namespace Shop;\nclass Basket { int Total(int[] prices) { int tax = 2; return prices.Sum(p => p + tax); } }",
            "namespace Shop;\nclass Outer { class Basket { System.Func<System.Func<int>> Nested() => () => () => 1; } }",
            "class Basket { Basket() { System.Func<int> made = () => 1; } int Sum(int x) { int k = 1; return Add(x); int Add(int y) => y + k; } static int Twice(int x) => Double(x); static int Double(int y) => y * 2; }",
        ], code =>
        {
            using PEReader image = Built(code);
            MetadataReader reader = image.GetMetadataReader();
            List<string> differing = [];
            foreach (MethodDefinitionHandle handle in reader.MethodDefinitions)
            {
                // As a trace names it: the namespace, the types nested by '+', the method, its parameters.
                MethodDefinition method = reader.GetMethodDefinition(handle);
                if (method.Attributes.HasFlag(System.Reflection.MethodAttributes.RTSpecialName))
                {
                    // The profiler names a constructor as C# calls it (ProfiledNamesTests).
                    continue;
                }
                string traced = $"{Traced(reader, method.GetDeclaringType())}.{reader.GetString(method.Name)}(Int32)";
                string framed = Unparametered(FrameNames.Of(reader, handle, [], []).English);
                string profiled = Unparametered(Passenger.Profiler.ProfiledNames.Of(traced)?.Whole.English ?? traced);
                if (profiled != framed)
                {
                    differing.Add($"{traced}: the frames' {framed}, the profiler's {profiled}");
                }
            }
            Assert.True(differing.Count == 0, $"The profiler names the compiler's methods of\n{code}\notherwise than the frames do:\n{string.Join('\n', differing)}");
        })),
        ("the profiler leaves out the closure a local function takes", () => Assert.Equal("Basket.Sum.Add(int)",
            Passenger.Profiler.ProfiledNames.Of("Basket.<Sum>g__Add|0_0(Int32, <>c__DisplayClass0_0&)")?.Whole.English)));

    /// <summary>A type as a trace names it: its namespace, then each type it is nested in by '+'.</summary>
    private static string Traced(MetadataReader reader, TypeDefinitionHandle handle)
    {
        TypeDefinition type = reader.GetTypeDefinition(handle);
        string name = reader.GetString(type.Name);
        return type.GetDeclaringType() is { IsNil: false } outer ? $"{Traced(reader, outer)}+{name}"
            : reader.GetString(type.Namespace) is { Length: > 0 } space ? $"{space}.{name}" : name;
    }

    /// <summary>A name with each list of parameters emptied, as a trace's types and the frames' declarations differ.</summary>
    private static string Unparametered(string name) => System.Text.RegularExpressions.Regex.Replace(name, @"\([^()]*\)", "()");

    /// <summary>A method named with the type arguments given, the first its type's and the rest its own.</summary>
    private static string Named(MetadataReader reader, MethodDefinitionHandle handle, string[] arguments)
    {
        MethodDefinition method = reader.GetMethodDefinition(handle);
        int ofType = reader.GetTypeDefinition(method.GetDeclaringType()).GetGenericParameters().Count;
        int ofMethod = method.GetGenericParameters().Count;
        Assert.True(ofType + ofMethod <= arguments.Length, $"{reader.GetString(method.Name)} takes {ofType + ofMethod} type arguments, more than the {arguments.Length} given");
        return FrameNames.Of(reader, handle, arguments[..ofType], arguments[ofType..(ofType + ofMethod)]).English;
    }

    private static readonly SyntaxTree UsingsTree = CSharpSyntaxTree.ParseText("global using System.Linq;\nglobal using System.Collections.Generic;\nglobal using System.Threading.Tasks;\n");

    private static readonly CSharpCompilation LibraryBase = CSharpCompilation.Create("Framed", [UsingsTree], PlatformReferences.System,
        new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));

    private static readonly CSharpCompilation ProgramBase = CSharpCompilation.Create("Framed", [UsingsTree], PlatformReferences.System,
        new CSharpCompilationOptions(OutputKind.ConsoleApplication));

    /// <summary>The code compiled in memory, as a program where it has top-level statements, else a library.</summary>
    private static PEReader Built(string code)
    {
        SyntaxTree tree = CSharpSyntaxTree.ParseText(code);
        bool program = tree.GetRoot().ChildNodes().OfType<Microsoft.CodeAnalysis.CSharp.Syntax.GlobalStatementSyntax>().Any();
        CSharpCompilation compilation = (program ? ProgramBase : LibraryBase).AddSyntaxTrees(tree);
        MemoryStream built = new();
        EmitResult emitted = compilation.Emit(built);
        Assert.True(emitted.Success, string.Join('\n', emitted.Diagnostics));
        built.Position = 0;
        return new PEReader(built);
    }
}
