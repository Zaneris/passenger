using System.Diagnostics;
using System.Globalization;
using System.Reflection.PortableExecutable;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Mono.Cecil;
using Mono.Cecil.Cil;

namespace Passenger.RoslynPatch;

/// <summary>Writes Roslyn's server's Microsoft.CodeAnalysis.LanguageServer.dll (MIT) again without Visual Studio Telemetry's
/// session, which a server makes and starts from its Main whatever <c>--telemetryLevel</c> says, and whose start loads an
/// assembly left out of roslyn/ (#234): <c>LanguageServerTelemetry.CreateSession</c> returns null at once, as it does when
/// the server has no telemetry level, which every caller takes; and with its own programs held (<see cref="LooseFiles"/>).
/// It is written as IL alone, so the runtime compiles each method as patched rather than running its ReadyToRun code. The
/// build fails, naming why, when a method is no longer the session's one way in, or when another of the server's assemblies makes or starts a session; and, given
/// assemblies carried beside the server after <c>--carried</c>, when one of them no longer fits the server's (<see cref="Carried"/>),
/// whose .deps.json it writes beside the assembly with them in it. Its <c>never-spoken</c> names, one a line, the cultures
/// of the server's words no language Passenger carries has it speak (<see cref="Lsp.ServerLocales.NeverSpoken"/>). Its
/// <c>sql-client</c> writes SQL Server's older client for T4 templates (<see cref="SqlClientPatch"/>).</summary>
public static class Program
{
    public static int Main(string[] args)
    {
        if (args is ["never-spoken", { } server, { } written, .. string[] languages])
        {
            CultureInfo[] passengers = [.. languages.Select(CultureInfo.GetCultureInfo)];
            string whole = $"{written}.{Guid.NewGuid():N}.tmp";
            File.WriteAllLines(whole, Lsp.ServerLocales.NeverSpoken(passengers, Lsp.ServerLocales.CarriedIn(server)));
            File.Move(whole, written, overwrite: true);
            return 0;
        }
        if (args.Length < 2)
        {
            Console.Error.WriteLine("Passenger.RoslynPatch : error PRP0001: takes the server's assembly, the file to write, the assemblies left out of the server, then --carried and those carried beside it");
            return 1;
        }
        int carried = Array.IndexOf(args, "--carried");
        try
        {
            if (args is ["sql-client", { } client, { } output])
            {
                SqlClientPatch.Write(client, output);
                return 0;
            }
            Patch.Write(args[0], args[1], carried < 0 ? args[2..] : args[2..carried]);
            string folder = Path.GetDirectoryName(Path.GetFullPath(args[0]))!;
            string[] beside = carried < 0 ? [] : args[(carried + 1)..];
            Carried.Check(folder, beside);
            Carried.WriteDependencies(folder, Path.GetDirectoryName(Path.GetFullPath(args[1]))!, beside);
            return 0;
        }
        catch (PatchException e)
        {
            // MSBuild's own form, so the build fails with the line as an error.
            Console.Error.WriteLine($"Passenger.RoslynPatch : error PRP0002: {e.Message}");
            return 1;
        }
    }
}

/// <summary>Why the server could not be written without the session.</summary>
public sealed class PatchException(string message) : Exception(message);

public static class Patch
{
    public const string TelemetryType = "Microsoft.CodeAnalysis.LanguageServer.Telemetry.LanguageServerTelemetry";

