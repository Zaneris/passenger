using System.Diagnostics;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;
using Passenger.App;
using Passenger.Core;
using Passenger.Host;
using Passenger.Workspace;

namespace Passenger.Tests;

/// <summary>The project host with the MSBuild of an old .NET SDK, which a folder's global.json may pin: it is compiled
/// against a newer one, so what it calls is held to the oldest it loads, and an SDK older than that is refused in words.</summary>
[Collection(Beside.Name)]
public sealed class HostMSBuildTests
{
    /// <summary>Where the members only a newer MSBuild has are named, each in a method run only where they are.</summary>
    private const string Newer = "SaidByNewer";

    [Fact]
    public void The_host_calls_nothing_the_oldest_MSBuild_it_loads_lacks_but_where_it_asks_first()
    {
        string version = AvaloniaApp.Metadata("OldestMSBuildVersion");
        Dictionary<string, HashSet<string>> has = new(StringComparer.Ordinal);
        foreach ((string package, string built) in new[] { ("microsoft.build", "lib/netcoreapp2.1"), ("microsoft.build.framework", "lib/netstandard2.0") })
        {
            Declared(Path.Combine(AvaloniaApp.Metadata("NuGetPackageRoot"), package, version, built), has);
        }
        List<string> lacking = [];
        int called = 0;
        using PEReader pe = new(File.OpenRead(ProjectHost.Assembly));
        MetadataReader host = pe.GetMetadataReader();
        foreach (MethodDefinitionHandle handle in host.MethodDefinitions)
        {
            MethodDefinition method = host.GetMethodDefinition(handle);
            string home = host.GetString(host.GetTypeDefinition(method.GetDeclaringType()).Name);
            if (method.RelativeVirtualAddress == 0 || home == Newer)
            {
                continue;
            }
            foreach ((string type, string member) in Called(host, pe.GetMethodBody(method.RelativeVirtualAddress).GetILReader()))
            {
                called++;
                if (!has.TryGetValue(type, out HashSet<string>? members) || !members.Contains(member))
                {
                    lacking.Add($"{home}.{host.GetString(method.Name)}: {type}.{member}");
                }
            }
        }
        Assert.True(called > 100, $"Only {called} calls of MSBuild were read in the project host, so this holds nothing");
        Assert.True(lacking.Count == 0, $"With MSBuild {version} (the .NET SDK {HostWords.LeastSdk}'s) the project host fails where it calls what that MSBuild lacks, and every project with it. "
            + $"Name such members in {Newer} alone, asked for first:\n{string.Join("\n", lacking.Distinct())}");
    }

    [Fact]
    public async Task An_SDK_whose_MSBuild_is_too_old_is_refused_at_once_naming_it_and_the_oldest_that_is_not()
    {
        string sdk = TestFolders.Create("old-sdk-");
        try
        {
            TestFolders.Write(sdk, "Microsoft.Build.dll", string.Empty);
            TestFolders.Write(sdk, ".version", "a04f2c8b2a\n2.1.202\nosx-x64\n");
            ProcessStartInfo start = ChildProcesses.HelperCommand(ProjectHost.Assembly, ["--folder", sdk, "--sdk", sdk]);
            ChildResult said = await ChildProcesses.RunAsync(start, cancel: TestContext.Current.CancellationToken);
            MissingSdk missing = MissingSdk.From(said.Output);
            Assert.True(missing.TooOld == "2.1.202", $"The project host given a .NET SDK 2.1.202 did not say it is too old: {said.Output} {said.Error}");
            Assert.Equal(Refusals.SdkOlderThanRead("2.1.202", HostWords.LeastSdk).Shown, Refusals.NoSdk(missing, sdk).Shown);
        }
        finally
        {
            TestFolders.Delete(sdk);
        }
    }

