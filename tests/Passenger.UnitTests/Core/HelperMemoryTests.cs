using System.Text;
using Passenger.Core;

namespace Passenger.UnitTests.Core;

/// <summary>What a helper holds of the machine's memory (<see cref="HelperMemory"/>), by which one grown past its bound is
/// ended and started again: read from Linux's status as its own memory, resident and swapped, and on every system with
/// nothing allocated, as it is looked at every few seconds for as long as Passenger runs.</summary>
public class HelperMemoryTests
{
    /// <summary>A status as Linux writes one, cut to the lines about memory.</summary>
    private const string Written = "Name:\tdotnet\nVmPeak:\t138436016 kB\nVmSize:\t138436016 kB\nVmRSS:\t48900496 kB\n"
        + "RssAnon:\t48726400 kB\nRssFile:\t       8 kB\nRssShmem:\t  174088 kB\nVmSwap:\t  524288 kB\nThreads:\t48\n";

    [Fact]
    public void A_helpers_memory_is_its_own_resident_and_swapped_read_with_nothing_allocated() => Cases.All(
        ("A status gives its anonymous memory resident and swapped", A_status_gives_its_anonymous_memory_resident_and_swapped),
        ("A status with swap off gives its resident memory alone", A_status_with_swap_off_gives_its_resident_memory_alone),
        ("A status with no anonymous memory line gives none", A_status_with_no_anonymous_memory_line_gives_none),
        ("Reading this processs own memory allocates nothing", Reading_this_processs_own_memory_allocates_nothing));

    private void A_status_gives_its_anonymous_memory_resident_and_swapped()
    {
        long? held = HelperMemory.HeldOf(Encoding.ASCII.GetBytes(Written));

        Assert.True(held == (48726400L + 524288) * 1024,
            $"The status read as {held} bytes held: a helper's mapped files and shared memory counted as its own, or its swapped pages left out, would end one that holds nothing of its own or spare one that grows into swap");
    }

    private void A_status_with_swap_off_gives_its_resident_memory_alone()
    {
        long? held = HelperMemory.HeldOf(Encoding.ASCII.GetBytes(Written.Replace("VmSwap:\t  524288 kB\n", string.Empty, StringComparison.Ordinal)));

        Assert.True(held == 48726400L * 1024, $"A status with no swap read as {held} bytes held, where its resident memory alone is what it holds");
    }

    private void A_status_with_no_anonymous_memory_line_gives_none()
    {
        long? held = HelperMemory.HeldOf(Encoding.ASCII.GetBytes(Written.Replace("RssAnon:", "XRssAnon:", StringComparison.Ordinal)));

        Assert.True(held is null, $"A status with no RssAnon line read as {held} bytes held, a size made up from another line");
    }

    private void Reading_this_processs_own_memory_allocates_nothing()
    {
        using System.Diagnostics.Process own = System.Diagnostics.Process.GetCurrentProcess();
        Microsoft.Win32.SafeHandles.SafeProcessHandle handle = own.SafeHandle;
        _ = HelperMemory.Of(own.Id, handle);
        long before = GC.GetAllocatedBytesForCurrentThread();
        long? held = HelperMemory.Of(own.Id, handle);
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.True(held > 1024 * 1024, $"This process read as holding {held} bytes of its own, where it holds megabytes");
        Assert.True(allocated == 0, $"Reading this process's memory allocated {allocated} bytes, where the look made at every helper each few seconds must make nothing");
    }
}