    /// <summary>Writes the server's assembly to <paramref name="output"/> without the session, once no other method in the
    /// server's folder but those it leaves out makes or starts one; a file in place there is replaced whole.</summary>
    public static void Write(string server, string output, IReadOnlyCollection<string> leftOut)
    {
        if (!File.Exists(server))
        {
            throw new PatchException($"{server} is not there: the server's package has changed its layout");
        }
        string folder = Path.GetDirectoryName(Path.GetFullPath(server))!;
        Starts.Check(folder, leftOut);
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(output))!);
        string written = $"{output}.{Guid.NewGuid():N}.tmp";
        try
        {
            using (DefaultAssemblyResolver resolver = new())
            {
                resolver.AddSearchDirectory(folder);
                using ModuleDefinition module = ModuleDefinition.ReadModule(server,
                    new ReaderParameters { ReadingMode = ReadingMode.Immediate, InMemory = true, AssemblyResolver = resolver });
                CutOff(module, server);
                LooseFiles.Hold(module, server);
                module.Write(written);
            }
            Verify(written, server);
            File.Move(written, output, overwrite: true);
        }
        finally
        {
            File.Delete(written);
        }
    }

    /// <summary>CreateSession returning null at once, once it is still the one caller of InitializeSession, which makes,
    /// sets and starts the session; and the module IL alone, for any processor, its strong name no longer signed.</summary>
    private static void CutOff(ModuleDefinition module, string server)
    {
        MethodDefinition create = Create(module, server);
        MethodDefinition[] initialize = [.. create.DeclaringType.Methods.Where(method => method.Name == "InitializeSession")];
        if (initialize.Length != 1 || !Calls(create, initialize[0]))
        {
            throw new PatchException($"{TelemetryType}.CreateSession in {server} no longer makes the session through one InitializeSession: read it again at the package's commit");
        }
        foreach (MethodDefinition other in module.GetTypes().SelectMany(type => type.Methods).Where(method => method != create && Calls(method, initialize[0])))
        {
            throw new PatchException($"{other.FullName} in {server} calls {TelemetryType}.InitializeSession, which makes and starts the session, as CreateSession does: cut that off too");
        }
        create.Body = new MethodBody(create);
        ILProcessor il = create.Body.GetILProcessor();
        il.Emit(OpCodes.Ldnull);
        il.Emit(OpCodes.Ret);
        module.Attributes = (module.Attributes & ~(ModuleAttributes.ILLibrary | ModuleAttributes.StrongNameSigned | ModuleAttributes.Required32Bit
            | ModuleAttributes.Preferred32Bit)) | ModuleAttributes.ILOnly;
        module.Architecture = TargetArchitecture.I386;
    }

    /// <summary>The static CreateSession that returns the server's telemetry, the one there is.</summary>
    private static MethodDefinition Create(ModuleDefinition module, string server)
    {
        TypeDefinition type = module.GetType(TelemetryType) ?? throw new PatchException($"{server} has no {TelemetryType}: read the server's start again at the package's commit");
        MethodDefinition[] create = [.. type.Methods.Where(method => method.Name == "CreateSession" && method.IsStatic && method.ReturnType.FullName == TelemetryType)];
        return create.Length == 1 ? create[0] : throw new PatchException($"{TelemetryType} in {server} has {create.Length} static CreateSession methods returning it, where it had one: read it again at the package's commit");
    }

    private static bool Calls(MethodDefinition method, MethodDefinition called) =>
        method.HasBody && method.Body.Instructions.Any(instruction => instruction.Operand == called);

    /// <summary>Fails unless the file written is IL alone, with no ReadyToRun code, and CreateSession returns null at once.</summary>
    private static void Verify(string written, string server)
    {
        using (FileStream stream = File.OpenRead(written))
        using (PEReader pe = new(stream))
        {
            CorHeader cor = pe.PEHeaders.CorHeader ?? throw new PatchException($"{server} was written as no .NET assembly");
            if ((cor.Flags & CorFlags.ILOnly) == 0 || (cor.Flags & CorFlags.ILLibrary) != 0 || cor.ManagedNativeHeaderDirectory.Size != 0)
            {
                throw new PatchException($"{server} was written with its ReadyToRun code, which the runtime would run in place of the patch");
            }
        }
        using ModuleDefinition module = ModuleDefinition.ReadModule(written, new ReaderParameters { InMemory = true });
        if (Create(module, server).Body.Instructions is not [{ OpCode.Code: Code.Ldnull }, { OpCode.Code: Code.Ret }])
        {
            throw new PatchException($"{server} was written with CreateSession doing more than returning null");
        }
        LooseFiles.Verify(module, server);
    }
}

/// <summary>Every call that makes or starts a Visual Studio Telemetry session across the server's assemblies, reading the
/// default session included, which makes one where none is set.</summary>
public static partial class Starts
{
    private const string Telemetry = "Microsoft.VisualStudio.Telemetry";

