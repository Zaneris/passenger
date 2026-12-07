using System.Collections.Frozen;
using System.Collections.Immutable;
using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;

namespace Passenger.Debugger.Recorder;

/// <summary>The library methods a program's main loop calls once a turn, which a recording hooks beside the person's own
/// code, each call recorded only where the person's code made it (<see cref="Core.RecorderLayout.PlanFlags.Turn"/>), so a
/// loop that calls none of the person's code still leaves a moment each turn. Each is named by the assembly declaring its
/// type, the type and the method (every public overload), with the pattern it marks; it is hooked where that type declares
/// it, where a type it derives from does, and where a type deriving from it or implementing it overrides it, whatever order
/// the modules load in. MonoGame, FNA, Godot and Stride call the person's own Update each turn, recorded already.</summary>
internal sealed class LoopTurns
{
    /// <summary>A method marking a loop's turn: the assembly declaring its type, the type (a nested one's after a '+', a
    /// generic one's with its arity), the method, and the loop it marks.</summary>
    internal sealed record Turn(string Assembly, string Type, string Method, string Pattern);

    private const string Cli = "A CLI's, a REPL's or a menu's loop reads its next line or key.";
    private const string Paced = "A console game's or a poller's loop waits out its turn, or asks whether a key came.";
    private const string Worker = "A worker's or a service's loop waits for its next tick or its next item.";
    private const string Server = "A server's loop waits for its next connection or request.";
    private const string Raylib = "A Raylib-cs game's loop asks whether to go on, then ends its frame.";
    private const string Sfml = "An SFML.Net game's loop takes its window's events, then shows its frame.";
    private const string OpenTk = "An OpenTK loop written by hand takes its window's events, then swaps its frame in.";
    private const string Silk = "A Silk.NET loop written by hand takes its window's events, then swaps its frame in.";

    /// <summary>The list. The Raylib-cs, SFML.Net, OpenTK and Silk.NET rows are held by no test, which would need their
    /// packages and a window: Raylib-cs 7.0.2's are as its README calls them, SFML.Net's as its 2.x programs call them (3.0's
    /// read nowhere without its package; a base declaring them is found either way), OpenTK 4.9.4's and Silk.NET 2.22's as
    /// they declare them. A binding declared with no body of its own (an extern P/Invoke) runs no hook, which only a run with
    /// its package would show.</summary>
    public static ImmutableArray<Turn> All { get; } =
    [
        new("System.Console", "System.Console", "ReadLine", Cli),
        new("System.Console", "System.Console", "ReadKey", Cli),
        new("System.Private.CoreLib", "System.IO.TextReader", "ReadLine", Cli),
        new("System.Private.CoreLib", "System.Threading.Thread", "Sleep", Paced),
        new("System.Private.CoreLib", "System.Threading.Tasks.Task", "Delay", Paced + " " + Worker),
        new("System.Console", "System.Console", "get_KeyAvailable", Paced),
        new("System.Private.CoreLib", "System.Threading.PeriodicTimer", "WaitForNextTickAsync", Worker),
        new("System.Threading.Channels", "System.Threading.Channels.ChannelReader`1", "ReadAsync", Worker),
        new("System.Net.Sockets", "System.Net.Sockets.TcpListener", "AcceptTcpClientAsync", Server),
        new("System.Net.Sockets", "System.Net.Sockets.Socket", "AcceptAsync", Server),
        new("System.Net.HttpListener", "System.Net.HttpListener", "GetContextAsync", Server),
        new("Raylib-cs", "Raylib_cs.Raylib", "WindowShouldClose", Raylib),
        new("Raylib-cs", "Raylib_cs.Raylib", "EndDrawing", Raylib),
        new("SFML.Graphics", "SFML.Graphics.RenderWindow", "DispatchEvents", Sfml),
        new("SFML.Graphics", "SFML.Graphics.RenderWindow", "Display", Sfml),
        new("OpenTK.Windowing.Desktop", "OpenTK.Windowing.Desktop.NativeWindow", "ProcessEvents", OpenTk),
        new("OpenTK.Windowing.Desktop", "OpenTK.Windowing.Desktop.NativeWindow", "ProcessWindowEvents", OpenTk),
        new("OpenTK.Windowing.Desktop", "OpenTK.Windowing.Desktop.GameWindow", "SwapBuffers", OpenTk),
        new("OpenTK.Windowing.Desktop", "OpenTK.Windowing.Desktop.IGLFWGraphicsContext", "SwapBuffers", OpenTk),
        new("Silk.NET.Windowing.Common", "Silk.NET.Windowing.IView", "DoEvents", Silk),
        new("Silk.NET.Core", "Silk.NET.Core.Contexts.IGLContext", "SwapBuffers", Silk),
    ];

    /// <summary>The types at the root of a class's bases, where a walk up a turn's type stops.</summary>
    private static readonly FrozenSet<string> Roots = FrozenSet.Create(StringComparer.Ordinal, "System.Object", "System.ValueType", "System.MarshalByRefObject");