    /// <summary>Each member of MSBuild's that a method's code names, by its type's name and its own with how many parameters
    /// it takes.</summary>
    private static IEnumerable<(string Type, string Member)> Called(MetadataReader host, BlobReader il)
    {
        List<(string, string)> called = [];
        while (il.RemainingBytes > 0)
        {
            int code = il.ReadByte();
            code = code == 0xFE ? 0xFE00 | il.ReadByte() : code;
            // call, callvirt, newobj, ldftn, ldvirtftn and the fields' five.
            if (code is not (0x28 or 0x6F or 0x73 or 0xFE06 or 0xFE07 or 0x7B or 0x7C or 0x7D or 0x7E or 0x80))
            {
                // Read first: a switch's count moves the reader itself.
                int operand = DroppedTasks.OperandSize(ref il, code);
                il.Offset += operand;
                continue;
            }
            EntityHandle named = MetadataTokens.EntityHandle(il.ReadInt32());
            if (named.Kind == HandleKind.MethodSpecification)
            {
                named = host.GetMethodSpecification((MethodSpecificationHandle)named).Method;
            }
            if (named.Kind != HandleKind.MemberReference)
            {
                continue;
            }
            MemberReference member = host.GetMemberReference((MemberReferenceHandle)named);
            if (member.Parent.Kind == HandleKind.TypeReference && host.GetTypeReference((TypeReferenceHandle)member.Parent) is var type && OfMSBuild(host, type))
            {
                called.Add((FullName(host, type.Namespace, type.Name), Named(host, member.Name, host.GetBlobReader(member.Signature))));
            }
        }
        return called;
    }

    private static bool OfMSBuild(MetadataReader host, TypeReference type) => type.ResolutionScope.Kind switch
    {
        HandleKind.TypeReference => OfMSBuild(host, host.GetTypeReference((TypeReferenceHandle)type.ResolutionScope)),
        HandleKind.AssemblyReference => host.GetString(host.GetAssemblyReference((AssemblyReferenceHandle)type.ResolutionScope).Name) is "Microsoft.Build" or "Microsoft.Build.Framework",
        _ => false,
    };

    /// <summary>A member by its name and, a method, how many parameters it takes.</summary>
    private static string Named(MetadataReader metadata, StringHandle name, BlobReader signature)
    {
        SignatureHeader header = signature.ReadSignatureHeader();
        if (header.Kind != SignatureKind.Method)
        {
            return metadata.GetString(name);
        }
        if (header.IsGeneric)
        {
            signature.ReadCompressedInteger();
        }
        return $"{metadata.GetString(name)}({signature.ReadCompressedInteger()})";
    }

    /// <summary>A type's name with its namespace; one nested in another has none, so it is known by its own name.</summary>
    private static string FullName(MetadataReader metadata, StringHandle space, StringHandle name) => $"{metadata.GetString(space)}.{metadata.GetString(name)}";

    /// <summary>What the assemblies of a folder declare, each type's members by its name, those of the types it derives from
    /// among them, as a call names the type it was compiled against.</summary>
    private static void Declared(string folder, Dictionary<string, HashSet<string>> has)
    {
        Dictionary<string, string> bases = new(StringComparer.Ordinal);
        foreach (string assembly in Directory.GetFiles(folder, "*.dll"))
        {
            using PEReader pe = new(File.OpenRead(assembly));
            MetadataReader read = pe.GetMetadataReader();
            foreach (TypeDefinition type in read.TypeDefinitions.Select(read.GetTypeDefinition))
            {
                string name = FullName(read, type.Namespace, type.Name);
                HashSet<string> members = has.TryGetValue(name, out HashSet<string>? known) ? known : has[name] = new(StringComparer.Ordinal);
                members.UnionWith(type.GetMethods().Select(read.GetMethodDefinition).Select(m => Named(read, m.Name, read.GetBlobReader(m.Signature))));
                members.UnionWith(type.GetFields().Select(read.GetFieldDefinition).Select(f => read.GetString(f.Name)));
                // An interface derives from nothing, a handle of a kind all the same.
                string? from = type.BaseType.IsNil ? null : type.BaseType.Kind switch
                {
                    HandleKind.TypeDefinition when read.GetTypeDefinition((TypeDefinitionHandle)type.BaseType) is var defined => FullName(read, defined.Namespace, defined.Name),
                    HandleKind.TypeReference when read.GetTypeReference((TypeReferenceHandle)type.BaseType) is var named => FullName(read, named.Namespace, named.Name),
                    _ => null,
                };
                if (from is not null)
                {
                    bases[name] = from;
                }
            }
        }
        foreach (string name in has.Keys)
        {
            // Nested types of one name may each derive from the other's: every base is taken once.
            HashSet<string> taken = new(StringComparer.Ordinal) { name };
            for (string? from = bases.GetValueOrDefault(name); from is not null && taken.Add(from) && has.TryGetValue(from, out HashSet<string>? inherited); from = bases.GetValueOrDefault(from))
            {
                has[name].UnionWith(inherited);
            }
        }
    }
}
