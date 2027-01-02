using System.Globalization;
using System.Text;
using Mono.Cecil;

namespace Passenger.WinFormsPatch;

/// <summary>The names of the functions Passenger.Win32 answers, read from its built assembly (the entries
/// Passenger.Analyzers' Win32Entries wrote into it) and written as the crate that exports them includes them
/// (src/Passenger.Win32.Entries), each with its place in the table; then those Windows Forms' assemblies call that nobody
/// answers, each with what it gives back in its failing. What each of those is for stands in Unanswered.txt, which holds
/// them all and no other, so a newer Windows Forms that calls something new is seen as it is built.</summary>
public static class EntryNames
{
    private const string Entries = "Passenger.Win32.Entries", Purposes = "Unanswered.txt";

    public static void Write(string answers, string file, IReadOnlyList<string> callers)
    {
        using ModuleDefinition module = ModuleDefinition.ReadModule(answers);
        string[] names = Answered(module);
        StringBuilder text = new($"entries! {{ {names.Length}:\n");
        for (int i = 0; i < names.Length; i++)
        {
            text.Append("    ").Append(i).Append(' ').Append(names[i]).Append('\n');
        }
        SortedDictionary<string, uint> lost = Lost(callers, [.. names]);
        text.Append("; ").Append(lost.Count).Append(":\n");
        foreach ((int at, (string name, uint fails)) in lost.Index())
        {
            text.Append(CultureInfo.InvariantCulture, $"    {at} {name} 0x{fails:X}u32\n");
        }
        Hold(module, lost.Keys);
        Program.Put(file, text.Append("}\n").ToString());
    }

    /// <summary>Holds another release's assemblies to the names written for the newest: each function they call is answered, or listed as one nobody answers. The list may
    /// name what only the newest calls.</summary>
    public static void HoldAnother(string answers, IReadOnlyList<string> callers)
    {
        using ModuleDefinition module = ModuleDefinition.ReadModule(answers);
        string[] unknown = [.. Lost(callers, [.. Answered(module)]).Keys.Except(Listed(module))];
        if (unknown.Length > 0)
        {
            throw new PatchException(string.Join('\n', unknown.Select(name => $"{Path.GetDirectoryName(callers[0])}'s Windows Forms calls {name}, which is neither answered nor called by the newest release, whose names the library has: answer it")));
        }
    }

    /// <summary>The functions answered, in the order of the table.</summary>
    private static string[] Answered(ModuleDefinition module)
    {
        TypeDefinition type = module.GetType(Entries) ?? throw new PatchException($"{module.Name} has no {Entries}: its answers' entries were not written");
        string[] names = [.. type.Methods.Where(method => method.CustomAttributes.Any(attribute => attribute.AttributeType.Name == "UnmanagedCallersOnlyAttribute")).Select(method => method.Name).Order(StringComparer.Ordinal)];
        return names.Length > 0 && names.Length == (int)type.Fields.Single(field => field.Name == "Count").Constant
            ? names
            : throw new PatchException($"{module.Name} says it answers another number of functions than it has entries for");
    }

    /// <summary>The functions the assemblies call that are not among the answers, with how each fails.</summary>
    private static SortedDictionary<string, uint> Lost(IReadOnlyList<string> callers, HashSet<string> answered)
    {
        SortedDictionary<string, uint> lost = new(StringComparer.Ordinal);
        foreach (string path in callers)
        {
            using ModuleDefinition module = ModuleDefinition.ReadModule(path);
            foreach (MethodDefinition called in module.GetTypes().SelectMany(type => type.Methods).Where(method => method.HasPInvokeInfo))
            {
                string name = called.PInvokeInfo.EntryPoint;
                if (!answered.Contains(name) && !answered.Contains(name + "W"))
                {
                    lost[name] = FailureOf(called);
                }
            }
        }
        return lost;
    }

    /// <summary>What Windows' functions give back that can't do as asked: GDI+'s NotImplemented, E_NOTIMPL, ERROR_CALL_NOT_IMPLEMENTED,
    /// STATUS_NOT_IMPLEMENTED, WAIT_FAILED, and of all others nothing, no handle or FALSE.</summary>
    private static uint FailureOf(MethodDefinition called)
    {
        const uint NotImplemented = 0x80004001;
        TypeReference returned = called.ReturnType is RequiredModifierType or OptionalModifierType ? ((TypeSpecification)called.ReturnType).ElementType : called.ReturnType;
        string library = called.PInvokeInfo.Module.Name.ToLowerInvariant().Split('.')[0];
        return library == "gdiplus" ? 6 : !called.IsPreserveSig ? NotImplemented : returned.Name switch
        {
            "HRESULT" => NotImplemented, "Int32" when library is "ole32" or "oleaut32" or "uxtheme" or "uiautomationcore" => NotImplemented, "WIN32_ERROR" => 120, "NTSTATUS" => 0xC0000002, "WAIT_EVENT" => 0xFFFFFFFF, _ => 0,
        };
    }

    /// <summary>Holds the list of what each function nobody answers is for to those there are.</summary>
    private static void Hold(ModuleDefinition module, IReadOnlyCollection<string> lost)
    {
        string[] listed = Listed(module);
        string[] wrong =
        [
            .. lost.Except(listed).Select(name => $"Windows Forms calls {name}, which is neither answered nor in {Purposes}: answer it, or say there what it is for"),
            .. listed.Except(lost).Select(name => $"{Purposes} lists {name}, which is answered now, or which Windows Forms no longer calls"),
            .. listed.GroupBy(name => name).Where(group => group.Count() > 1).Select(group => $"{Purposes} lists {group.Key} twice"),
        ];
        if (wrong.Length > 0)
        {
            throw new PatchException(string.Join('\n', wrong));
        }
    }

    /// <summary>The functions the list names, over all it says they are for.</summary>
    private static string[] Listed(ModuleDefinition module)
    {
        EmbeddedResource list = module.Resources.OfType<EmbeddedResource>().Single(resource => resource.Name == Purposes);
        return [.. Encoding.UTF8.GetString(list.GetResourceData()).Split('\n').Where(line => !line.StartsWith('#') && line.Contains(':', StringComparison.Ordinal)).SelectMany(line => line.Split(':', 2)[1].Split(' ', StringSplitOptions.RemoveEmptyEntries))];
    }
}