    /// <summary>For each turn, the types deriving from or implementing its type, its own first, and those its type derives
    /// from, as the modules read so far name them.</summary>
    private readonly Dictionary<Turn, (HashSet<string> Derived, HashSet<string> Bases)> known = All.ToDictionary(turn => turn, turn => (new HashSet<string>(StringComparer.Ordinal) { turn.Type }, new HashSet<string>(StringComparer.Ordinal)));

    /// <summary>The methods of a module that mark a loop's turn, by token, each with its turn, its types taken in as each
    /// turn's bases and deriving types; whether it took in a type no module read before named, so a module read before may
    /// hold more of them now.</summary>
    public (Dictionary<int, Turn> Methods, bool Learned) In(MetadataReader reader)
    {
        string? assembly = reader.IsAssembly ? reader.GetString(reader.GetAssemblyDefinition().Name) : null;
        List<(TypeDefinitionHandle Handle, string Name, string? Base, string[] Interfaces)> types = [];
        foreach (TypeDefinitionHandle handle in reader.TypeDefinitions)
        {
            TypeDefinition type = reader.GetTypeDefinition(handle);
            string[] interfaces = [.. type.GetInterfaceImplementations().Select(implemented => NameOf(reader, reader.GetInterfaceImplementation(implemented).Interface)).OfType<string>()];
            types.Add((handle, MetadataTypeNames.Of(reader, handle), type.BaseType.IsNil ? null : NameOf(reader, type.BaseType), interfaces));
        }
        Dictionary<int, Turn> methods = [];
        bool learned = false;
        foreach (Turn turn in All)
        {
            (HashSet<string> derived, HashSet<string> bases) = known[turn];
            // Until no type of the module is taken in anew, as a type may come before the one it derives from.
            for (bool more = true; more;)
            {
                more = false;
                foreach ((TypeDefinitionHandle handle, string name, string? baseName, string[] interfaces) in types)
                {
                    bool declares = name == turn.Type && assembly == turn.Assembly || bases.Contains(name);
                    bool overrides = !declares && (baseName is not null && derived.Contains(baseName) || interfaces.Any(derived.Contains));
                    if (declares && baseName is not null && !Roots.Contains(baseName) && bases.Add(baseName))
                    {
                        (more, learned) = (true, true);
                    }
                    if (overrides && derived.Add(name))
                    {
                        (more, learned) = (true, true);
                    }
                    if (declares || overrides)
                    {
                        Take(reader, handle, turn, overriding: overrides, methods);
                    }
                }
            }
        }
        return (methods, learned);
    }

    /// <summary>The type's methods of the turn's name, into <paramref name="methods"/>: every public one where the type
    /// declares the turn or a base of it, else every public virtual one, the overrides.</summary>
    private static void Take(MetadataReader reader, TypeDefinitionHandle handle, Turn turn, bool overriding, Dictionary<int, Turn> methods)
    {
        foreach (MethodDefinitionHandle method in reader.GetTypeDefinition(handle).GetMethods())
        {
            MethodDefinition definition = reader.GetMethodDefinition(method);
            MethodAttributes attributes = definition.Attributes;
            if ((attributes & MethodAttributes.MemberAccessMask) == MethodAttributes.Public && (!overriding || (attributes & MethodAttributes.Virtual) != 0)
                && (attributes & MethodAttributes.Abstract) == 0 && reader.StringComparer.Equals(definition.Name, turn.Method))
            {
                methods.TryAdd(MetadataTokens.GetToken(method), turn);
            }
        }
    }

    /// <summary>The name a type's base or interface is known by, a generic one's without its type arguments; null for none, or
    /// one whose signature cannot be read.</summary>
    private static string? NameOf(MetadataReader reader, EntityHandle handle)
    {
        switch (handle.Kind)
        {
            case HandleKind.TypeDefinition:
                return MetadataTypeNames.Of(reader, (TypeDefinitionHandle)handle);
            case HandleKind.TypeReference:
                return MetadataTypeNames.Of(reader, (TypeReferenceHandle)handle);
            case HandleKind.TypeSpecification:
                try
                {
                    string spec = reader.GetTypeSpecification((TypeSpecificationHandle)handle).DecodeSignature(SignatureKeyProvider.Instance, null);
                    return spec.IndexOf('<', StringComparison.Ordinal) is int open and > 0 ? spec[..open] : null;
                }
                catch (BadImageFormatException)
                {
                    return null;
                }
            default:
                return null;
        }
    }

    /// <summary>A turn's type as a moment names it: its last name, without a namespace, the type it is nested in or its arity.</summary>
    public static string ShortName(Turn turn) =>
        MetadataTypeNames.WithoutArity(turn.Type[(turn.Type.LastIndexOfAny(['.', '+']) + 1)..]);
}
