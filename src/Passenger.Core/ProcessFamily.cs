using System.Diagnostics;
using System.Runtime.Versioning;
using Microsoft.Win32.SafeHandles;

namespace Passenger.Core;

/// <summary>On Windows, a process and everything it started that runs now, each held, so its id stays its own and its end is
/// heard however it comes.</summary>
[SupportedOSPlatform("windows")]
public sealed class ProcessFamily : IDisposable
{
    private readonly List<SafeProcessHandle> held;

    private ProcessFamily(IReadOnlyCollection<int> ids, List<SafeProcessHandle> held) => (Ids, this.held) = (ids, held);

    public IReadOnlyCollection<int> Ids { get; }

    /// <summary>A child's family; null where it has ended.</summary>
    public static ProcessFamily? Of(Process process) => ProcessTree.Held(process.Id) is (var ids, { } held) ? new ProcessFamily(ids, held) : null;

    /// <summary>Whether each of it has ended, waited for until <paramref name="limit"/>. Any thread but the window's.</summary>
    public bool EndsWithin(TimeSpan limit)
    {
        Deadline waited = Deadline.In(limit);
        return held.All(process => Kernel32.WaitForSingleObject(process, (uint)Math.Ceiling(waited.Left.TotalMilliseconds)) == 0);
    }

    public void Dispose() => held.ForEach(process => process.Dispose());
}
