using Passenger.Win32;

namespace Passenger.UnitTests.Forms;

/// <summary>What an app off Windows asks for as it reaches for Windows' own classes (Bluetooth, its notifications), none of which is there.</summary>
public sealed unsafe class WindowsClassesTests
{
    /// <summary>.NET's own way to them takes COM back in a finalizer, which catches nothing: a function that isn't there would end the app once its memory is cleared, whatever it caught.</summary>
    [Fact]
    public void Com_is_there_to_be_had_ready_and_taken_back()
    {
        const int Ok = 0;
        nint cookie = 0;
        Assert.Equal(Ok, ComCalls.CoIncrementMTAUsage(&cookie));
        Assert.NotEqual(0, cookie);
        Assert.Equal(Ok, ComCalls.CoDecrementMTAUsage(cookie));
    }
}
