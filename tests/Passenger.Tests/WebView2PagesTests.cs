using System.Runtime.InteropServices;
using Avalonia.Platform;
using Passenger.App.Editors;

namespace Passenger.Tests;

/// <summary>What the HTML preview holds of a WebView2 on Windows, against a web view of the test's own that counts who holds it.</summary>
public sealed unsafe class WebView2PagesTests
{
    /// <summary>Who holds the web view: the control at first, which lends it.</summary>
    private static int held;

    /// <summary>The control lends its web view since 12.1.2. Let go of once more than it was held, it was freed under the control, and Passenger ended at a later collection (#4346).</summary>
    [Fact]
    public void A_web_view_served_a_page_is_held_by_its_control_alone_once_the_preview_lets_go()
    {
        if (!OperatingSystem.IsWindows())
        {
            Assert.Skip("WebView2 is Windows' own");
            return;
        }
        // Its methods by their places, every one of which answers that all went well: ICoreWebView2_2's are fewer than these.
        const int Methods = 80, Ask = 0, Hold = 1, LetGo = 2, GetEnvironment = 67;
        nint* view = (nint*)NativeMemory.AllocZeroed(1, (nuint)sizeof(nint)), methods = (nint*)NativeMemory.AllocZeroed(Methods, (nuint)sizeof(nint));
        try
        {
            new Span<nint>(methods, Methods).Fill((nint)(delegate* unmanaged<nint, int>)&Well);
            methods[Ask] = (nint)(delegate* unmanaged<nint, Guid*, nint*, int>)&Asked;
            methods[Hold] = (nint)(delegate* unmanaged<nint, uint>)&Held;
            methods[LetGo] = (nint)(delegate* unmanaged<nint, uint>)&Left;
            methods[GetEnvironment] = (nint)(delegate* unmanaged<nint, nint*, int>)&Given;
            *view = (nint)methods;
            held = 1;
            WebView2Pages pages = WebView2Pages.Over(new Lent((nint)view)) ?? throw new Xunit.Sdk.XunitException("the web view was refused");
            Assert.True(held > 1, "The preview holds nothing of a web view it goes on to ask");
            pages.Dispose();
            Assert.Equal(1, held);
        }
        finally
        {
            NativeMemory.Free(methods);
            NativeMemory.Free(view);
        }
    }

    [UnmanagedCallersOnly]
    private static int Well(nint self) => 0;

    [UnmanagedCallersOnly]
    private static uint Held(nint self) => (uint)++held;

    [UnmanagedCallersOnly]
    private static uint Left(nint self) => (uint)--held;

    [UnmanagedCallersOnly]
    private static int Asked(nint self, Guid* what, nint* given)
    {
        *given = self;
        held++;
        return 0;
    }

    [UnmanagedCallersOnly]
    private static int Given(nint self, nint* given)
    {
        *given = self;
        held++;
        return 0;
    }

    private sealed class Lent(nint view) : IWindowsWebView2PlatformHandle
    {
        public nint Handle => 0;

        public string HandleDescriptor => "HWND";

        public nint CoreWebView2 => view;

        public nint CoreWebView2Controller => 0;
    }
}
