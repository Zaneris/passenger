using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Emit;
using Passenger.Debugger;
using Passenger.Debugger.Recorder;

namespace Passenger.UnitTests.Debugger;

/// <summary>The library methods marking a loop's turn found in each module as it loads: where the turn's type declares them,
/// where a type it derives from does, and where a type deriving from it or implementing it overrides them, whatever order
/// the modules come in; every other method of the name passed over.</summary>
public class LoopTurnsTests
{
    [Fact]
    public void A_turns_methods_are_found_where_its_type_declares_them_and_where_its_bases_and_overrides_do() => Cases.All(
        ("the runtime's own: each public overload of its type's, each override of a virtual one, a method of the name elsewhere passed over", () =>
        {
            LoopTurns turns = new();
            string[] coreLib = Found(turns, Framework("System.Private.CoreLib"));
            Assert.Equal(2, coreLib.Count(found => found == "System.Threading.Thread.Sleep"));
            Assert.True(coreLib.Count(found => found == "System.Threading.Tasks.Task.Delay") >= 4, $"Task's public Delay overloads were not each found: {string.Join(", ", coreLib)}");
            Assert.Contains("System.IO.TextReader.ReadLine", coreLib);
            Assert.Contains("System.IO.StreamReader.ReadLine", coreLib);
            Assert.Contains("System.IO.TextReader+SyncTextReader.ReadLine", coreLib);
            Assert.Contains("System.Threading.PeriodicTimer.WaitForNextTickAsync", coreLib);
            Assert.DoesNotContain(coreLib, found => found.StartsWith("System.Threading.WaitSubsystem", StringComparison.Ordinal) || found.EndsWith(".ReadAsync", StringComparison.Ordinal));
            string[] console = Found(turns, Framework("System.Console"));
            Assert.True(console.Count(found => found == "System.Console.ReadKey") == 2 && console.Contains("System.Console.ReadLine") && console.Contains("System.Console.get_KeyAvailable"),
                $"Console's turns were not each found: {string.Join(", ", console)}");
            Assert.DoesNotContain(console, found => found.StartsWith("System.ConsolePal", StringComparison.Ordinal));
            string[] channels = Found(turns, Framework("System.Threading.Channels"));
            Assert.True(channels.Count(found => found.EndsWith("Reader.ReadAsync", StringComparison.Ordinal)) >= 3,
                $"The channels' readers' ReadAsync overrides were not found: {string.Join(", ", channels)}");
        }),
        ("a base class in another module is found read before the module naming it or after, the deriving one's own declarations too", () =>
        {
            byte[] window = Compiled("SFML.Window", "namespace SFML.Window;\npublic class Window { public void DispatchEvents() { } public virtual void Display() { } public void Close() { } }");
            byte[] graphics = Compiled("SFML.Graphics", "namespace SFML.Graphics;\npublic class RenderWindow : SFML.Window.Window { public override void Display() { } }", window);
            foreach (bool baseFirst in new[] { true, false })
            {
                LoopTurns turns = new();
                List<string> found = [];
                (byte[] first, byte[] second) = baseFirst ? (window, graphics) : (graphics, window);
                found.AddRange(Found(turns, first));
                (Dictionary<int, LoopTurns.Turn> methods, bool learned) = turns.In(Reader(second));
                found.AddRange(Named(Reader(second), methods));
                if (learned)
                {
                    found.AddRange(Found(turns, first));
                }
                Assert.True(found.Distinct().Order().SequenceEqual(["SFML.Graphics.RenderWindow.Display", "SFML.Window.Window.DispatchEvents", "SFML.Window.Window.Display"]),
                    $"Read {(baseFirst ? "base first" : "deriving first")}, the turns found were {string.Join(", ", found)}, where RenderWindow's and Window's DispatchEvents and Display are");
            }
        }),
        ("an interface's method is found in each class implementing it, through its bases, in another module, an abstract one's passed over", () =>
        {
            byte[] common = Compiled("Silk.NET.Windowing.Common", "namespace Silk.NET.Windowing;\npublic interface IView { void DoEvents(); }\n"
                + "public abstract class ViewBase : IView { public abstract void DoEvents(); }\npublic abstract class WindowBase : ViewBase { }");
            byte[] glfw = Compiled("Silk.NET.Windowing.Glfw", "namespace Silk.NET.Windowing.Glfw;\npublic sealed class GlfwWindow : Silk.NET.Windowing.WindowBase { public override void DoEvents() { } public void DoEvents(int wait) { } }", common);
            LoopTurns turns = new();
            Assert.Empty(Found(turns, common));
            Assert.Equal(["Silk.NET.Windowing.Glfw.GlfwWindow.DoEvents"], Found(turns, glfw));
        }));

    /// <summary>The turns found in a module, each by its type and method.</summary>
    private static string[] Found(LoopTurns turns, byte[] image) => Found(turns, Reader(image));

    private static string[] Found(LoopTurns turns, MetadataReader reader) => Named(reader, turns.In(reader).Methods);

    private static string[] Named(MetadataReader reader, Dictionary<int, LoopTurns.Turn> methods) => [.. methods.Keys.Select(token =>
    {
        MethodDefinition method = reader.GetMethodDefinition(System.Reflection.Metadata.Ecma335.MetadataTokens.MethodDefinitionHandle(token));
        return $"{MetadataTypeNames.Of(reader, method.GetDeclaringType())}.{reader.GetString(method.Name)}";
    })];

    private static MetadataReader Reader(byte[] image) => new PEReader(System.Collections.Immutable.ImmutableArray.Create(image)).GetMetadataReader();

    /// <summary>An assembly of the runtime this test runs on, by its name.</summary>
    private static byte[] Framework(string name) => File.ReadAllBytes(((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator)
        .Single(path => Path.GetFileNameWithoutExtension(path) == name));

    /// <summary>A library named <paramref name="name"/> compiled in memory from <paramref name="code"/>, referencing those given.</summary>
    private static byte[] Compiled(string name, string code, params byte[][] references)
    {
        IEnumerable<MetadataReference> framework = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator)
            .Where(path => Path.GetFileName(path) is "System.Runtime.dll" or "System.Private.CoreLib.dll")
            .Select(path => MetadataReference.CreateFromFile(path));
        CSharpCompilation compilation = CSharpCompilation.Create(name, [CSharpSyntaxTree.ParseText(code)], [.. framework, .. references.Select(image => MetadataReference.CreateFromImage(image))],
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        MemoryStream built = new();
        EmitResult emitted = compilation.Emit(built);
        Assert.True(emitted.Success, string.Join('\n', emitted.Diagnostics));
        return built.ToArray();
    }
}
