using Mono.Cecil;
using Mono.Cecil.Cil;

namespace Passenger.RoslynPatch;

/// <summary>The server's own loading of a C# file no project holds: one that is a file-based program it builds with the MSBuild
/// files beside it, any other with a project it writes in a temporary folder of its own, which reads nothing beside the
/// file. The class that loads them reads each file's kind anew before every load, its first and each after a change, and
/// goes by it alone: a program is now one only where Passenger's extension names the file, through a static delegate given
/// to the class (<see cref="Field"/>), and none while it has none; one not named is loaded as any other file.</summary>
public static class LooseFiles
{
    public const string Loader = "Microsoft.CodeAnalysis.LanguageServer.FileBasedPrograms.FileBasedProgramsProjectSystem";

    /// <summary>The delegate's field, which Passenger's extension sets by this name (its LooseFilesHandler).</summary>
    public const string Field = "PassengerNames";

    /// <summary>The method added to the class: a file's kind, given the kind read and its path.</summary>
    private const string Held = "PassengerHolds";

    private const string Kinds = "Microsoft.CodeAnalysis.LanguageServer.FileBasedPrograms.LooseDocumentKind";
    private const string Loads = "TryLoadProjectInMSBuildHostAsync";

    /// <summary>What reads a file's kind, and what builds a program: each called by <see cref="Loads"/> alone, or this build
    /// fails, as a server that builds one another way asks nobody.</summary>
    private static readonly string[] Ways = ["ClassifyDocumentAsync", "LoadFileBasedAppProjectAsync"];

    /// <summary>Puts the question where the kind has been read, before anything goes by it.</summary>
    public static void Hold(ModuleDefinition module, string server)
    {
        TypeDefinition loader = LoaderIn(module, server);
        foreach (string way in Ways)
        {
            string[] callers = [.. module.GetTypes().SelectMany(type => type.Methods)
                .Where(method => method.HasBody && method.Body.Instructions.Any(i => i.Operand is MethodReference called && called.Name == way))
                .Select(method => method.DeclaringType.FullName)];
            if (callers is not [var only] || only != Machine(loader, server).FullName)
            {
                throw new PatchException($"{way} in {server} is called by [{string.Join(", ", callers)}], where {Loads} alone called it: read {Loader} again at the package's commit");
            }
        }
        TypeDefinition kinds = module.GetType(Kinds) ?? throw new PatchException($"{server} has no {Kinds}: read {Loader} again at the package's commit");
        MethodDefinition held = Holds(module, loader, kinds, server);
        TypeDefinition machine = Machine(loader, server);
        FieldDefinition path = machine.Fields.SingleOrDefault(field => field.Name == "documentPath" && field.FieldType.FullName == "System.String")
            ?? throw new PatchException($"{Loads} in {server} no longer takes the file's documentPath: read {Loader} again at the package's commit");
        MethodBody body = machine.Methods.Single(method => method.Name == "MoveNext").Body;
        Instruction read = Read(body, server);
        ILProcessor il = body.GetILProcessor();
        il.InsertAfter(read, il.Create(OpCodes.Call, held));
        il.InsertAfter(read, il.Create(OpCodes.Ldfld, path));
        il.InsertAfter(read, il.Create(OpCodes.Ldarg_0));
    }

    /// <summary>Fails unless the file written asks of each kind as soon as it is read.</summary>
    public static void Verify(ModuleDefinition module, string server)
    {
        MethodBody body = Machine(LoaderIn(module, server), server).Methods.Single(method => method.Name == "MoveNext").Body;
        if (Read(body, server).Next?.Next?.Next?.Operand is not MethodReference { Name: Held })
        {
            throw new PatchException($"{server} was written with {Loads} going by a file's kind without asking {Field}");
        }
    }

    /// <summary>The method added: the kind as read, but for a program the delegate, where there is one, doesn't say yes of,
    /// which is of the kind of a file with .NET's references alone.</summary>
    private static MethodDefinition Holds(ModuleDefinition module, TypeDefinition loader, TypeDefinition kinds, string server)
    {
        MethodReference known = module.GetMemberReferences().OfType<MethodReference>()
            .FirstOrDefault(method => method.Name == "Invoke" && method.DeclaringType.GetElementType().FullName == "System.Func`2")
            ?? throw new PatchException($"{server} calls no System.Func`2, which the files' delegate is");
        GenericInstanceType names = new(known.DeclaringType.GetElementType()) { GenericArguments = { module.TypeSystem.String, module.TypeSystem.Boolean } };
        MethodReference invoke = new(known.Name, known.ReturnType, names) { HasThis = true };
        invoke.Parameters.Add(new ParameterDefinition(known.Parameters[0].ParameterType));
        FieldDefinition field = new(Field, FieldAttributes.Public | FieldAttributes.Static, names);
        loader.Fields.Add(field);
        MethodDefinition held = new(Held, MethodAttributes.Private | MethodAttributes.Static | MethodAttributes.HideBySig, kinds);
        held.Parameters.Add(new ParameterDefinition("kind", ParameterAttributes.None, kinds));
        held.Parameters.Add(new ParameterDefinition("path", ParameterAttributes.None, module.TypeSystem.String));
        loader.Methods.Add(held);
        ILProcessor il = held.Body.GetILProcessor();
        Instruction asRead = il.Create(OpCodes.Ldarg_0);
        Instruction loose = il.Create(OpCodes.Ldc_I4, Value(kinds, "MiscellaneousFileWithStandardReferences", server));
        foreach (Instruction next in (Instruction[])
            [
                il.Create(OpCodes.Ldarg_0), il.Create(OpCodes.Ldc_I4, Value(kinds, "FileBasedApp", server)), il.Create(OpCodes.Bne_Un, asRead),
                il.Create(OpCodes.Ldsfld, field), il.Create(OpCodes.Brfalse, loose),
                il.Create(OpCodes.Ldsfld, field), il.Create(OpCodes.Ldarg_1), il.Create(OpCodes.Callvirt, invoke), il.Create(OpCodes.Brtrue, asRead),
                loose, il.Create(OpCodes.Ret),
                asRead, il.Create(OpCodes.Ret),
            ])
        {
            il.Append(next);
        }
        return held;
    }

    private static int Value(TypeDefinition kinds, string name, string server) =>
        kinds.Fields.SingleOrDefault(field => field.Name == name)?.Constant as int? ?? throw new PatchException($"{Kinds} in {server} has no {name}: read {Loader} again at the package's commit");

    /// <summary>The one place the kind's read ends, its awaiter's result.</summary>
    private static Instruction Read(MethodBody body, string server)
    {
        Instruction[] read = [.. body.Instructions.Where(i => i.Operand is MethodReference { Name: "GetResult", DeclaringType: GenericInstanceType awaiter }
            && awaiter.GenericArguments is [{ FullName: Kinds }])];
        return read.Length == 1 ? read[0] : throw new PatchException($"{Loads} in {server} reads a file's kind {read.Length} times, where it read it once");
    }

    private static TypeDefinition LoaderIn(ModuleDefinition module, string server) =>
        module.GetType(Loader) ?? throw new PatchException($"{server} has no {Loader}: read how the server loads a loose file again at the package's commit");

    /// <summary>The state machine <see cref="Loads"/> is compiled to.</summary>
    private static TypeDefinition Machine(TypeDefinition loader, string server) =>
        loader.NestedTypes.SingleOrDefault(type => type.Name.StartsWith($"<{Loads}>", StringComparison.Ordinal))
            ?? throw new PatchException($"{Loader} in {server} has no one async {Loads}: read it again at the package's commit");
}
