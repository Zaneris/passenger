using System.Collections.Immutable;
using System.Diagnostics;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;
using System.Runtime.InteropServices;
using Passenger.Core;
using Passenger.Dap;
using Passenger.Tests.Debugging.Helpers;

namespace Passenger.Tests.Debugging;

/// <summary>The recorder's moving of IL held against real assemblies, those these tests run with: Passenger's own, Roslyn's, Avalonia's
/// and others', which hold what no program written for a test does (#3794).</summary>
[Collection(DebugSession.Collection)]
[AboutMacOS]
public sealed class MovedAssembliesTests(ITestOutputHelper output)
{
    /// <summary>Every signature there is of a method, a field or locals, read as the recorder reads it and by System.Reflection.Metadata: what
    /// each value is may never differ, as an address taken for an object's is one the recorder follows.</summary>
    [Fact]
    public unsafe void Every_signature_of_every_assembly_is_read_as_the_runtimes_own_reader_reads_it()
    {
        string file = OperatingSystem.IsWindows() ? "passenger_recorder.dll" : OperatingSystem.IsMacOS() ? "libpassenger_recorder.dylib" : "libpassenger_recorder.so";
        nint library = NativeLibrary.Load(Path.Combine(Path.GetDirectoryName(Passenger.App.Debugging.DebugSession.AdapterPath)!, "recorder", file));
        delegate* unmanaged[Cdecl]<byte*, nint, byte*, nint, int> kinds = (delegate* unmanaged[Cdecl]<byte*, nint, byte*, nint, int>)NativeLibrary.GetExport(library, "passenger_recorder_kinds");
        List<string> wrong = [];
        int read = 0, left = 0;
        byte[] told = new byte[4096];
        foreach (string path in Directory.EnumerateFiles(AppContext.BaseDirectory, "*.dll").Concat(Directory.EnumerateFiles(RuntimeEnvironment.GetRuntimeDirectory(), "*.dll")))
        {
            using PEReader image = new(File.OpenRead(path));
            if (!image.HasMetadata)
            {
                continue;
            }
            MetadataReader reader = image.GetMetadataReader();
            IEnumerable<BlobHandle> signatures = reader.MethodDefinitions.Select(method => reader.GetMethodDefinition(method).Signature)
                .Concat(reader.FieldDefinitions.Select(field => reader.GetFieldDefinition(field).Signature))
                .Concat(reader.MemberReferences.Select(member => reader.GetMemberReference(member).Signature))
                .Concat(Enumerable.Range(1, reader.GetTableRowCount(TableIndex.StandAloneSig)).Select(row => reader.GetStandaloneSignature(MetadataTokens.StandaloneSignatureHandle(row)).Signature));
            foreach (BlobHandle signature in signatures.Distinct())
            {
                byte[] bytes = reader.GetBlobBytes(signature);
                int count;
                fixed (byte* from = bytes, into = told)
                {
                    count = kinds(from, bytes.Length, into, told.Length);
                }
                string? expected = Expected(reader, signature), given = count < 0 ? null : string.Concat(told.AsSpan(0, count).ToArray());
                read++;
                left += given is null ? 1 : 0;
                if (expected != given)
                {
                    wrong.Add($"{Path.GetFileName(path)}, {Convert.ToHexString(bytes)}: {given ?? "not understood"}, where it is {expected ?? "of a varying number of arguments"}");
                }
            }
        }
        output.WriteLine($"{read} signatures, {left} of them of a varying number of arguments");
        Assert.True(read > 100_000 && wrong.Count == 0, $"{wrong.Count} of {read} signatures are read otherwise:\n{string.Join("\n", wrong.Take(20))}");
    }

    /// <summary>What a signature's values are by System.Reflection.Metadata, a digit each as the recorder numbers them; null for a method's of a
    /// varying number of arguments or whose this is written among them, which the recorder leaves.</summary>
    private static string? Expected(MetadataReader reader, BlobHandle signature)
    {
        SignatureDecoder<char, object?> decoder = new(new Kinds(), reader, null);
        BlobReader blob = reader.GetBlobReader(signature);
        SignatureHeader header = blob.ReadSignatureHeader();
        blob.Reset();
        if (header.Kind == SignatureKind.Field)
        {
            return decoder.DecodeFieldSignature(ref blob).ToString();
        }
        if (header.Kind == SignatureKind.LocalVariables)
        {
            return string.Concat(decoder.DecodeLocalSignature(ref blob));
        }
        MethodSignature<char> method = decoder.DecodeMethodSignature(ref blob);
        return header.CallingConvention == SignatureCallingConvention.VarArgs || header.HasExplicitThis ? null : $"{method.ReturnType}{string.Concat(method.ParameterTypes)}";
    }

