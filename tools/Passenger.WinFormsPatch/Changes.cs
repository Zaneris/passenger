using Mono.Cecil;
using Mono.Cecil.Cil;

namespace Passenger.WinFormsPatch;

/// <summary>What a written assembly has otherwise than Microsoft's: each method whose code differs, by its name, with the calls that go elsewhere or that its code is another; each member, type, resource and mark
/// that came or went. Compared by what the code says and not by its numbers, which writing gives anew.</summary>
public static class Changes
{
    /// <summary>A line each: what it is, the member, and what of it.</summary>
    public static IEnumerable<string> Of(string original, string written)
    {
        ReaderParameters reads = new() { ReadingMode = ReadingMode.Deferred };
        using ModuleDefinition before = ModuleDefinition.ReadModule(original, reads), now = ModuleDefinition.ReadModule(written, reads);
        foreach (string line in Lost("resource", before.Resources.Select(each => each.Name), now.Resources.Select(each => each.Name)))
        {
            yield return line;
        }
        Dictionary<string, TypeDefinition> types = now.GetTypes().ToDictionary(type => type.FullName);
        foreach (string line in Lost("type", before.GetTypes().Select(type => type.FullName), types.Keys))
        {
            yield return line;
        }
        foreach (TypeDefinition type in before.GetTypes().Where(type => types.ContainsKey(type.FullName)))
        {
            TypeDefinition other = types[type.FullName];
            string[] fields = [.. type.Fields.Select(Said)], others = [.. other.Fields.Select(Said)];
            Dictionary<string, MethodDefinition> had = Named(type), methods = Named(other);
            IEnumerable<string> differing = Lost("field", fields, others).Concat(Lost("method", had.Keys, methods.Keys))
                .Concat(Lost("mark", Marks(type), Marks(other)))
                .Concat(had.Where(method => methods.ContainsKey(method.Key)).SelectMany(method => Of(method.Value, methods[method.Key])));
            foreach (string line in differing)
            {
                yield return line;
            }
        }
    }

    /// <summary>A type's methods by name, those of one name that differ in their type parameters alone by their turn as well.</summary>
    private static Dictionary<string, MethodDefinition> Named(TypeDefinition type) =>
        type.Methods.GroupBy(method => method.FullName).SelectMany(alike => alike.Select((method, turn) => (Name: turn == 0 ? alike.Key : $"{alike.Key} #{turn + 1}", Method: method))).ToDictionary(each => each.Name, each => each.Method);

    private static string Said(FieldDefinition field) => $"{field.FullName} {field.Attributes} {field.Constant} {Convert.ToHexString(field.InitialValue)}";

    private static IEnumerable<string> Marks(ICustomAttributeProvider of) => of.CustomAttributes.Select(mark => $"{of} {mark.AttributeType.FullName}");

    private static IEnumerable<string> Lost(string what, IEnumerable<string> before, IEnumerable<string> now)
    {
        (List<string> had, List<string> has) = ([.. before], [.. now]);
        return had.Except(has).Select(each => $"{what} gone | {each}").Concat(has.Except(had).Select(each => $"{what} new | {each}"));
    }

    private static IEnumerable<string> Of(MethodDefinition before, MethodDefinition now)
    {
        foreach (string line in Lost("mark", Marks(before), Marks(now)))
        {
            yield return line;
        }
        if (before.Attributes != now.Attributes || before.ImplAttributes != now.ImplAttributes || before.PInvokeInfo?.EntryPoint != now.PInvokeInfo?.EntryPoint || before.HasBody != now.HasBody)
        {
            yield return $"declared otherwise | {before.FullName}";
        }
        if (!before.HasBody || !now.HasBody)
        {
            yield break;
        }
        string[] had = [.. before.Body.Instructions.Select(Said)], has = [.. now.Body.Instructions.Select(Said)];
        if (had.Length != has.Length || before.Body.Variables.Count != now.Body.Variables.Count || before.Body.ExceptionHandlers.Count != now.Body.ExceptionHandlers.Count)
        {
            yield return $"code | {before.FullName}";
            yield break;
        }
        for (int i = 0; i < had.Length; i++)
        {
            if (had[i] != has[i])
            {
                bool isCall = before.Body.Instructions[i].Operand is MethodReference && now.Body.Instructions[i].Operand is MethodReference;
                yield return isCall ? $"call | {before.FullName} | {Called(before.Body.Instructions[i])} | {Called(now.Body.Instructions[i])}" : $"code | {before.FullName}";
            }
        }
    }

    private static string Called(Instruction call) => ((MethodReference)call.Operand) is var method ? $"{method.DeclaringType.FullName}.{method.Name}" : string.Empty;

    /// <summary>An instruction by what it does: where it jumps by how far that is, whatever its form, and a string, a type or a member by what it says.</summary>
    private static string Said(Instruction each)
    {
        string does = each.OpCode.Name.EndsWith(".s", StringComparison.Ordinal) ? each.OpCode.Name[..^2] : each.OpCode.Name;
        return each.Operand switch
        {
            null => does,
            Instruction to => $"{does} {Steps(each, to)}",
            Instruction[] all => $"{does} {string.Join(',', all.Select(to => Steps(each, to)))}",
            VariableDefinition variable => $"{does} {variable.Index}",
            ParameterDefinition parameter => $"{does} {parameter.Index}",
            MemberReference member => $"{does} {member.FullName}",
            object other => string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{does} {other}"),
        };
    }

    private static int Steps(Instruction from, Instruction to)
    {
        int steps = 0;
        for (Instruction? at = from.Offset <= to.Offset ? from : to, end = from.Offset <= to.Offset ? to : from; at is not null && at != end; at = at.Next)
        {
            steps++;
        }
        return from.Offset <= to.Offset ? steps : -steps;
    }
}
