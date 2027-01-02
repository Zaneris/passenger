using System.Runtime;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.Extensions.Logging;
using PublicModel = Microsoft.CodeAnalysis.CSharp.Symbols.PublicModel;

namespace Passenger.Roslyn.Extension;

/// <summary>The server's heap collected whole and given back to the system once its work stops. A process that allocates
/// nothing never collects, so what a burst of work committed (every project analysed again after a change, a reload) stays
/// the server's for as long as it then sits idle, days in an agent's session, while the system pages it out (#3356).
/// Looked at every <see cref="Every"/>: <see cref="QuietLooks"/> looks in a row finding the server allocated less than
/// <see cref="Quiet"/>, after it allocated a quarter of what it held then since it was last collected (<see cref="Collects"/>),
/// let go of the bound files analyses kept and of what libraries' symbols keep of compilations, and collect it compacting, its
/// free memory decommitted. Any thread.</summary>
internal static class IdleCollection
{
    /// <summary>How often the server's allocations are looked at.</summary>
    internal static readonly TimeSpan Every = TimeSpan.FromSeconds(10);

    /// <summary>How many looks in a row find the server quiet before it is collected: no person waits on it by then.</summary>
    internal const int QuietLooks = 3;

    /// <summary>The most the server allocates between two looks while it does no work (Passenger's checks, a log line).</summary>
    internal const long Quiet = 16L * 1024 * 1024;

    /// <summary>The least the server allocates between two collections for its quiet to be worth one, however little it holds.</summary>
    internal const long WorkedLeast = 64L * 1024 * 1024;

    /// <summary>Clears the table where each analysis's copy of a compilation keeps its files' bound models while anything
    /// holds the copy (Roslyn's CachingSemanticModelProvider): its entries' type is the server's own, so it is reached as an
    /// object.</summary>
    private static readonly Action ClearModels = Cleared(CachingSemanticModelProvider.s_providerCache);

    private static Microsoft.CodeAnalysis.Workspace? followed;
    private static readonly Lock Gate = new();
    private static Timer? timer;
    private static ILogger? log;
    private static long lookedAt;
    private static long collectedAt;
    private static long heldAfter;
    private static int quietLooks;

    /// <summary>Begins looking, once for the server's life, over the workspace of its projects; what it collects said in the server's log.</summary>
    public static void Begin(ILogger logger, Microsoft.CodeAnalysis.Workspace workspace)
    {
        lock (Gate)
        {
            if (timer is not null)
            {
                return;
            }
            log = logger;
            followed = workspace;
            lookedAt = collectedAt = GC.GetTotalAllocatedBytes();
            timer = new Timer(static _ => Look(), null, Every, Timeout.InfiniteTimeSpan);
        }
    }

    /// <summary>Whether a look collects: <paramref name="quiet"/> looks in a row found the server quiet, and since its last
    /// collection, after which it held <paramref name="held"/> bytes, it allocated <paramref name="sinceCollected"/>: a
    /// quarter of what it held, at least <see cref="WorkedLeast"/>, so its pause stays a small part of the work before.</summary>
    internal static bool Collects(int quiet, long sinceCollected, long held) => quiet >= QuietLooks && sinceCollected >= Math.Max(WorkedLeast, held / 4);

    private static void Look()
    {
        try
        {
            long allocated = GC.GetTotalAllocatedBytes();
            quietLooks = allocated - lookedAt < Quiet ? quietLooks + 1 : 0;
            lookedAt = allocated;
            if (Collects(quietLooks, allocated - collectedAt, heldAfter))
            {
                Collect();
            }
        }
        finally
        {
            timer?.Change(Every, Timeout.InfiniteTimeSpan);
        }
    }

    private static Action Cleared(object table) => table.GetType().GetMethod(nameof(System.Runtime.CompilerServices.ConditionalWeakTable<object, object>.Clear))!.CreateDelegate<Action>(table);

    /// <summary>Empties the table in which each library's System.Array keeps what it implements of the interfaces it was asked about:
    /// a library's symbols are shared by every compilation, and a collection of a source file's type asked about holds that
    /// file's whole compilation, long gone (dotnet/roslyn#77220). Filled again as it is asked, as the compiler fills it.</summary>
    private static void EmptyArrayTables()
    {
        foreach (Project project in followed?.CurrentSolution.Projects ?? [])
        {
            if (project.TryGetCompilation(out Compilation? compilation) && compilation.GetSpecialType(SpecialType.System_Array) is PublicModel.NamedTypeSymbol array)
            {
                array.UnderlyingNamedTypeSymbol._lazyInterfaceInfo?._implementationForInterfaceMemberMap?.Clear();
            }
        }
    }

    private static void Collect()
    {
        long committed = GC.GetGCMemoryInfo().TotalCommittedBytes;
        ClearModels();
        EmptyArrayTables();
        GCSettings.LargeObjectHeapCompactionMode = GCLargeObjectHeapCompactionMode.CompactOnce;
        GC.Collect(GC.MaxGeneration, GCCollectionMode.Aggressive, blocking: true, compacting: true);
        GCMemoryInfo after = GC.GetGCMemoryInfo(GCKind.FullBlocking);
        lookedAt = collectedAt = GC.GetTotalAllocatedBytes();
        heldAfter = after.HeapSizeBytes;
        quietLooks = 0;
        log?.LogInformation(ServerNotes.Collected + ": {Heap} MB live, {Committed} MB committed, from {Before} MB", after.HeapSizeBytes >> 20,
            after.TotalCommittedBytes >> 20, committed >> 20);
    }
}