    private static readonly HashSet<string> Starting = new(StringComparer.Ordinal)
    {
        "TelemetrySession::.ctor", "TelemetrySession::Create", "TelemetrySession::Start", "TelemetryService::get_DefaultSession",
        "TelemetryService::SetDefaultSession", "TelemetryService::TrySetDefaultSession", "TelemetryService::CreateAndGetDefaultSession",
    };

    /// <summary>The methods that may, by file and by the source's name: any other fails the build.</summary>
    private static readonly HashSet<string> Known = new(StringComparer.Ordinal)
    {
        // Called by CreateSession alone, which the patch cuts off.
        $"Microsoft.CodeAnalysis.LanguageServer.dll: {Patch.TelemetryType}::InitializeSession",
        // A brokered service of Visual Studio's ServiceHub host, which the server never runs.
        "Microsoft.CodeAnalysis.Remote.ServiceHub.dll: Microsoft.CodeAnalysis.Remote.RemoteProcessTelemetryService::InitializeTelemetrySessionAsync",
        // Razor's telemetry reporter, which reads the default session and so makes one that nothing starts.
        "Microsoft.CodeAnalysis.Remote.Razor.dll: Microsoft.CodeAnalysis.Remote.Razor.Telemetry.OutOfProcessTelemetryReporter::.ctor",
    };

    /// <summary>Fails unless every method that makes or starts a session, in the folder's assemblies but those left out, is
    /// one of <see cref="Known"/>.</summary>
    public static void Check(string folder, IReadOnlyCollection<string> leftOut)
    {
        foreach (string path in Directory.EnumerateFiles(folder, "*.dll", SearchOption.AllDirectories).Order(StringComparer.Ordinal))
        {
            string name = Path.GetFileNameWithoutExtension(path);
            if (name.EndsWith(".resources", StringComparison.Ordinal) || leftOut.Contains(name, StringComparer.Ordinal))
            {
                continue;
            }
            ModuleDefinition module;
            try
            {
                module = ModuleDefinition.ReadModule(path, new ReaderParameters { InMemory = true });
            }
            catch (BadImageFormatException)
            {
                // A native library, no assembly.
                continue;
            }
            using (module)
            {
                if (module.AssemblyReferences.Any(reference => reference.Name == Telemetry))
                {
                    Check(module, Path.GetRelativePath(folder, path).Replace('\\', '/'));
                }
            }
        }
    }

    private static void Check(ModuleDefinition module, string file)
    {
        foreach (MethodDefinition method in module.GetTypes().SelectMany(type => type.Methods).Where(method => method.HasBody))
        {
            foreach (Instruction instruction in method.Body.Instructions)
            {
                if (instruction.Operand is MethodReference called && called.DeclaringType.Namespace == Telemetry
                    && Starting.Contains($"{called.DeclaringType.Name}::{called.Name}") && !Known.Contains($"{file}: {SourceName(method)}"))
                {
                    throw new PatchException($"{file}: {method.FullName} makes or starts a Visual Studio Telemetry session ({called.FullName}), which Passenger cuts off: find whether the server runs it, and cut it off too");
                }
            }
        }
    }

    /// <summary>A method as its source names it: a lambda's, a local function's or an async or iterator method's code,
    /// which the compiler puts in a method or nested type named after it, as the method it is written in.</summary>
    private static string SourceName(MethodDefinition method)
    {
        List<string> generated = [method.Name];
        TypeDefinition type = method.DeclaringType;
        while (type.Name.StartsWith('<') && type.DeclaringType is { } outer)
        {
            generated.Insert(0, type.Name);
            type = outer;
        }
        string source = generated.Select(name => Written().Match(name)).FirstOrDefault(match => match.Success)?.Groups[1].Value ?? generated[^1];
        return $"{type.FullName}::{source}";
    }

    [GeneratedRegex(@"^<+([^<>]+)>")]
    private static partial Regex Written();
}

