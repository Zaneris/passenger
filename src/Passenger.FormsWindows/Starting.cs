using System.Reflection;
using Avalonia;
using Avalonia.Threading;
using Passenger.Editor;
using Passenger.App.AtSpi;
using Passenger.Win32;
using Passenger.WindowsForms;

namespace Passenger.FormsWindows;

/// <summary>Begins to show a program's windows, before it makes its first.</summary>
public static class Starting
{
    /// <summary>Shows them from now on, their loop on a thread of its own that ends with the program; on macOS, whose windows are the main
    /// thread's alone, on that, once the program's Main has another (Passenger.WindowsForms.App).</summary>
    public static void Start()
    {
        PrintSystem.It = new Cups();
        ReaderWatch.It = OperatingSystem.IsMacOS() ? new MacReaders() : new LinuxReaders();
        AccessibilityBus.TextOf = peer => (peer as ThingPeer)?.Field;
        if (OperatingSystem.IsLinux() && AccessibilityBus.Install() is { } theirs)
        {
            Failures.Tell($"a screen reader is told nothing of the caret in this app's fields: {theirs}");
        }
        AvaloniaWindows.Beeps = Attention.Beep;
        AvaloniaWindows.Icons = OperatingSystem.IsMacOS() ? new MacIcons(() => WindowSystem.It?.Screens.FirstOrDefault().Whole.Height ?? 0) : new LinuxIcons();
        Start(builder => OperatingSystem.IsMacOS() ? builder.UseAvaloniaNative().With(new MacOSPlatformOptions { DisableDefaultApplicationMenuItems = true }).AfterSetup(_ => DockIcon.Show()) : builder.UseX11().With(X11).AfterPlatformServicesSetup(_ => ComposedKeys.Keep()));
    }

    /// <summary>What the app is called where the desktop names it: its assembly's name, as in a publish of it.</summary>
    internal static string AppName => AppContext.GetData(WindowsForms.App.NameData) as string ?? Assembly.GetEntryAssembly()?.GetName().Name ?? AppDomain.CurrentDomain.FriendlyName;

    /// <summary>What a person knows the app by, which Windows and its bundle on a Mac show: its title, where another program doesn't run it.</summary>
    internal static string Title => AppContext.GetData(WindowsForms.App.NameData) is null && Assembly.GetEntryAssembly()?.GetCustomAttribute<AssemblyTitleAttribute>()?.Title is { Length: > 0 } title ? title : AppName;

    /// <summary>X11's options: the class a desktop groups windows by is the app's. Where a window is drawn without a GPU, its framebuffer is kept from frame to frame, so a frame draws
    /// what changed and copies no whole window, as the IDE's own windows do.</summary>
    internal static X11PlatformOptions X11 { get; } = new() { UseRetainedFramebuffer = true, WmClass = AppName };

    /// <summary><see cref="Start()"/> on a platform of the caller's.</summary>
    internal static void Start(Func<AppBuilder, AppBuilder> platform, bool hasPopups = true)
    {
        if (OperatingSystem.IsMacOS())
        {
            AppContext.SetData(WindowsForms.App.ServesData, (Action<Thread>)(main => Serve(platform, hasPopups, main)));
            return;
        }
        using ManualResetEventSlim ready = new();
        Exception? failed = null;
        Thread loop = new(() =>
        {
            try
            {
                Serve(platform, hasPopups, ready.Set, CancellationToken.None);
            }
            catch (Exception failure) when (!ready.IsSet)
            {
                failed = failure;
                ready.Set();
            }
        }) { IsBackground = true, Name = "Windows" };
        loop.Start();
        ready.Wait();
        if (failed is not null)
        {
            throw new InvalidOperationException("no window can be shown", failed);
        }
    }

    /// <summary>Runs the windows' loop on the calling thread until the program's Main, begun once they can be shown, every other
    /// thread with windows and each the program started has ended.</summary>
    private static void Serve(Func<AppBuilder, AppBuilder> platform, bool hasPopups, Thread main)
    {
        using CancellationTokenSource ended = new();
        Thread serves = Thread.CurrentThread;
        Thread waits = new(() =>
        {
            main.Join();
            Desk.WaitForThreads(but: serves, Started);
            ended.Cancel();
        }) { IsBackground = true, Name = "Windows' end" };
        Serve(platform, hasPopups, () =>
        {
            main.Start();
            waits.Start();
        }, ended.Token);
    }

    /// <summary>The threads the app has started, with windows or not yet.</summary>
    private static Thread[] Started()
    {
        if (AppContext.GetData(WindowsForms.App.StartedData) is not List<Thread> started)
        {
            return [];
        }
        lock (started)
        {
            return [.. started];
        }
    }

    private static void Serve(Func<AppBuilder, AppBuilder> platform, bool hasPopups, Action ready, CancellationToken until)
    {
        platform(AppBuilder.Configure<FormsApplication>().UseSkia().UseHarfBuzz()).SetupWithoutStarting();
        Dispatcher.UIThread.UnhandledException += (_, thrown) =>
        {
            Failures.Of("the windows' loop", thrown.Exception);
            thrown.Handled = true;
        };
        AvaloniaWindows.Take(hasPopups);
        Quitting.Listen();
        ReaderWatch.It.Begin();
        ready();
        Dispatcher.UIThread.MainLoop(until);
    }
}