    /// <summary>What a value of a type is, as types.rs numbers them: nothing, a number whole in a register, an object, a struct or a
    /// fraction, and what is handed over in no way.</summary>
    private sealed class Kinds : ISignatureTypeProvider<char, object?>
    {
        private const char Nothing = '0', Whole = '1', Reference = '2', Struct = '3', Other = '4', Near = '5', Far = '6';

        public char GetPrimitiveType(PrimitiveTypeCode typeCode) => typeCode switch
        {
            PrimitiveTypeCode.Void => Nothing,
            PrimitiveTypeCode.String or PrimitiveTypeCode.Object => Reference,
            PrimitiveTypeCode.Single or PrimitiveTypeCode.Double => Struct,
            PrimitiveTypeCode.TypedReference => Other,
            _ => Whole,
        };

        public char GetTypeFromDefinition(MetadataReader reader, TypeDefinitionHandle handle, byte rawTypeKind) => Named(rawTypeKind);
        public char GetTypeFromReference(MetadataReader reader, TypeReferenceHandle handle, byte rawTypeKind) => Named(rawTypeKind);
        public char GetTypeFromSpecification(MetadataReader reader, object? genericContext, TypeSpecificationHandle handle, byte rawTypeKind) => Named(rawTypeKind);
        public char GetSZArrayType(char elementType) => Reference;
        public char GetArrayType(char elementType, ArrayShape shape) => Reference;
        public char GetByReferenceType(char elementType) => elementType is Whole or Reference ? Near : Far;
        public char GetPointerType(char elementType) => Other;
        public char GetFunctionPointerType(MethodSignature<char> signature) => Other;
        public char GetGenericInstantiation(char genericType, ImmutableArray<char> typeArguments) => genericType;
        public char GetGenericMethodParameter(object? genericContext, int index) => Other;
        public char GetGenericTypeParameter(object? genericContext, int index) => Other;
        public char GetModifiedType(char modifier, char unmodifiedType, bool isRequired) => unmodifiedType;
        public char GetPinnedType(char elementType) => elementType;

        private static char Named(byte rawTypeKind) => rawTypeKind == (byte)SignatureTypeKind.ValueType ? Struct : Reference;
    }

    /// <summary>Every method of a pile of assemblies compiled by the runtime with its IL moved, on each .NET installed: none is refused that
    /// isn't as it was built, and nearly all are moved.</summary>
    [Fact]
    public async Task The_runtime_compiles_every_method_moved_of_real_assemblies()
    {
        string pile = PathNames.Canonical(TestFolders.Create("moved-pile"));
        foreach (string path in Directory.EnumerateFiles(AppContext.BaseDirectory, "*.dll"))
        {
            File.Copy(path, Path.Combine(pile, Path.GetFileName(path)));
        }
        foreach (string named in Piled)
        {
            Symbols(Path.Combine(pile, named + ".dll"));
        }
        List<string> wrong = [];
        foreach (string runtime in RuntimePrograms.Installed)
        {
            string version = Path.GetFileName(runtime), folder = Path.Combine(pile, version);
            Directory.CreateDirectory(folder);
            RuntimePrograms.Make(runtime, "Pile", TestFolders.Write(folder, "Pile.cs", Program));
            string[] built = await PreparedAsync(folder, pile, debugged: false), moved = await PreparedAsync(folder, pile, debugged: true);
            string[] refused = [.. moved.Where(line => line.StartsWith("refused", StringComparison.Ordinal)).Except(built)];
            output.WriteLine($".NET {version}: {moved[^1]}, as built {built[^1]}");
            wrong.AddRange(refused.Select(line => $".NET {version}: {line}"));
            int[] counted = [.. moved[^1].Split(' ').Select(word => int.TryParse(word, out int count) ? count : -1).Where(count => count >= 0)];
            Assert.True(counted is [> 10_000, _, _, int asked] && asked > 0.8 * counted[0], $"few methods were compiled on .NET {version}: {moved[^1]}");
            Assert.True(counted[1] > 0.2 * counted[0], $"few methods' IL was moved on .NET {version}: {moved[^1]}");
        }
        Assert.True(wrong.Count == 0, $"{wrong.Count} methods the runtime compiles as they were built are refused with their IL moved:\n{string.Join("\n", wrong.Take(40))}");
    }

