using System.Buffers.Binary;
using System.Reflection;
using System.Reflection.Emit;

namespace Passenger.WindowsForms.Build;

/// <summary>A method's code read an instruction at a time, so no operand is taken for one.</summary>
internal static class Instructions
{
    private const byte Long = 0xFE;

    private static readonly Dictionary<short, OpCode> Known = typeof(OpCodes).GetFields(BindingFlags.Public | BindingFlags.Static).Select(field => (OpCode)field.GetValue(null)!).ToDictionary(each => each.Value);

    public static IEnumerable<(int At, OpCode Does)> Of(byte[] code)
    {
        for (int at = 0; at < code.Length;)
        {
            short value = code[at] == Long ? (short)((Long << 8) | code[at + 1]) : code[at];
            OpCode does = Known.TryGetValue(value, out OpCode found) ? found : throw new EditException($"code holds an instruction no one knows (0x{value:X})");
            yield return (at, does);
            int operand = at + does.Size;
            at = operand + does.OperandType switch
            {
                OperandType.InlineNone => 0,
                OperandType.ShortInlineBrTarget or OperandType.ShortInlineI or OperandType.ShortInlineVar => 1,
                OperandType.InlineVar => 2,
                OperandType.InlineI8 or OperandType.InlineR => 8,
                OperandType.InlineSwitch => 4 + (4 * BinaryPrimitives.ReadInt32LittleEndian(code.AsSpan(operand))),
                _ => 4,
            };
        }
    }
}
