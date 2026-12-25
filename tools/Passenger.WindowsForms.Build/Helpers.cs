using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;

namespace Passenger.WindowsForms.Build;

/// <summary>What Passenger.WindowsForms.dll and the assemblies that go with it for some apps alone stand in for, read from them: each of their methods marked
/// [InsteadOf], by the call it is for as <see cref="Members"/> writes it.</summary>
internal sealed class Helpers : IDisposable
{
    /// <summary>The assembly's name, by which one whose calls go there is known; another of its kind has a name that goes on from it (Passenger.WindowsForms.SqlServer).</summary>
    public const string Assembly = "Passenger.WindowsForms", FileName = Assembly + ".dll";

    /// <summary>What stands between the paths of several.</summary>
    public const char Between = ';';

    private const string Mark = "Passenger.WindowsForms.InsteadOfAttribute", Virtual = "IsVirtual";

    private readonly List<Home> homes = [];
    private readonly Dictionary<string, Helper> found = new(StringComparer.Ordinal);

    /// <summary>An assembly of helpers, its names and its version.</summary>
    internal sealed record Home(PEReader File, MetadataReader Metadata, string Name, Version Version);

    /// <summary>A method that stands in for a call: the assembly it is in, its name as written, and how its call may be told from others of the same member.</summary>
    internal sealed record Helper(Home In, string Written, string Type, string Member, MethodDefinitionHandle Method, bool MakesObject, bool IsVirtual);

    private Helpers(IEnumerable<string> paths)
    {
        try
        {
            foreach (string path in paths)
            {
                Read(path);
            }
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    private void Read(string path)
    {
        // Read whole: an app's build writes the file again while an edit to the running app still asks what is in it.
        PEReader file = new(new MemoryStream(File.ReadAllBytes(path)));
        MetadataReader metadata = file.GetMetadataReader();
        Home home = new(file, metadata, metadata.GetString(metadata.GetAssemblyDefinition().Name), metadata.GetAssemblyDefinition().Version);
        homes.Add(home);
        Names names = new();
        int before = found.Count;
        foreach (MethodDefinitionHandle handle in metadata.MethodDefinitions)
        {
            MethodDefinition method = metadata.GetMethodDefinition(handle);
            foreach (CustomAttribute attribute in method.GetCustomAttributes().Select(metadata.GetCustomAttribute).Where(each => IsMark(metadata, each)))
            {
                CustomAttributeValue<string> said = attribute.DecodeValue(names);
                (string type, string member) = ((string)said.FixedArguments[0].Value!, (string)said.FixedArguments[1].Value!);
                MethodSignature<string> signature = method.DecodeSignature(names, null);
                (string holder, string name) = (names.GetTypeFromDefinition(metadata, method.GetDeclaringType(), 0), metadata.GetString(method.Name));
                bool isVirtual = said.NamedArguments.Any(argument => argument is { Name: Virtual, Value: true });
                string instead = Members.Written(type, member, signature.ParameterTypes, isInstance: false);
                Helper helper = new(home, Members.Written(holder, name, signature.ParameterTypes, isInstance: false), holder, name, handle, member == Members.Constructor, isVirtual);
                if (!found.TryAdd(instead, helper))
                {
                    throw new EditException($"{instead} has two helpers, {found[instead].Written} of {found[instead].In.Name} and {helper.Written} of {home.Name}");
                }
            }
        }
        if (found.Count == before)
        {
            throw new EditException($"{path} stands in for nothing");
        }
    }

    /// <summary>The assembly every app's own start goes to.</summary>
    public Home First => homes[0];

    public IReadOnlyDictionary<string, Helper> InsteadOf => found;

    /// <summary>The helpers of one file, or of several with a sign between their paths, Passenger.WindowsForms.dll's first.</summary>
    public static Helpers Of(string paths) => new(paths.Split(Between, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));

    public void Dispose() => homes.ForEach(home => home.File.Dispose());

    /// <summary>Whether an attribute is the mark, of the assembly's own or as another names it.</summary>
    private static bool IsMark(MetadataReader metadata, CustomAttribute attribute) => attribute.Constructor.Kind == HandleKind.MethodDefinition
        ? new Names().GetTypeFromDefinition(metadata, metadata.GetMethodDefinition((MethodDefinitionHandle)attribute.Constructor).GetDeclaringType(), 0) == Mark : Members.TypeOf(metadata, attribute) == Mark;

    private static bool IsOne(string assembly) => assembly == Assembly || assembly.StartsWith(Assembly + ".", StringComparison.Ordinal);

    /// <summary>The helper's number under each name an assembly has for one.</summary>
    public static Dictionary<string, int> NamedBy(MetadataReader metadata)
    {
        Dictionary<string, int> named = new(StringComparer.Ordinal);
        foreach (MemberReferenceHandle handle in metadata.MemberReferences)
        {
            if (metadata.GetMemberReference(handle).Parent is { Kind: HandleKind.TypeReference } parent && metadata.GetTypeReference((TypeReferenceHandle)parent).ResolutionScope is { Kind: HandleKind.AssemblyReference } scope
                && IsOne(metadata.GetString(metadata.GetAssemblyReference((AssemblyReferenceHandle)scope).Name)) && Members.Of(metadata, handle) is { } member)
            {
                named[member] = MetadataTokens.GetToken(handle);
            }
        }
        return named;
    }

    /// <summary>The assemblies of helpers an assembly's metadata has calls that go to.</summary>
    public static IEnumerable<string> In(MetadataReader metadata) => metadata.AssemblyReferences.Select(each => metadata.GetString(metadata.GetAssemblyReference(each).Name)).Where(IsOne);

    public static bool AreIn(MetadataReader metadata) => In(metadata).Any();
}