    private static readonly string[] Piled = ["Newtonsoft.Json", "Avalonia.Base", "Avalonia.Controls", "Microsoft.CodeAnalysis", "Microsoft.CodeAnalysis.CSharp", "BouncyCastle.Cryptography",
        typeof(Passenger.Text.TextDocument).Assembly.GetName().Name!, "Passenger.Languages"];

    /// <summary>.NET's own setting, off so that it compiles what an assembly carries compiled too.</summary>
    private const string Precompiled = "DOTNET_ReadyToRun";

    /// <summary>What the program says of the pile: each method the runtime refuses, and last how many it compiled, moved and refused.</summary>
    private async Task<string[]> PreparedAsync(string folder, string pile, bool debugged)
    {
        string said = Path.Combine(folder, debugged ? "moved.txt" : "built.txt"), program = Path.Combine(folder, "Pile.dll");
        string[] arguments = [pile, said, .. Piled];
        if (!debugged)
        {
            using Process run = Process.Start(new ProcessStartInfo(Dotnet.Host(), [program, .. arguments]) { Environment = { [Precompiled] = "0" } })!;
            await run.WaitForExitAsync(TestContext.Current.CancellationToken);
            Assert.Equal(0, run.ExitCode);
            return File.ReadAllLines(said);
        }
        await using DebugSession session = DebugSession.ForLaunch(output);
        await session.InitializeAsync();
        await session.RequestAsync(DapCommands.Launch, new LaunchArguments { Program = program, Args = arguments, Cwd = folder, Env = Debuggees.Recorded(program, new Dictionary<string, string> { [Precompiled] = "0" }), Console = ConsoleKinds.InternalConsole, JustMyCode = true, Own = [pile] });
        await session.WaitForInitializedEvent();
        await session.RequestAsync(DapCommands.Record, new RecordArguments(true, Passenger.App.Settings.AppSettings.DefaultRecordedCallsASecond));
        await session.ConfigurationDoneAsync();
        foreach (string named in Piled)
        {
            await session.WaitForEvent<OutputEvent>(e => e.Output.Contains($"compiled {named}.", StringComparison.Ordinal));
        }
        (string printed, int? code) = await session.WaitForEnd();
        Assert.True(code == 0, $"the program compiling moved methods ended with {code}: {printed}");
        return File.ReadAllLines(said);
    }

    /// <summary>Symbols of an assembly that say its methods are the person's own and each keeps a local, so that all their code reads is asked for.</summary>
    private static void Symbols(string path)
    {
        using PEReader image = new(File.OpenRead(path));
        MetadataReader reader = image.GetMetadataReader();
        DebugDirectoryEntry known = image.ReadDebugDirectory().First(entry => entry.Type == DebugDirectoryEntryType.CodeView);
        CodeViewDebugDirectoryData names = image.ReadCodeViewDebugDirectoryData(known);
        MetadataBuilder built = new();
        DocumentHandle document = built.AddDocument(built.GetOrAddDocumentName(Path.ChangeExtension(path, ".cs")), default, default, default);
        BlobBuilder points = new();
        points.WriteCompressedInteger(0);
        foreach ((int offset, int line) in new[] { (0, 1), (1, 2) })
        {
            // One a line, a column wide: from 0, a line and a column in, then a line on.
            points.WriteCompressedInteger(offset);
            points.WriteCompressedInteger(0);
            points.WriteCompressedInteger(1);
            if (line == 1)
            {
                points.WriteCompressedInteger(1);
                points.WriteCompressedInteger(1);
            }
            else
            {
                points.WriteCompressedSignedInteger(1);
                points.WriteCompressedSignedInteger(0);
            }
        }
        BlobHandle two = built.GetOrAddBlob(points);
        ImmutableArray<int>.Builder rows = ImmutableArray.CreateBuilder<int>();
        rows.AddRange(Enumerable.Range(0, MetadataTokens.TableCount).Select(table => reader.GetTableRowCount((TableIndex)table)));
        foreach (MethodDefinitionHandle handle in reader.MethodDefinitions)
        {
            MethodDefinition method = reader.GetMethodDefinition(handle);
            MethodBodyBlock? body = method.RelativeVirtualAddress == 0 ? null : image.GetMethodBody(method.RelativeVirtualAddress);
            built.AddMethodDebugInformation(body is null ? default : document, body?.GetILReader().Length > 1 ? two : default);
            if (body is { LocalSignature.IsNil: false })
            {
                LocalVariableHandle local = built.AddLocalVariable(System.Reflection.Metadata.LocalVariableAttributes.None, 0, built.GetOrAddString("kept"));
                built.AddLocalScope(handle, default, local, MetadataTokens.LocalConstantHandle(1), 0, body.GetILReader().Length);
            }
        }
        BlobBuilder symbols = new();
        new PortablePdbBuilder(built, rows.MoveToImmutable(), default, _ => new BlobContentId(names.Guid, known.Stamp)).Serialize(symbols);
        File.WriteAllBytes(Path.ChangeExtension(path, ".pdb"), symbols.ToArray());
    }

