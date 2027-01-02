using System.Reflection.Metadata.Ecma335;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using Passenger.Core;

namespace Passenger.Profiler;

/// <summary>A method as its module's metadata declares it: its name, and its type's and its own type parameters' names, a
/// nested type's after those of the types around it.</summary>
public sealed record DeclaredMethod(string Name, IReadOnlyList<string> OfType, IReadOnlyList<string> OfMethod);

/// <summary>Profiled methods read from their modules, for what a trace leaves out: the type parameters it gives by number
/// alone, and which call of a stretch of code a caller was at. Each module is opened once, and let go with this.</summary>
internal sealed class DeclaredMethods : IDisposable
{
    private readonly Dictionary<string, PEReader?> opened = new(StringComparer.Ordinal);
    private readonly Dictionary<MethodCode, IReadOnlyList<(int Offset, string? Name)>> calls = [];

    /// <summary>The method a module's token names; null where the module is not on this machine or does not read.</summary>
    public DeclaredMethod? Of(MethodCode code)
    {
        if (ModuleOf(code) is not { } module)
        {
            return null;
        }
        try
        {
            MetadataReader reader = module.GetMetadataReader();
            MethodDefinition method = reader.GetMethodDefinition(MetadataTokens.MethodDefinitionHandle(code.Token & 0xFFFFFF));
            return new DeclaredMethod(reader.GetString(method.Name), Named(reader, reader.GetTypeDefinition(method.GetDeclaringType()).GetGenericParameters()),
                Named(reader, method.GetGenericParameters()));
        }
        catch (Exception unread) when (unread is BadImageFormatException or ArgumentOutOfRangeException)
        {
            // A module built since the trace may hold no such token.
            return null;
        }
    }

    /// <summary>Where in a caller's IL it called <paramref name="callee"/> (by name), in a stretch its map tells no closer, as
    /// optimized code's leaves a statement's call to the one before: the first call of it there, else the first of any, else
    /// where the stretch begins, as for a callee of no name (the runtime's own).</summary>
    public int CallIn(MethodCode caller, (int Il, int Next) stretch, string? callee)
    {
        if (callee is null)
        {
            return stretch.Il;
        }
        if (!calls.TryGetValue(caller, out IReadOnlyList<(int Offset, string? Name)>? made))
        {
            calls[caller] = made = CallsOf(caller);
        }
        int first = stretch.Il;
        bool any = false;
        foreach ((int offset, string? name) in made)
        {
            if (offset < stretch.Il || offset >= stretch.Next)
            {
                continue;
            }
            if (name == callee)
            {
                return offset;
            }
            (first, any) = any ? (first, true) : (offset, true);
        }
        return first;
    }

    private IReadOnlyList<(int Offset, string? Name)> CallsOf(MethodCode caller)
    {
        if (ModuleOf(caller) is not { } module)
        {
            return [];
        }
        try
        {
            MetadataReader reader = module.GetMetadataReader();
            MethodDefinition method = reader.GetMethodDefinition(MetadataTokens.MethodDefinitionHandle(caller.Token & 0xFFFFFF));
            return method.RelativeVirtualAddress == 0 ? []
                : [.. IlCalls.In(module.GetMethodBody(method.RelativeVirtualAddress).GetILBytes()).Select(call => (call.Offset, Called(reader, MetadataTokens.EntityHandle(call.Token))))];
        }
        catch (Exception unread) when (unread is BadImageFormatException or ArgumentException or InvalidOperationException)
        {
            // A module built since the trace may hold no such method.
            return [];
        }
    }

    private static string? Called(MetadataReader reader, EntityHandle method) => method.Kind switch
    {
        HandleKind.MethodDefinition => reader.GetString(reader.GetMethodDefinition((MethodDefinitionHandle)method).Name),
        HandleKind.MemberReference => reader.GetString(reader.GetMemberReference((MemberReferenceHandle)method).Name),
        HandleKind.MethodSpecification => Called(reader, reader.GetMethodSpecification((MethodSpecificationHandle)method).Method),
        _ => null,
    };

    private PEReader? ModuleOf(MethodCode code)
    {
        if ((code.Token >>> 24) != 0x06)
        {
            return null;
        }
        if (!opened.TryGetValue(code.ModuleFile, out PEReader? module))
        {
            opened[code.ModuleFile] = module = Open(code.ModuleFile);
        }
        return module;
    }

    public void Dispose()
    {
        foreach (PEReader? module in opened.Values)
        {
            module?.Dispose();
        }
        opened.Clear();
    }

    private static string[] Named(MetadataReader reader, GenericParameterHandleCollection parameters) =>
        [.. parameters.Select(p => reader.GetString(reader.GetGenericParameter(p).Name))];

    private static PEReader? Open(string named)
    {
        if (MethodSources.OnDisk(named) is not { } module)
        {
            return null;
        }
        PEReader? image = null;
        try
        {
            image = new PEReader(File.OpenRead(module));
            if (image.HasMetadata)
            {
                return image;
            }
        }
        catch (Exception unread) when (unread is IOException or UnauthorizedAccessException or BadImageFormatException or InvalidOperationException)
        {
        }
        image?.Dispose();
        return null;
    }
}