/// <summary>Assemblies carried beside the server's from another build of Roslyn (its Visual Basic), checked against the
/// server's own: every type and member they reference in the server's assemblies is there, and every abstract member of
/// a class or interface of the server's that one of their classes takes on has its implementation (by name and count of
/// parameters, as a check of what was added or removed). The build fails, naming each that doesn't fit, as the runtime
/// would fail it only where it is first used.</summary>
public static class Carried
{
    public static void Check(string folder, IReadOnlyList<string> carried)
    {
        HashSet<string> server = new(Directory.EnumerateFiles(folder, "*.dll").Select(Path.GetFileNameWithoutExtension).OfType<string>(), StringComparer.Ordinal);
        using DefaultAssemblyResolver resolver = new();
        resolver.AddSearchDirectory(folder);
        foreach (string beside in carried.Select(path => Path.GetDirectoryName(Path.GetFullPath(path))!).Distinct(StringComparer.Ordinal))
        {
            resolver.AddSearchDirectory(beside);
        }
        List<string> misfits = [];
        foreach (string path in carried)
        {
            using ModuleDefinition module = ModuleDefinition.ReadModule(path, new ReaderParameters { AssemblyResolver = resolver, InMemory = true });
            string file = Path.GetFileName(path);
            bool Servers(TypeReference type) => Outermost(type).Scope is AssemblyNameReference named && server.Contains(named.Name);
            misfits.AddRange(module.GetTypeReferences().Where(type => Servers(type) && type.Resolve() is null).Select(type => $"{file}: {type.FullName} is not in the server's {Outermost(type).Scope.Name}"));
            foreach (MemberReference member in module.GetMemberReferences().Where(member => Servers(member.DeclaringType.GetElementType())))
            {
                if (member switch { MethodReference method => method.Resolve() is null, FieldReference field => field.Resolve() is null, _ => false })
                {
                    misfits.Add($"{file}: {member.FullName} is not in the server's {Outermost(member.DeclaringType).Scope.Name}");
                }
            }
            foreach (TypeDefinition type in module.GetTypes().Where(type => type.IsClass && !type.IsAbstract && !type.IsInterface))
            {
                misfits.AddRange(Unimplemented(type, server).Select(method => $"{file}: {type.FullName} does not implement {method.FullName} of the server's"));
            }
        }
        if (misfits.Count > 0)
        {
            throw new PatchException($"Roslyn's assemblies carried beside the server no longer fit it: {string.Join("; ", misfits)}. Move them to a release built with the server's own");
        }
    }

