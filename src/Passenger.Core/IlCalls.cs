using System.Buffers.Binary;
using System.Reflection;
using System.Reflection.Emit;

namespace Passenger.Core;

/// <summary>The calls a method's IL makes, and all else it names, by where each is and the token of what it calls or names.</summary>
public static class IlCalls
{
    /// <summary>What follows each instruction of IL, by the instruction's value.</summary>
    private static readonly Dictionary<short, OperandType> Operands = typeof(OpCodes).GetFields(BindingFlags.Public | BindingFlags.Static)
        .Select(field => field.GetValue(null)).OfType<OpCode>().ToDictionary(code => code.Value, code => code.OperandType);

    /// <summary>The calls and object creations of some IL, in its order; those before an instruction that is none of IL's, or
    /// that the IL ends within, as a damaged module's may.</summary>
    public static IReadOnlyList<(int Offset, int Token)> In(ReadOnlySpan<byte> il) =>
        [.. Naming(il).Where(n => n.Code == OpCodes.Call.Value || n.Code == OpCodes.Callvirt.Value || n.Code == OpCodes.Newobj.Value).Select(n => (n.Offset, n.Token))];

    /// <summary>Every instruction of some IL that names a member or a type (a call, a field read, a delegate's method, a typeof),
    /// in its order, as far as the IL reads.</summary>
    public static IReadOnlyList<(int Offset, short Code, int Token)> Naming(ReadOnlySpan<byte> il)
    {
        List<(int, short, int)> naming = [];
        int at = 0;
        while (at < il.Length)
        {
            int offset = at;
            // An instruction of two bytes begins with 0xFE.
            bool wide = il[at] == 0xFE && at + 1 < il.Length;
            short code = wide ? unchecked((short)(0xFE00 | il[at + 1])) : il[at];
            at += wide ? 2 : 1;
            if (!Operands.TryGetValue(code, out OperandType operand))
            {
                break;
            }
            long size = operand switch
            {
                OperandType.InlineNone => 0,
                OperandType.ShortInlineI or OperandType.ShortInlineVar or OperandType.ShortInlineBrTarget => 1,
                OperandType.InlineVar => 2,
                OperandType.InlineI8 or OperandType.InlineR => 8,
                OperandType.InlineSwitch when at + 4 <= il.Length => 4 + (4L * BinaryPrimitives.ReadUInt32LittleEndian(il[at..])),
                _ => 4,
            };
            if (size > il.Length - at)
            {
                break;
            }
            if (operand is OperandType.InlineMethod or OperandType.InlineField or OperandType.InlineType or OperandType.InlineTok)
            {
                naming.Add((offset, code, BinaryPrimitives.ReadInt32LittleEndian(il[at..])));
            }
            at += (int)size;
        }
        return naming;
    }
}
