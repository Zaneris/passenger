using Mono.Cecil;
using Mono.Cecil.Cil;

namespace Passenger.RoslynPatch;

/// <summary>Writes the Windows build of SQL Server's older client, System.Data.SqlClient.dll (MIT), again for the T4 templates that read a
/// database: it connects by the client's own managed code, which it holds and which its release turns off, so it needs none of its native
/// part, which isn't open source. That code asks a server by TCP alone where its name says no other way, and a server on a person's own
/// PC often has no port open, so what it is asked to connect to goes through <see cref="ServerField"/> first, where the template's
/// runner names such a server's pipe. The build fails, saying what is no longer there, when the client isn't as it was read.</summary>
public static class SqlClientPatch
{
    /// <summary>The public static field of SNIProxy, a Func of string and string, null for none, that a server's name goes through.</summary>
    public const string ServerField = "ServerNamed";

    private const string Factory = "System.Data.SqlClient.TdsParserStateObjectFactory", Proxy = "System.Data.SqlClient.SNI.SNIProxy";

    public static void Write(string client, string output)
    {
        using ModuleDefinition module = ModuleDefinition.ReadModule(client, new ReaderParameters { ReadingMode = ReadingMode.Immediate, InMemory = true });
        MethodDefinition managed = Only(module, client, Factory, "get_UseManagedSNI", 0), connect = Only(module, client, Proxy, "CreateConnectionHandle", null);
        ParameterDefinition named = connect.Parameters.SingleOrDefault(p => p.Name == "fullServerName" && p.ParameterType.FullName == "System.String")
            ?? throw new PatchException($"{Proxy}.CreateConnectionHandle in {client} takes no fullServerName: read it again at the package's commit");

        managed.Body = new MethodBody(managed);
        ILProcessor il = managed.Body.GetILProcessor();
        il.Emit(OpCodes.Ldc_I4_1);
        il.Emit(OpCodes.Ret);

        TypeReference text = module.TypeSystem.String;
        TypeReference function = new("System", "Func`2", module, module.TypeSystem.CoreLibrary);
        GenericParameter given = new("T", function), answered = new("TResult", function);
        function.GenericParameters.Add(given);
        function.GenericParameters.Add(answered);
        GenericInstanceType naming = new(function) { GenericArguments = { text, text } };
        MethodReference invoke = new("Invoke", answered, naming) { HasThis = true, Parameters = { new ParameterDefinition(given) } };
        FieldDefinition field = new(ServerField, FieldAttributes.Public | FieldAttributes.Static, naming);
        connect.DeclaringType.Fields.Add(field);

        il = connect.Body.GetILProcessor();
        Instruction first = connect.Body.Instructions[0];
        foreach (Instruction each in (Instruction[])[il.Create(OpCodes.Ldsfld, field), il.Create(OpCodes.Brfalse, first), il.Create(OpCodes.Ldsfld, field), il.Create(OpCodes.Ldarg, named),
            il.Create(OpCodes.Callvirt, invoke), il.Create(OpCodes.Starg, named)])
        {
            il.InsertBefore(first, each);
        }

        // Written as code for any processor, its strong name no longer signed.
        module.Attributes = (module.Attributes & ~(ModuleAttributes.ILLibrary | ModuleAttributes.StrongNameSigned | ModuleAttributes.Required32Bit | ModuleAttributes.Preferred32Bit)) | ModuleAttributes.ILOnly;
        module.Architecture = TargetArchitecture.I386;
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(output))!);
        string written = $"{output}.{Guid.NewGuid():N}.tmp";
        module.Write(written);
        File.Move(written, output, overwrite: true);
    }

    private static MethodDefinition Only(ModuleDefinition module, string client, string type, string name, int? parameters)
    {
        MethodDefinition[] found = [.. (module.GetType(type)?.Methods ?? []).Where(m => m.Name == name && (parameters is null || m.Parameters.Count == parameters))];
        return found is [{ HasBody: true } one] ? one : throw new PatchException($"{type}.{name} in {client} is there {found.Length} times, where it was once: read it again at the package's commit");
    }
}