    /// <summary>The server's .deps.json written to <paramref name="output"/> with each carried assembly's package among its
    /// own, its assembly and satellite resources beside the server's, so the runtime loads them by name as it loads the
    /// server's: its MEF catalog loads every Microsoft.CodeAnalysis assembly beside it so, and leaves out the parts of one it
    /// can't. Each assembly is the one of its name in its package's lib folder (id/version/lib/framework/), as restored.</summary>
    public static void WriteDependencies(string folder, string output, IReadOnlyList<string> carried)
    {
        const string File = "Microsoft.CodeAnalysis.LanguageServer.deps.json";
        JsonObject deps = JsonNode.Parse(System.IO.File.ReadAllText(Path.Combine(folder, File)))?.AsObject()
            ?? throw new PatchException($"{File} in {folder} is no JSON object: the server's package has changed its layout");
        string target = deps["runtimeTarget"]?["name"]?.GetValue<string>() ?? throw new PatchException($"{File} names no runtimeTarget");
        JsonObject targets = deps["targets"]?[target]?.AsObject() ?? throw new PatchException($"{File} has no target {target}");
        JsonObject libraries = deps["libraries"]?.AsObject() ?? throw new PatchException($"{File} has no libraries");
        foreach (string path in carried)
        {
            string lib = Path.GetDirectoryName(Path.GetFullPath(path))!;
            string framework = Path.GetFileName(lib);
            string package = Path.GetDirectoryName(Path.GetDirectoryName(lib))!;
            string version = Path.GetFileName(package);
            string lowered = Path.GetFileName(Path.GetDirectoryName(package))!;
            string hashFile = $"{lowered}.{version}.nupkg.sha512";
            if (Path.GetFileName(Path.GetDirectoryName(lib)) != "lib" || !System.IO.File.Exists(Path.Combine(package, hashFile)))
            {
                throw new PatchException($"{path} is not an assembly of a restored package's lib folder");
            }
            System.Reflection.AssemblyName name = System.Reflection.AssemblyName.GetAssemblyName(path);
            string file = Path.GetFileName(path);
            JsonObject resources = [];
            foreach (string satellite in Directory.EnumerateFiles(lib, $"{name.Name}.resources.dll", SearchOption.AllDirectories).Order(StringComparer.Ordinal))
            {
                string local = $"{Path.GetFileName(Path.GetDirectoryName(satellite))}/{Path.GetFileName(satellite)}";
                resources[$"lib/{framework}/{local}"] = new JsonObject { ["locale"] = Path.GetFileName(Path.GetDirectoryName(satellite)), ["localPath"] = local };
            }
            string library = $"{name.Name}/{version}";
            targets[library] = new JsonObject
            {
                ["runtime"] = new JsonObject
                {
                    [$"lib/{framework}/{file}"] = new JsonObject
                    {
                        ["assemblyVersion"] = name.Version?.ToString(), ["fileVersion"] = FileVersionInfo.GetVersionInfo(path).FileVersion, ["localPath"] = file,
                    },
                },
                ["resources"] = resources,
            };
            libraries[library] = new JsonObject
            {
                ["type"] = "package", ["serviceable"] = true, ["sha512"] = $"sha512-{System.IO.File.ReadAllText(Path.Combine(package, hashFile)).Trim()}",
                ["path"] = $"{lowered}/{version}", ["hashPath"] = hashFile,
            };
        }
        Directory.CreateDirectory(output);
        string written = Path.Combine(output, $"{File}.{Guid.NewGuid():N}.tmp");
        try
        {
            System.IO.File.WriteAllText(written, deps.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
            System.IO.File.Move(written, Path.Combine(output, File), overwrite: true);
        }
        finally
        {
            System.IO.File.Delete(written);
        }
    }

    private static TypeReference Outermost(TypeReference type)
    {
        while (type.DeclaringType is { } outer)
        {
            type = outer;
        }
        return type;
    }

    /// <summary>The abstract methods of the server's base classes and interfaces a class takes on that nothing in it or the
    /// classes between implements.</summary>
    private static IEnumerable<MethodDefinition> Unimplemented(TypeDefinition type, HashSet<string> server)
    {
        List<TypeDefinition> chain = [];
        for (TypeDefinition? at = type; at is not null; at = at.BaseType?.Resolve())
        {
            chain.Add(at);
        }
        bool Servers(TypeDefinition declaring) => server.Contains(declaring.Module.Assembly.Name.Name);
        bool Implements(IEnumerable<TypeDefinition> types, MethodDefinition needed, TypeDefinition declaring) => types.Any(t => t.Methods.Any(method =>
            method.Overrides.Any(o => o.Name == needed.Name && o.DeclaringType.GetElementType().FullName == declaring.FullName)
            || method.Name == needed.Name && method.IsVirtual && !method.IsAbstract && method.Parameters.Count == needed.Parameters.Count
                && method.GenericParameters.Count == needed.GenericParameters.Count));
        for (int at = 1; at < chain.Count; at++)
        {
            if (Servers(chain[at]))
            {
                foreach (MethodDefinition needed in chain[at].Methods.Where(method => method.IsAbstract && !Implements(chain.Take(at), method, chain[at])))
                {
                    yield return needed;
                }
            }
        }
        HashSet<string> seen = new(StringComparer.Ordinal);
        Queue<TypeReference> interfaces = new(chain.SelectMany(t => t.Interfaces).Select(i => i.InterfaceType));
        while (interfaces.TryDequeue(out TypeReference? reference))
        {
            if (reference.Resolve() is not { } declared || !seen.Add(declared.FullName))
            {
                continue;
            }
            foreach (InterfaceImplementation inner in declared.Interfaces)
            {
                interfaces.Enqueue(inner.InterfaceType);
            }
            if (Servers(declared))
            {
                foreach (MethodDefinition needed in declared.Methods.Where(method => method.IsAbstract && !method.IsStatic && !Implements(chain, method, declared)))
                {
                    yield return needed;
                }
            }
        }
    }
}
