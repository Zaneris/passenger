using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;

namespace Passenger.Debugger.Interop;

/// <summary>The one ComWrappers that wraps every interface pointer of the runtime's debugger the engine holds, each
/// interface of this assembly marshalled through it (<see cref="InterfacePointers{T}"/>): a wrapper's first call through an
/// interface, and each cast to one, asks <see cref="Details"/>, which reads each interface's attributes once.</summary>
public sealed class InterfaceWrappers : StrategyBasedComWrappers
{
    public static InterfaceWrappers Instance { get; } = new();

    /// <summary>What each interface says of itself, read once from its attributes as the runtime's own strategy reads them.</summary>
    public static KeptDetails Details { get; } = new(DefaultIUnknownInterfaceDetailsStrategy);

    protected override IIUnknownInterfaceDetailsStrategy GetOrCreateInterfaceDetailsStrategy() => Details;
}

/// <summary>An interface's details (its IID and the implementation the generator wrote for it) and a class's interfaces
/// exposed to native code, each read once from <paramref name="read"/> and kept: the runtime's own strategy reads a type's
/// attributes again for each new wrapper, and for every cast that finds the interface missing.</summary>
public sealed class KeptDetails(IIUnknownInterfaceDetailsStrategy read) : IIUnknownInterfaceDetailsStrategy
{
    private readonly ConcurrentDictionary<RuntimeTypeHandle, IIUnknownDerivedDetails?> interfaces = new();
    private readonly ConcurrentDictionary<RuntimeTypeHandle, IComExposedDetails?> classes = new();
    private int reads;

    /// <summary>How many times a type's details were read rather than found kept.</summary>
    public int Reads => reads;

    public IIUnknownDerivedDetails? GetIUnknownDerivedDetails(RuntimeTypeHandle type) =>
        interfaces.TryGetValue(type, out IIUnknownDerivedDetails? kept) ? kept : interfaces.GetOrAdd(type, Read(read.GetIUnknownDerivedDetails, type));

    public IComExposedDetails? GetComExposedTypeDetails(RuntimeTypeHandle type) =>
        classes.TryGetValue(type, out IComExposedDetails? kept) ? kept : classes.GetOrAdd(type, Read(read.GetComExposedTypeDetails, type));

    private T Read<T>(Func<RuntimeTypeHandle, T> reading, RuntimeTypeHandle type)
    {
        Interlocked.Increment(ref reads);
        return reading(type);
    }
}

/// <summary>An interface pointer of the runtime's debugger as the engine holds it: wrapped by <see cref="InterfaceWrappers"/>,
/// once for each native object, so a module or a thread reached two ways is one object; and the engine's own objects
/// (its callback) handed to the runtime through the same wrappers.</summary>
[CustomMarshaller(typeof(CustomMarshallerAttribute.GenericPlaceholder), MarshalMode.Default, typeof(InterfacePointers<>))]
public static unsafe class InterfacePointers<T>
{
    private static readonly Guid? Iid = InterfaceWrappers.Details.GetIUnknownDerivedDetails(typeof(T).TypeHandle)?.Iid;

    public static void* ConvertToUnmanaged(T? managed)
    {
        if (managed is null)
        {
            return null;
        }
        if (!ComWrappers.TryGetComInstance(managed, out nint unknown))
        {
            unknown = InterfaceWrappers.Instance.GetOrCreateComInterfaceForObject(managed, CreateComInterfaceFlags.None);
        }
        if (Iid is not { } iid)
        {
            return (void*)unknown;
        }
        int asked = Marshal.QueryInterface(unknown, in iid, out nint pointer);
        Marshal.Release(unknown);
        return asked == 0 ? (void*)pointer : throw new InvalidCastException($"The object is no {typeof(T).Name} ({iid:B})");
    }

    public static T? ConvertToManaged(void* unmanaged) =>
        unmanaged is null ? default : (T)InterfaceWrappers.Instance.GetOrCreateObjectForComInstance((nint)unmanaged, CreateObjectFlags.Unwrap);

    public static void Free(void* unmanaged)
    {
        if (unmanaged is not null)
        {
            Marshal.Release((nint)unmanaged);
        }
    }
}

/// <summary>An interface pointer wrapped anew by <see cref="InterfaceWrappers"/> whatever wrapped its object before: a
/// module's metadata, which the engine holds apart from the module that gave it.</summary>
[CustomMarshaller(typeof(CustomMarshallerAttribute.GenericPlaceholder), MarshalMode.ManagedToUnmanagedOut, typeof(UniqueInterfacePointers<>))]
public static unsafe class UniqueInterfacePointers<T>
{
    public static T? ConvertToManaged(void* unmanaged) =>
        unmanaged is null ? default : (T)InterfaceWrappers.Instance.GetOrCreateObjectForComInstance((nint)unmanaged, CreateObjectFlags.UniqueInstance);

    public static void Free(void* unmanaged)
    {
        if (unmanaged is not null)
        {
            Marshal.Release((nint)unmanaged);
        }
    }
}
