using System.Collections.Concurrent;
using Passenger.Host;

namespace Passenger.Workspace;

/// <summary>One window's checks of the inputs of evaluations and design-time builds. The two passes often
/// walk the same folders. A result can serve both only if both passes had begun when the input was read.</summary>
internal sealed class ProjectChecks(Func<Stamp, bool> read)
{
    private readonly object gate = new();
    private Pass? waiting;

    /// <summary>A pass on a worker thread. A pass running alone reads directly, keeping no stamps.</summary>
    public Pass Begin()
    {
        Pass pass = new(this, read);
        lock (gate)
        {
            if (waiting is { } other)
            {
                // Start empty even if the other pass is halfway through. An earlier read can already be stale.
                other.Shared = pass.Shared = new ConcurrentDictionary<Stamp, bool>();
                waiting = null;
            }
            else
            {
                waiting = pass;
            }
        }

        return pass;
    }

    internal sealed class Pass(ProjectChecks owner, Func<Stamp, bool> read) : IDisposable
    {
        internal volatile ConcurrentDictionary<Stamp, bool>? Shared;

        public bool Holds(Stamp stamp) => Shared?.GetOrAdd(stamp, read) ?? read(stamp);

        public void Dispose()
        {
            lock (owner.gate)
            {
                if (owner.waiting == this)
                {
                    owner.waiting = null;
                }
            }
        }
    }
}