    /// <summary>Loads the assemblies named and has every method of theirs compiled, a generic one given objects or numbers.</summary>
    private const string Program = """
        using System;
        using System.Collections.Generic;
        using System.IO;
        using System.Linq;
        using System.Reflection;
        using System.Runtime.CompilerServices;
        static class Program
        {
            const BindingFlags All = BindingFlags.DeclaredOnly | BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
            static int prepared, moved, refused;
            static void Main(string[] args)
            {
                AppDomain.CurrentDomain.AssemblyResolve += (_, asked) =>
                    Path.Combine(args[0], new AssemblyName(asked.Name).Name + ".dll") is var file && File.Exists(file) ? Assembly.LoadFrom(file) : null;
                using StreamWriter said = new(args[1]);
                foreach (string name in args.Skip(2))
                {
                    foreach (Type type in Types(Assembly.LoadFrom(Path.Combine(args[0], name + ".dll"))))
                    {
                        IEnumerable<MethodBase> methods;
                        try { methods = type.GetMethods(All).Cast<MethodBase>().Concat(type.GetConstructors(All)).ToArray(); } catch (Exception) { continue; }
                        foreach (MethodBase method in methods) { Prepare(name, type, method, said); }
                    }
                    Console.WriteLine($"compiled {name}.");
                }
                said.WriteLine($"compiled {prepared} moved {moved} refused {refused} by the compiler {System.Runtime.JitInfo.GetCompiledMethodCount()}");
            }
            static IEnumerable<Type> Types(Assembly of)
            {
                try { return of.GetTypes(); } catch (ReflectionTypeLoadException some) { return some.Types.OfType<Type>(); }
            }
            static void Prepare(string name, Type type, MethodBase method, StreamWriter said)
            {
                string failed = null;
                try
                {
                    int length = method.GetMethodBody()?.GetILAsByteArray()?.Length ?? 0;
                    if (length == 0) { return; }
                    Type[] open = type.GetGenericArguments().Concat(method.IsGenericMethodDefinition ? method.GetGenericArguments() : Type.EmptyTypes).ToArray();
                    // One that asks something of its types takes others than those given here.
                    if (open.Any(one => one.GetGenericParameterConstraints().Length > 0 || (one.GenericParameterAttributes & GenericParameterAttributes.SpecialConstraintMask) != 0)) { return; }
                    int count = open.Length;
                    foreach (Type given in count == 0 ? new[] { typeof(void) } : new[] { typeof(object), typeof(long) })
                    {
                        try
                        {
                            if (count == 0) { RuntimeHelpers.PrepareMethod(method.MethodHandle); }
                            else { RuntimeHelpers.PrepareMethod(method.MethodHandle, Enumerable.Repeat(given.TypeHandle, count).ToArray()); }
                            prepared++;
                            moved += method.GetMethodBody().GetILAsByteArray().Length != length ? 1 : 0;
                        }
                        catch (Exception e) { failed = e.GetType().Name; }
                    }
                }
                catch (Exception e) { failed = e.GetType().Name; }
                if (failed != null) { refused++; said.WriteLine($"refused {name} {type}.{method.Name} {method.MetadataToken:x8}: {failed}"); }
            }
        }
        """;
}
