using System.Buffers.Binary;
using System.Reflection.Emit;

namespace Passenger.WindowsForms.Build;

/// <summary>Where a method's code uses a member a helper stands in for so that the helper can take its place, by the instruction alone:
/// each is as long after as before.</summary>
internal static class Swaps
{
    /// <summary>Each use of a member there is a helper for: where in the code its instruction begins, and the member's number. A
    /// constructor is one where it makes an object, not where another calls it for its own; a virtual member where it is called as one,
    /// not where an override calls the one it overrides; a static one also where it is given as a delegate.</summary>
    public static IEnumerable<(int At, OpCode Does, int Token, Helpers.Helper Helper)> In(byte[] code, Func<int, (Helpers.Helper Helper, bool IsStatic)?> helped)
    {
        bool constrained = false;
        foreach ((int at, OpCode does) in Instructions.Of(code))
        {
            bool isUse = does == OpCodes.Call || does == OpCodes.Callvirt || does == OpCodes.Newobj || does == OpCodes.Ldftn;
            if (isUse && !constrained)
            {
                int token = BinaryPrimitives.ReadInt32LittleEndian(code.AsSpan(at + does.Size));
                if (helped(token) is var (helper, isStatic) && Takes(does, helper, isStatic))
                {
                    yield return (at, does, token, helper);
                }
            }
            constrained = does == OpCodes.Constrained;
        }
    }

    private static bool Takes(OpCode does, Helpers.Helper helper, bool isStatic) =>
        helper.MakesObject ? does == OpCodes.Newobj : isStatic ? does == OpCodes.Call || does == OpCodes.Ldftn : does == OpCodes.Callvirt || (does == OpCodes.Call && !helper.IsVirtual);

    /// <summary>Has the instruction at a place use a helper instead.</summary>
    public static void Swap(Span<byte> code, int at, OpCode does, int helper)
    {
        if (does != OpCodes.Ldftn)
        {
            code[at] = (byte)OpCodes.Call.Value;
        }
        BinaryPrimitives.WriteInt32LittleEndian(code[(at + does.Size)..], helper);
    }
}
