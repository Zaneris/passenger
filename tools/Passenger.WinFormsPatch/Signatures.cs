using Mono.Cecil;

namespace Passenger.WinFormsPatch;

/// <summary>Whether each function Windows Forms' assemblies call is answered by one that takes what they give it: as many
/// arguments, each as wide and of the same kind (a whole number or a pointer, a number with a fraction, a structure by value),
/// and the same of what it returns. One that did not would read its arguments out of place, which nothing else says.</summary>
public static class Signatures
{
    private const string Entries = "Passenger.Win32.Entries";

    public static void Check(string answers, IReadOnlyList<string> assemblies)
    {
        using DefaultAssemblyResolver resolver = new();
        foreach (string folder in assemblies.Select(path => Path.GetDirectoryName(path)!).Append(Path.GetDirectoryName(answers)!).Append(Path.GetDirectoryName(typeof(object).Assembly.Location)!).Distinct())
        {
            resolver.AddSearchDirectory(folder);
        }
        ReaderParameters reading = new() { AssemblyResolver = resolver };
        using ModuleDefinition answering = ModuleDefinition.ReadModule(answers, reading);
        Dictionary<string, MethodDefinition> entries = answering.GetType(Entries).Methods.Where(method => method.CustomAttributes.Any(attribute => attribute.AttributeType.Name == "UnmanagedCallersOnlyAttribute")).ToDictionary(method => method.Name, StringComparer.Ordinal);
        List<string> wrong = [.. entries.Values.Where(entry => entry.Parameters.Select(parameter => parameter.ParameterType).Append(entry.ReturnType).Any(IsRefused))
            .Select(entry => $"{entry.Name} takes or returns a letter, a truth or an object, at whose first call .NET ends the program: a number or a pointer instead")];
        foreach (string path in assemblies)
        {
            using ModuleDefinition module = ModuleDefinition.ReadModule(path, reading);
            foreach (MethodDefinition called in module.GetTypes().SelectMany(type => type.Methods).Where(method => method.HasPInvokeInfo && entries.ContainsKey(method.PInvokeInfo.EntryPoint)))
            {
                MethodDefinition answer = entries[called.PInvokeInfo.EntryPoint];
                (string asked, string told) = (Shape(called), Shape(answer));
                // A window's number of 32 bits is asked for as one of 64 by a program of 64, which is the one that runs here.
                bool isTwin = called.PInvokeInfo.EntryPoint.EndsWith("LongW", StringComparison.Ordinal) && entries.ContainsKey(called.PInvokeInfo.EntryPoint.Replace("LongW", "LongPtrW", StringComparison.Ordinal));
                if (!isTwin && !Fits(asked, told))
                {
                    wrong.Add($"{Path.GetFileNameWithoutExtension(path)} calls {called.PInvokeInfo.EntryPoint} as {asked}, which is answered as {told}");
                }
            }
        }
        if (wrong.Count > 0)
        {
            throw new PatchException(string.Join('\n', wrong.Distinct()));
        }
    }

    /// <summary>What .NET takes in no function called from outside it (UnmanagedCallersOnly).</summary>
    private static bool IsRefused(TypeReference type) => type.IsByReference || type.IsArray || type.MetadataType is MetadataType.Char or MetadataType.Boolean or MetadataType.String or MetadataType.Object;

    private static string Shape(MethodDefinition method) => $"{Kind(method.ReturnType, method.MethodReturnType.MarshalInfo)}({string.Join(',', method.Parameters.Select(parameter => Kind(parameter.ParameterType, parameter.MarshalInfo)))})";

    /// <summary>Whether a call takes the answer's shape: its arguments the same, and of a whole number returned as much as it reads.</summary>
    private static bool Fits(string asked, string told)
    {
        (string[] call, string[] answer) = (asked.Split('(', 2), told.Split('(', 2));
        return call[1] == answer[1] && (call[0] == answer[0] || (int.TryParse(call[0], out int reads) && int.TryParse(answer[0], out int gives) && reads <= gives));
    }

    /// <summary>How a value is handed over: nothing, so many bytes of a whole number or a pointer, a fraction's, or a structure's.</summary>
    private static string Kind(TypeReference type, MarshalInfo? marshal)
    {
        if (type is RequiredModifierType or OptionalModifierType)
        {
            return Kind(((TypeSpecification)type).ElementType, marshal);
        }
        if (type.IsPointer || type.IsByReference || type.IsFunctionPointer || type.IsArray)
        {
            return "8";
        }
        switch (type.MetadataType)
        {
            case MetadataType.Void:
                return "0";
            case MetadataType.Byte or MetadataType.SByte:
                return "1";
            case MetadataType.Char or MetadataType.Int16 or MetadataType.UInt16:
                return "2";
            case MetadataType.Boolean:
                return marshal?.NativeType is NativeType.I1 or NativeType.U1 ? "1" : "4";
            case MetadataType.Int32 or MetadataType.UInt32:
                return "4";
            case MetadataType.Int64 or MetadataType.UInt64 or MetadataType.IntPtr or MetadataType.UIntPtr or MetadataType.String or MetadataType.Object:
                return "8";
            case MetadataType.Single:
                return "float";
            case MetadataType.Double:
                return "double";
        }
        TypeDefinition found = type.Resolve() ?? throw new PatchException($"{type.FullName} is in no assembly beside those checked");
        if (!found.IsValueType)
        {
            return "8";
        }
        if (found.IsEnum)
        {
            return Kind(found.Fields.First(field => !field.IsStatic).FieldType, null);
        }
        string[] parts = [.. found.Fields.Where(field => !field.IsStatic).Select(field => Kind(field.FieldType, field.MarshalInfo))];
        return parts.Length == 1 ? parts[0] : $"[{string.Join(',', parts)}]";
    }
}
