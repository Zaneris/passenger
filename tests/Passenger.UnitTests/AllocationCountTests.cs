using System.Diagnostics.Tracing;
using System.Reflection;
using System.Runtime;
using System.Runtime.Loader;

namespace Passenger.UnitTests;

/// <summary>What the tests holding code to what it allocates read: a thread's own count of the bytes it allocated, which a
/// collection must leave as it was for a thread that allocated nothing meanwhile, and which no class beside them may add to
/// by unloading a load context or listening to an event source.</summary>
public class AllocationCountTests
{
    private static byte[]? taken;

    /// <summary>A background collection's mark would end while this thread holds the fresh allocation context it took as the
    /// collection began, and count the context's unused rest against it.</summary>
    [Fact]
    public void A_collection_counts_nothing_against_a_thread_that_allocated_nothing()
    {
        Assert.False(GCSettings.LatencyMode == GCLatencyMode.Interactive, "Collections here run in the background: a test's count of what it allocated may take in up to 8 KB it never did");
        GC.Collect(2, GCCollectionMode.Forced, blocking: false);
        taken = new byte[64];
        long before = GC.GetAllocatedBytesForCurrentThread();
        GC.Collect(2, GCCollectionMode.Forced, blocking: true);
        long counted = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.True(counted == 0, $"A collection counted {counted:N0} bytes against a thread that allocated nothing: a test holding code to allocating nothing fails on bytes it never made");
        Assert.NotNull(taken);
    }

    /// <summary>A class that unloads a load context or makes an event listener runs in the Alone collection, after the rest:
    /// as each context's loader allocator goes, the runtime's cast cache is emptied, and a thread beside it whose cast misses
    /// builds it again as its own allocation; while a listener listens, each event a thread beside it writes to the source
    /// (the shared pool's rents) is told to the listener on that thread, as its allocation. Read from the built tests' code, a
    /// lambda's or a state machine's with the class it is written in.</summary>
    [Fact]
    public void Every_class_unloading_a_load_context_or_listening_to_events_runs_alone()
    {
        MethodInfo unload = typeof(AssemblyLoadContext).GetMethod(nameof(AssemblyLoadContext.Unload))!;
        SortedSet<string> alone = new(StringComparer.Ordinal);
        SortedSet<string> beside = new(StringComparer.Ordinal);
        (int Unloads, int Listens) found = (0, 0);
        foreach (Type type in typeof(AllocationCountTests).Assembly.GetTypes().Where(type => !typeof(EventListener).IsAssignableFrom(type)))
        {
            Type outermost = BuiltCalls.Outermost(type);
            bool runsAlone = outermost.GetCustomAttributes(inherit: true).OfType<Xunit.v3.ICollectionAttribute>().Any(collection => collection.Name == Alone.Name);
            foreach (MethodBase method in BuiltCalls.Declared(type))
            {
                foreach ((MethodBase called, _) in BuiltCalls.Of(method))
                {
                    bool unloads = unload.Equals(called);
                    bool listens = called is ConstructorInfo && typeof(EventListener).IsAssignableFrom(called.DeclaringType);
                    if (unloads || listens)
                    {
                        found = (found.Unloads + (unloads ? 1 : 0), found.Listens + (listens ? 1 : 0));
                        (runsAlone ? alone : beside).Add($"{outermost.Name}, in {type.Name}.{method.Name}, {(unloads ? "unloading a load context" : $"making a {called.DeclaringType!.Name}")}");
                    }
                }
            }
        }
        Assert.True(found.Unloads > 0 && found.Listens > 0, "No class was found unloading a load context or making an event listener, so the built tests' calls were not read");
        Assert.True(beside.Count == 0, "A class unloading a load context or listening to an event source runs beside the tests holding code to what their thread "
            + "allocates: once collected, each context empties the runtime's cast cache, and a test's thread casting next builds it again, up to 98 KB counted "
            + "as the test's own; while a listener listens, each event a test's thread writes to its source is told to it there, as the test's allocation. "
            + "Mark the class [Collection(Alone.Name)]:\n" + string.Join('\n', beside));
    }
}
