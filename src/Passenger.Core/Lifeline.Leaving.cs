using System.Globalization;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Microsoft.Win32.SafeHandles;

namespace Passenger.Core;

/// <summary>What a person's program leaves running as it ends by itself, let go of (<see cref="Leave"/>): its family is no
/// longer held once the child that ran it has gone, the group struck off the watchdog's list on macOS and Linux, the job
/// no longer ending its processes on Windows. While that child still runs (dotnet watch, a debug adapter), what an ended
/// program left is remembered and passed over by its kill.</summary>
internal static partial class Lifeline
{
    /// <summary>JobObjectBasicProcessIdList: how many processes a job holds, how many the answer lists, and their ids.</summary>
    private const int ProcessIdList = 3;

    /// <summary>What ended programs of a child's left running, by the child's id, each by its id and when it began.</summary>
    private static readonly Dictionary<int, HashSet<(int Id, long Began)>> Left = [];

    /// <summary>The children whose programs' leavings are held all the same, to end with Passenger (<see cref="TakePersons"/>).</summary>
    private static readonly HashSet<int> Kept = [];

    /// <summary>The children that build what they run, whose builds leave processes of their own for the next.</summary>
    private static readonly HashSet<int> Building = [];

    /// <summary>Takes on a child that is, or runs, a person's program: what it leaves is let go of (<see cref="Leave"/>), or
    /// <paramref name="kept"/> to end with Passenger, where no one could reach it; what a child that
    /// <paramref name="builds"/> leaves of its builds is never the person's.</summary>
    public static void TakePersons(int child, bool kept, bool builds)
    {
        lock (Gate)
        {
            // Of an earlier child of its id.
            Left.Remove(child);
            Kept.Remove(child);
            Building.Remove(child);
            if (kept)
            {
                Kept.Add(child);
            }
            if (builds)
            {
                Building.Add(child);
            }
        }
    }

    /// <summary>Lets go of what a program that ended by itself left running in the family of a child: all of it once the
    /// child has ended, but of one that <paramref name="runsOn"/> what is not of its own tree. What its builds left for the
    /// next is not the person's: passed over, and ended with the child. Gives the ids let go of.</summary>
    public static IReadOnlyList<int> Leave(int child, bool runsOn)
    {
        if (!Holds(child))
        {
            return [];
        }
        bool builds;
        bool kept;
        lock (Gate)
        {
            builds = Building.Contains(child);
            kept = Kept.Contains(child);
        }
        HashSet<int> family = Family(child);
        HashSet<int> own = runsOn ? Under(family, [child]) : [];
        int[] helpers = builds ? [.. family.Where(id => !own.Contains(id) && DotnetProcesses.ServesBuilds(id))] : [];
        (int Id, long Began)[] left = [.. family.Where(id => !own.Contains(id) && !helpers.Contains(id))
            .Select(id => (Id: id, Began: Began(id))).Where(each => each.Began is not null).Select(each => (each.Id, each.Began!.Value))];
        if (!runsOn && !kept)
        {
            foreach (int helper in helpers)
            {
                End(helper);
            }
            Release(child);
        }
        else if (left.Length > 0)
        {
            lock (Gate)
            {
                (CollectionsMarshal.GetValueRefOrAddDefault(Left, child, out _) ??= []).UnionWith(left);
            }
        }
        return [.. left.Select(each => each.Id)];
    }

    /// <summary>Stops holding a child's family, whose processes run on whatever ends Passenger.</summary>
    private static void Release(int child)
    {
        SafeFileHandle? job = null;
        lock (Gate)
        {
            Left.Remove(child);
            if (OperatingSystem.IsWindows())
            {
                Families.Remove(child, out job);
            }
            else if (Groups.Remove(child))
            {
                Tell(string.Create(CultureInfo.InvariantCulture, $"-{child}"));
            }
        }
        if (job is not null)
        {
            using (job)
            {
                JobLimits none = default;
                SetInformationJobObject(job, ExtendedLimitInformation, ref none, Marshal.SizeOf<JobLimits>());
            }
        }
    }

