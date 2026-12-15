using System.Text;
using Mono.Cecil;

namespace Passenger.WinFormsPatch;

/// <summary>The names of the functions Passenger.Win32 answers, read from its built assembly (the entries
/// Passenger.Analyzers' Win32Entries wrote into it) and written as the crate that exports them includes them
/// (src/Passenger.Win32.Entries), each with its place in the table.</summary>
public static class EntryNames
{
    private const string Entries = "Passenger.Win32.Entries";

    public static void Write(string answers, string file)
    {
        using ModuleDefinition module = ModuleDefinition.ReadModule(answers);
        TypeDefinition type = module.GetType(Entries) ?? throw new PatchException($"{answers} has no {Entries}: its answers' entries were not written");
        string[] names = [.. type.Methods.Where(method => method.CustomAttributes.Any(attribute => attribute.AttributeType.Name == "UnmanagedCallersOnlyAttribute")).Select(method => method.Name).Order(StringComparer.Ordinal)];
        if (names.Length == 0 || names.Length != (int)type.Fields.Single(field => field.Name == "Count").Constant)
        {
            throw new PatchException($"{answers} says it answers another number of functions than it has entries for");
        }
        StringBuilder text = new($"entries! {{ {names.Length}:\n");
        for (int i = 0; i < names.Length; i++)
        {
            text.Append("    ").Append(i).Append(' ').Append(names[i]).Append('\n');
        }
        Program.Put(file, text.Append("}\n").ToString());
    }
}
