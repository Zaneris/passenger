using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;

namespace Passenger.Profiler;

/// <summary>A method as its module's metadata declares it: its name, and its type's and its own type parameters' names, a
/// nested type's after those of the types around it.</summary>
public sealed record DeclaredMethod(string Name, IReadOnlyList<string> OfType, IReadOnlyList<string> OfMethod);

/// <summary>Profiled methods read from their modules' metadata, for the type parameters a trace gives by number alone. Each
/// module is opened once, and let go with this.</summary>
internal sealed class DeclaredMethods : IDisposable
{
    private readonly Dictionary<string, PEReader?> opened = new(StringComparer.Ordinal);

    /// <summary>The method a module's token names; null where the module is not on this machine or does not read.</summary>
    public DeclaredMethod? Of(MethodCode code)
    {
        if ((code.Token >>> 24) != 0x06)
        {
            return null;
        }
        if (!opened.TryGetValue(code.ModuleFile, out PEReader? module))
        {
            opened[code.ModuleFile] = module = Open(code.ModuleFile);
        }
        if (module is null)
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