    /// <summary>Kills a child's family but what its ended programs left running (<see cref="Leave"/>) and what that started,
    /// which is let go of; false, nothing done, where they left nothing.</summary>
    private static bool KilledButLeft(int child)
    {
        HashSet<(int Id, long Began)> spared;
        bool kept;
        lock (Gate)
        {
            if (!Left.TryGetValue(child, out HashSet<(int, long)>? left))
            {
                return false;
            }
            spared = [.. left];
            kept = Kept.Contains(child);
        }
        // Again until none is left to kill: one forked as its parent was killed is in the family by the next look.
        for (int look = 0; look < Looks; look++)
        {
            HashSet<int> family = Family(child);
            HashSet<int> theirs = Under(family, [.. spared.Where(each => Began(each.Id) == each.Began).Select(each => each.Id)]);
            int[] ending = [.. family.Where(id => !theirs.Contains(id) && DotnetProcesses.Runs(id))];
            if (ending.Length == 0)
            {
                break;
            }
            foreach (int id in ending)
            {
                End(id);
            }
            Thread.Sleep(KillAgainEvery);
        }
        if (!kept)
        {
            Release(child);
        }
        return true;
    }

    /// <summary>How often a family is looked through for what is still to kill (<see cref="KilledButLeft"/>), at most.</summary>
    private const int Looks = 100;

    /// <summary>Kills one process, its runtime's files taken once it has gone.</summary>
    private static void End(int id)
    {
        RuntimeFiles? files = RuntimeFiles.Of(id);
        try
        {
            using System.Diagnostics.Process process = System.Diagnostics.Process.GetProcessById(id);
            process.Kill();
        }
        catch (Exception gone) when (gone is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            // It ended meanwhile.
        }
        if (files is not null)
        {
            Removing(BackgroundWork.Run(() => RemoveOnceGoneAsync([files])));
        }
    }

    /// <summary>The processes of a child's family now, the child among them while it runs.</summary>
    private static HashSet<int> Family(int child)
    {
        if (!OperatingSystem.IsWindows())
        {
            return [.. DotnetProcesses.InGroup(child)];
        }
        lock (Gate)
        {
            return Families.TryGetValue(child, out SafeFileHandle? job) ? InJob(job) : [];
        }
    }

    /// <summary>The processes of <paramref name="family"/> that are one of <paramref name="roots"/> or below one.</summary>
    private static HashSet<int> Under(HashSet<int> family, HashSet<int> roots)
    {
        if (roots.Count > 0)
        {
            (int Id, int? Parent)[] each = [.. family.Select(id => (id, DotnetProcesses.ParentOf(id)))];
            for (bool more = true; more;)
            {
                more = false;
                foreach ((int id, int? parent) in each)
                {
                    more |= parent is int by && roots.Contains(by) && roots.Add(id);
                }
            }
        }
        return roots;
    }

    /// <summary>When a process began, as the system numbers it, by which its id is known for its own; null for one gone.</summary>
    private static long? Began(int id)
    {
        if (!OperatingSystem.IsWindows())
        {
            return DotnetProcesses.StartKey(id);
        }
        using SafeProcessHandle process = Kernel32.OpenProcess(Kernel32.ProcessQueryLimitedInformation, false, (uint)id);
        return process.IsInvalid ? null : Kernel32.BeganAt(process);
    }

    [SupportedOSPlatform("windows")]
    private static unsafe HashSet<int> InJob(SafeFileHandle job)
    {
        for (int room = 64; ; room *= 4)
        {
            // Two counts of 32 bits, how many processes the job holds and how many are listed, then the ids, a pointer's size each.
            byte[] answer = new byte[2 * sizeof(uint) + room * sizeof(nuint)];
            fixed (byte* into = answer)
            {
                bool whole = QueryInformationJobObject(job, ProcessIdList, into, (uint)answer.Length, null);
                uint* counts = (uint*)into;
                if (!whole && counts[0] <= room)
                {
                    return [];
                }
                if (whole)
                {
                    HashSet<int> ids = [];
                    nuint* listed = (nuint*)(into + 2 * sizeof(uint));
                    for (uint i = 0; i < counts[1]; i++)
                    {
                        ids.Add((int)listed[i]);
                    }
                    return ids;
                }
            }
        }
    }

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static unsafe partial bool QueryInformationJobObject(SafeFileHandle job, int informationClass, byte* information, uint length, uint* returned);
}
