using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using Passenger.Debugger;
using Passenger.Debugger.ExpressionEvaluator.Compiler;

namespace Passenger.UnitTests.Debugger;

/// <summary>A name in metadata read for what the C# or the Visual Basic compiler made it for, and the code's own names left as
/// they are.</summary>
public sealed class MadeNamesTests
{
    [Fact]
    public void A_name_says_what_its_compiler_made_it_for_and_the_variable_it_carries() => Cases.Each<(string Name, int Kind, string? Variable, int? Slot)>(
    [
        ("amount", (int)MadeKind.None, null, null),
        ("_Total", (int)MadeKind.None, null, null),
        ("<>c__DisplayClass1_0", (int)MadeKind.Closure, null, null),
        ("_Closure$__15-0", (int)MadeKind.Closure, null, null),
        ("<LoadAsync>d__1", (int)MadeKind.StateMachine, null, null),
        ("VB$StateMachine_16_Lines", (int)MadeKind.StateMachine, null, null),
        ("<Total>b__0_0", (int)MadeKind.Lambda, null, null),
        ("_Lambda$__0-0", (int)MadeKind.Lambda, null, null),
        ("<>4__this", (int)MadeKind.This, null, null),
        ("$VB$Me", (int)MadeKind.This, null, null),
        ("$VB$NonLocal_$VB$Closure_2", (int)MadeKind.Link, null, null),
        ("$VB$ResumableLocal_$VB$Closure_$0", (int)MadeKind.Link, null, 0),
        ("<total>5__2", (int)MadeKind.Variable, "total", 1),
        ("$VB$ResumableLocal_i$2", (int)MadeKind.Variable, "i", 2),
        ("$VB$Local_amount", (int)MadeKind.Variable, "amount", null),
        ("$P_count", (int)MadeKind.Other, null, null),
        ("$W2", (int)MadeKind.Other, null, null),
        ("$State", (int)MadeKind.Other, null, null),
    ], row => Assert.Equal(new MadeName((MadeKind)row.Kind, row.Variable, row.Slot), MadeName.Of(row.Name)));

    /// <summary>In a module's metadata too, whose other names stand as they are; one holding none is left alone.</summary>
    [Fact]
    public unsafe void A_name_no_expression_can_hold_is_spelled_so_one_can_and_as_long()
    {
        Assert.Equal("_VB_ResumableLocal_i_2", SpelledNames.Of("$VB$ResumableLocal_i$2"));
        Assert.Equal("_Closure$__15-0", SpelledNames.Of("_Closure$__15-0"));
        string[] names = ["$VB$Local_amount", "$STATIC$AddLine$20288E$calls", "$State", "amount"];
        byte[] metadata = Metadata(names);
        fixed (byte* at = metadata)
        {
            byte[] spelled = SpelledNames.In((nint)at, metadata.Length)!;
            fixed (byte* anew = spelled)
            {
                MetadataReader reader = new(anew, spelled.Length);
                Assert.Equal(["_VB_Local_amount", "_STATIC_AddLine_20288E_calls", "$State", "amount"], reader.FieldDefinitions.Select(field => reader.GetString(reader.GetFieldDefinition(field).Name)));
            }
        }
        byte[] plain = Metadata("$State", "amount");
        fixed (byte* at = plain)
        {
            Assert.Null(SpelledNames.In((nint)at, plain.Length));
        }

        // Every module evaluated in reads one copy of an update's metadata, as what was compiled against it points into that one.
        SpelledUpdates updates = new();
        byte[] updated = Pinned(metadata), other = Pinned(metadata);
        byte[] held = updates.Of(updated);
        Assert.NotSame(updated, held);
        Assert.Same(held, updates.Of(updated));
        Assert.NotSame(held, updates.Of(other));
        byte[] unspelled = Pinned(plain);
        Assert.Same(unspelled, updates.Of(unspelled));

        static byte[] Pinned(byte[] of)
        {
            byte[] pinned = GC.AllocateUninitializedArray<byte>(of.Length, pinned: true);
            of.CopyTo(pinned, 0);
            return pinned;
        }

        static byte[] Metadata(params string[] fields)
        {
            MetadataBuilder made = new();
            made.AddModule(0, made.GetOrAddString("Shop.dll"), made.GetOrAddGuid(Guid.NewGuid()), default, default);
            foreach (string field in fields)
            {
                made.AddFieldDefinition(System.Reflection.FieldAttributes.Public, made.GetOrAddString(field), made.GetOrAddBlob(new byte[] { 6, 8 }));
            }
            made.AddTypeDefinition(default, default, made.GetOrAddString("<Module>"), default, MetadataTokens.FieldDefinitionHandle(1), MetadataTokens.MethodDefinitionHandle(1));
            BlobBuilder written = new();
            new MetadataRootBuilder(made).Serialize(written, 0, 0);
            return written.ToArray();
        }
    }

    /// <summary>A Static local is told from another method's of its name by the signature between, each byte in as few digits
    /// as it takes.</summary>
    [Fact]
    public void A_Static_local_is_its_methods_alone()
    {
        byte[] signature = [0x20, 0x02, 0x08, 0x08, 0x0E];
        Assert.Equal("calls", MadeName.StaticLocal("$STATIC$AddLine$20288E$calls", "AddLine", signature));
        Assert.Null(MadeName.StaticLocal("$STATIC$AddLine$20288E$calls$Init", "AddLine", signature));
        Assert.Null(MadeName.StaticLocal("$STATIC$AddLine$20018$calls", "AddLine", signature));
        Assert.Null(MadeName.StaticLocal("calls", "AddLine", signature));
    }
}
