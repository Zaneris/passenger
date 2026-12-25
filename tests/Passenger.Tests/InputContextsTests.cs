using System.Runtime.InteropServices;
using Passenger.App;

namespace Passenger.Tests;

/// <summary>Windows' input contexts, taken off and given back as Avalonia and Passenger do by turns, on windows the test makes and
/// never shows.</summary>
[Collection(Beside.Name)]
public sealed partial class InputContextsTests
{
    /// <summary>GetGuiResources' GR_USEROBJECTS.</summary>
    private const uint UserObjects = 1;

    [Fact]
    public void A_window_keeps_one_input_context_of_its_own_however_often_it_is_taken_off_and_loses_it_with_itself()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Input contexts are Windows'");
        nint first = Window(), second = Window(), third = 0;
        try
        {
            InputContexts.GiveBack(first);
            InputContexts.GiveBack(second);
            (nint one, nint two) = (Context(first), Context(second));
            Assert.True(one != 0 && two != 0 && one != two, "Two windows share an input context, so Avalonia leaves the input method's caret in the one left");
            uint before = GetGuiResources(-1, UserObjects);
            for (int i = 0; i < 200; i++)
            {
                nint window = i % 2 == 0 ? first : second;
                ImmAssociateContext(window, 0);
                Assert.True(Context(window) == 0, "The window kept its input context as it was taken off");
                InputContexts.GiveBack(window);
                Assert.True(Context(window) == (window == first ? one : two), "The window was given another input context than its own, so one is made and lost at each focus of a text field");
            }
            // Other tests' windows come and go beside this one, far fewer than two hundred.
            Assert.True(GetGuiResources(-1, UserObjects) < before + 150, $"User objects went from {before} to {GetGuiResources(-1, UserObjects)} over 200 turns: each leaves one behind");

            DestroyWindow(first);
            first = 0;
            third = Window();
            InputContexts.GiveBack(third);
            Assert.True(ImmDestroyContext(one) == 0 || Context(third) == one, "A closed window's input context stayed behind");
        }
        finally
        {
            foreach (nint window in new[] { first, second, third })
            {
                DestroyWindow(window);
            }
        }
    }

    private static nint Window()
    {
        nint window = CreateWindowExW(0, "STATIC", "An input context's", 0, 0, 0, 10, 10, 0, 0, 0, 0);
        Assert.True(window != 0, $"No window could be made: {Marshal.GetLastPInvokeError()}");
        return window;
    }

    private static nint Context(nint window)
    {
        nint context = ImmGetContext(window);
        if (context != 0)
        {
            ImmReleaseContext(window, context);
        }
        return context;
    }

    [LibraryImport("user32.dll", StringMarshalling = StringMarshalling.Utf16, SetLastError = true)]
    private static partial nint CreateWindowExW(uint extended, string className, string title, uint style, int x, int y, int width, int height, nint parent, nint menu, nint instance, nint parameter);

    [LibraryImport("user32.dll")]
    private static partial int DestroyWindow(nint window);

    [LibraryImport("user32.dll")]
    private static partial uint GetGuiResources(nint process, uint what);

    [LibraryImport("imm32.dll")]
    private static partial nint ImmGetContext(nint window);

    [LibraryImport("imm32.dll")]
    private static partial int ImmReleaseContext(nint window, nint context);

    [LibraryImport("imm32.dll")]
    private static partial int ImmDestroyContext(nint context);

    [LibraryImport("imm32.dll")]
    private static partial nint ImmAssociateContext(nint window, nint context);
}
