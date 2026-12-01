using System.Reflection;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;
using Passenger.Debugger.Interop;

namespace Passenger.UnitTests.Debugger;

/// <summary>The wrappers of the runtime's debugger's interface pointers: what each interface says of itself is read from its
/// attributes once, however many wrappers ask, so the casts a value read makes on the fresh wrappers of its values read
/// no attributes, where the runtime's own strategy reads them for each wrapper and each interface it lacks.</summary>
public sealed partial class InterfaceWrappersTests
{
    [Fact]
    public void An_interfaces_details_are_read_once_so_a_fresh_wrappers_casts_read_no_attributes() => Cases.All(
        ("an interface's details are read once however often they are asked, a type that is none alike", () =>
        {
            KeptDetails kept = new(StrategyBasedComWrappers.DefaultIUnknownInterfaceDetailsStrategy);
            for (int asked = 0; asked < 5; asked++)
            {
                kept.GetIUnknownDerivedDetails(typeof(ICorDebugValue).TypeHandle);
                kept.GetIUnknownDerivedDetails(typeof(ICorDebugReferenceValue).TypeHandle);
                kept.GetIUnknownDerivedDetails(typeof(string).TypeHandle);
            }
            Assert.True(kept.Reads == 3 && kept.GetIUnknownDerivedDetails(typeof(ICorDebugValue).TypeHandle)?.Iid == typeof(ICorDebugValue).GUID
                && kept.GetIUnknownDerivedDetails(typeof(string).TypeHandle) is null,
                $"Three types asked five times each were read {kept.Reads} times, where each is read once and kept, an interface's IID as it declares it");
        }),
        ("a fresh wrapper's casts allocate less than the runtime's own strategy's by an interface's attributes read", () =>
        {
            long attributes = Allocated(() => typeof(ICorDebugBoxValue).GetCustomAttribute(typeof(IUnknownDerivedAttribute<,>)));
            long ours = PerWrapper(InterfaceWrappers.Instance);
            long runtimes = PerWrapper(new StrategyBasedComWrappers());
            Assert.True(ours + attributes <= runtimes,
                $"A fresh wrapper's casts allocated {ours} bytes through InterfaceWrappers and {runtimes} through the runtime's own strategy, where reading "
                + $"an interface's attributes allocates {attributes}: every value a read wraps reads them again, a sixth of what it costs");
        }));

    /// <summary>What a fresh wrapper of a native object costs as a value read uses one: cast to a reference value, to a box,
    /// which it is not, and called once; the first wrapper not counted, as it loads what every other then finds.</summary>
    private static long PerWrapper(ComWrappers wrappers)
    {
        const int Count = 33;
        nint[] natives = [.. Enumerable.Range(0, Count).Select(_ => Native())];
        try
        {
            Use(wrappers, natives[0]);
            long allocated = Allocated(() =>
            {
                for (int at = 1; at < Count; at++)
                {
                    Use(wrappers, natives[at]);
                }
            });
            return allocated / (Count - 1);
        }
        finally
        {
            foreach (nint native in natives)
            {
                Marshal.Release(native);
            }
        }

        static void Use(ComWrappers wrappers, nint native)
        {
            object wrapper = wrappers.GetOrCreateObjectForComInstance(native, CreateObjectFlags.UniqueInstance);
            Assert.True(wrapper is ICorDebugReferenceValue && wrapper is not ICorDebugBoxValue && ((ICorDebugValue)wrapper).TryGetSize(out uint size) == 0 && size == 8,
                "The stand-in's wrapper did not read as a reference value of 8 bytes");
        }
    }

    /// <summary>A new stand-in as native code holds it, through its pointer.</summary>
    private static unsafe nint Native() => (nint)InterfacePointers<ICorDebugValue>.ConvertToUnmanaged(new StandIn());

    private static long Allocated(Action action)
    {
        long before = GC.GetAllocatedBytesForCurrentThread();
        action();
        return GC.GetAllocatedBytesForCurrentThread() - before;
    }

    /// <summary>A reference value of the program, as the runtime's debugger hands one out, its calls answered here.</summary>
    [GeneratedComClass]
    private sealed partial class StandIn : ICorDebugReferenceValue
    {
        public int TryGetType(out CorElementType pType)
        {
            pType = CorElementType.CLASS;
            return 0;
        }

        public int TryGetSize(out uint pSize)
        {
            pSize = 8;
            return 0;
        }

        public int TryGetAddress(out CORDB_ADDRESS pAddress)
        {
            pAddress = default;
            return 0;
        }

        public int TryCreateBreakpoint(out ICorDebugValueBreakpoint ppBreakpoint)
        {
            ppBreakpoint = null!;
            return unchecked((int)0x80004001);
        }

        public int TryIsNull([MarshalAs(UnmanagedType.Bool)] out bool pbNull)
        {
            pbNull = false;
            return 0;
        }

        public int TryGetValue(out CORDB_ADDRESS pValue)
        {
            pValue = default;
            return 0;
        }

        public int TrySetValue(CORDB_ADDRESS value) => 0;

        public int TryDereference(out ICorDebugValue ppValue)
        {
            ppValue = this;
            return 0;
        }

        public int TryDereferenceStrong(out ICorDebugValue ppValue)
        {
            ppValue = this;
            return 0;
        }
    }
}
