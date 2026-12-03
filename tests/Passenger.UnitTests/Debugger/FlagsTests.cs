using System.Globalization;
using Passenger.Debugger;
using Passenger.Debugger.Interop;

namespace Passenger.UnitTests.Debugger;

/// <summary>A [Flags] enum's value named by its members, as Variables shows it: each member and the value read as their
/// underlying type's bits, so a negative member takes part as its bits.</summary>
public class FlagsTests
{
    private static readonly (string Name, object? Literal)[] Access = [("None", 0), ("Read", 1), ("Write", 2), ("Run", 4), ("All", -1)];

    private static readonly (string Name, object? Literal)[] Wide = [("Low", 1L), ("Top", long.MinValue)];

    [Fact]
    public void A_flags_value_is_named_by_the_members_its_bits_hold_and_one_they_leave_bits_of_is_shown_as_it_is() => Cases.All(
        ("a combination of a flags enum with a negative member is named by its members", () => Assert.Equal("Read | Write | Run", ManagedDebugger.FlagsOf(Access, "7"))),
        ("a value its members leave bits of is shown as it is", () => Assert.Equal("-2", ManagedDebugger.FlagsOf(Access, "-2"))),
        ("a negative value is named by the members its bits hold", () =>
            Assert.Equal("Low | Top", ManagedDebugger.FlagsOf(Wide, (long.MinValue + 1).ToString(CultureInfo.InvariantCulture)))),
        ("a negative value is named by its members under a culture writing another minus", () =>
        {
            CultureInfo was = CultureInfo.CurrentCulture;
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("sv-SE");
            try
            {
                Assert.Equal("All", ManagedDebugger.NameOf(Access, ManagedDebugger.PrimitiveText(CorElementType.I4, BitConverter.GetBytes(-1))));
                Assert.Equal("Low | Top", ManagedDebugger.FlagsOf(Wide, ManagedDebugger.PrimitiveText(CorElementType.I8, BitConverter.GetBytes(long.MinValue + 1))));
            }
            finally
            {
                CultureInfo.CurrentCulture = was;
            }
        }));
}
