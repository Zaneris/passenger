using System.Buffers.Binary;
using System.Reflection;
using System.Reflection.Emit;

namespace Passenger.Profiler;

/// <summary>The calls a method's IL makes, by where each is and the token of what it calls.</summary>
internal static class IlCalls
{
    /// <summary>What follows each instruction of IL, by the instruction's value.</summary>
    private static readonly Dictionary<short, OperandType> Operands = typeof(OpCodes).GetFields(BindingFlags.Public | BindingFlags.Static)
        .Select(field => field.GetValue(null)).OfType<OpCode>().ToDictionary(code => code.Value, code => code.OperandType);

    /// <summary>The calls and object creations of some IL, in its order; those before an instruction that is none of IL's, or
    /// that the IL ends within, as a damaged module's may.</summary>
    public static IReadOnlyList<(int Offset, int Token)> In(ReadOnlySpan<byte> il)
    {
        List<(int, int)> calls = [];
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
            if (code == OpCodes.Call.Value || code == OpCodes.Callvirt.Value || code == OpCodes.Newobj.Value)
            {
                calls.Add((offset, BinaryPrimitives.ReadInt32LittleEndian(il[at..])));
            }
            at += (int)size;
        }
        return calls;
    }
}
