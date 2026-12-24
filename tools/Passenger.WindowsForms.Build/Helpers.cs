using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;

namespace Passenger.WindowsForms.Build;

/// <summary>What Passenger.WindowsForms.dll stands in for, read from it: each of its methods marked [InsteadOf], by the call it is for
/// as <see cref="Members"/> writes it.</summary>
internal sealed class Helpers : IDisposable
{
    /// <summary>The assembly's name, by which one whose calls go there is known.</summary>
    public const string Assembly = "Passenger.WindowsForms", FileName = Assembly + ".dll";

    private const string Mark = "Passenger.WindowsForms.InsteadOfAttribute", Virtual = "IsVirtual";

    private readonly PEReader file;

    /// <summary>A method that stands in for a call: its name as written, and how its call may be told from others of the same member.</summary>
    internal sealed record Helper(string Written, string Type, string Member, MethodDefinitionHandle Method, bool MakesObject, bool IsVirtual);

    private Helpers(string path)
    {
        // Read whole: an app's build writes the file again while an edit to the running app still asks what is in it.
        file = new PEReader(new MemoryStream(File.ReadAllBytes(path)));
        Metadata = file.GetMetadataReader();
        Names names = new();
        Dictionary<string, Helper> found = new(StringComparer.Ordinal);
        foreach (MethodDefinitionHandle handle in Metadata.MethodDefinitions)
        {
            MethodDefinition method = Metadata.GetMethodDefinition(handle);
            foreach (CustomAttribute attribute in method.GetCustomAttributes().Select(Metadata.GetCustomAttribute).Where(IsMark))
            {
                CustomAttributeValue<string> said = attribute.DecodeValue(names);
                (string type, string member) = ((string)said.FixedArguments[0].Value!, (string)said.FixedArguments[1].Value!);
                MethodSignature<string> signature = method.DecodeSignature(names, null);
                (string home, string name) = (names.GetTypeFromDefinition(Metadata, method.GetDeclaringType(), 0), Metadata.GetString(method.Name));
                bool isVirtual = said.NamedArguments.Any(argument => argument is { Name: Virtual, Value: true });
                found[Members.Written(type, member, signature.ParameterTypes, isInstance: false)] =
                    new Helper(Members.Written(home, name, signature.ParameterTypes, isInstance: false), home, name, handle, member == Members.Constructor, isVirtual);
            }
        }
        InsteadOf = found.Count > 0 ? found : throw new EditException($"{path} stands in for nothing");
    }

    public MetadataReader Metadata { get; }

    public IReadOnlyDictionary<string, Helper> InsteadOf { get; }

    public static Helpers Of(string path) => new(path);

    public void Dispose() => file.Dispose();

    private bool IsMark(CustomAttribute attribute) =>
        attribute.Constructor.Kind == HandleKind.MethodDefinition && new Names().GetTypeFromDefinition(Metadata, Metadata.GetMethodDefinition((MethodDefinitionHandle)attribute.Constructor).GetDeclaringType(), 0) == Mark;

    /// <summary>The helper's number under each name an assembly has for one.</summary>
    public static Dictionary<string, int> NamedBy(MetadataReader metadata)
    {
        Dictionary<string, int> named = new(StringComparer.Ordinal);
        foreach (MemberReferenceHandle handle in metadata.MemberReferences)
        {
            if (metadata.GetMemberReference(handle).Parent is { Kind: HandleKind.TypeReference } parent && metadata.GetTypeReference((TypeReferenceHandle)parent).ResolutionScope is { Kind: HandleKind.AssemblyReference } scope
                && metadata.StringComparer.Equals(metadata.GetAssemblyReference((AssemblyReferenceHandle)scope).Name, Assembly) && Members.Of(metadata, handle) is { } member)
            {
                named[member] = MetadataTokens.GetToken(handle);
            }
        }
        return named;
    }

    /// <summary>Whether assembly's metadata has calls that go to the helpers.</summary>
    public static bool AreIn(MetadataReader metadata) => metadata.AssemblyReferences.Any(each => metadata.StringComparer.Equals(metadata.GetAssemblyReference(each).Name, Assembly));
}
