using System.Diagnostics;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Controls.Primitives;
using Avalonia.Markup.Xaml;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.Styling;
using Avalonia.Themes.Fluent;
using Avalonia.Threading;
using Passenger.App.AtSpi;
using Passenger.Core;
using Passenger.Editor;

namespace Passenger.App;

public partial class App : Application
{
    /// <summary>Whether the class handlers are in, which are the process's (static events), not an App's: a process may
    /// make several Apps, and each adding them again would make every template applied anywhere ask each one.</summary>
    private static bool classHandlersAdded;

    /// <summary>Makes the start fail in <see cref="Initialize"/>, the exception's message its value: what a start that fails
    /// before the log is set up leaves (<see cref="CrashFile"/>) is held by making one.</summary>
    [IdentifierHome]
    public const string FailVariable = "PASSENGER_START_FAILS";

    public override void Initialize()
    {
        if (Environment.GetEnvironmentVariable(FailVariable) is { Length: > 0 } failure)
        {
            throw new InvalidOperationException(failure);
        }
        AvaloniaXamlLoader.Load(this);
        if (OperatingSystem.IsMacOS())
        {
            // macOS takes the application's menu as setup ends, before any window: none set, it shows Avalonia's About.
            NativeMenus.Of(this, NativeMenu.MenuProperty);
        }
        Themes.TakeAccentFromTokens(this);
        Passenger.Editor.FallbackFonts.Install(PlatformFallback.Named, FaceTracking.Set);
        Passenger.Editor.CodeFonts.Install(PlatformWidths.Monospaced, PlatformWidths.Readable);
        Passenger.Editor.CodeFonts.Use(this, Passenger.Editor.CodeEditor.CodeFont);
        WindowFonts.Use(this, WindowFonts.Carried);
        InterfaceScale.Use(this, 1);
        BlurredPopups.Follow(this, Environment.GetEnvironmentVariable(BlurredPopups.HyprlandVariable));
        Passenger.Editor.Carets.UseBlink(this, CaretBlink.Default);
        Passenger.Editor.Carets.UseWidth(this, Passenger.Editor.Carets.DefaultWidth);
        if (classHandlersAdded)
        {
            return;
        }
        classHandlersAdded = true;
        InterfaceScale.Install();
        MenuShadow.Install();
        MenuKeys.Install();
        ListKeys.Install();
        InputContexts.Install();
        HalfWords.Follow();
        AgentAsks.Install();
        PressedKeys.Install();
        DropDownSearch.Install();
        DropDown.Install();
        ChosenInSight.Install();
        PeerPlaces.Install();
        // The dispatcher keeps its thread's culture from one operation to the next, and an async method's change of it ends with the method.
        UiLanguage.Changed += (_, _) => UiThread.Post(() => System.Globalization.CultureInfo.CurrentUICulture = UiLanguage.InForce.Letters);
        TrimmedTip.Install();
        PointerTips.Install();
        // In-window menus write keys as the keymap does (⇧⌘R), not as Fluent writes a KeyGesture (Shift+Cmd+R).
        TemplatedControl.TemplateAppliedEvent.AddClassHandler<MenuItem>((item, e) =>
        {
            if (item.InputGesture is { } keys && e.NameScope.Find<TextBlock>("PART_InputGestureText") is { } shown)
            {
                Passenger.Editor.ShownWords.Set(shown, TextBlock.TextProperty, KeyWords.Of(keys.Key, keys.KeyModifiers));
            }
        });
    }

    public override void OnFrameworkInitializationCompleted()
    {
        // As setup ends, once the platform has all its keys.
        MenuKeys.TakeFrom(this);
        // Whichever dispatcher is the UI thread's when a tracked task ends: a headless session can bring its own.
        BackgroundWork.Install(work => Dispatcher.UIThread.Post(work));
        RemoteVolume.OnWindow = () => Dispatcher.UIThread.CheckAccess();
        IdeErrors.Install();
        SystemMotion.LookAgain();
        SystemWheel.LookAgain();
        if (!PassengerApp.ShowsNoWindow)
        {
            ScreenReaders.LookAgain();
        }
        SystemContrast.LookAgain();
        if (MacTextElements.Install() is { } unread)
        {
            IdeErrors.Write($"VoiceOver reads the editor and the terminal by their caret's line alone: {unread}");
        }
        MacParts.Follow();
        AccessibilityBus.TextOf = BusTexts.Of;
        if (OperatingSystem.IsLinux() && AccessibilityBus.Install() is { } theirs)
        {
            IdeErrors.Write($"Orca is told nothing of the caret in the editor, the terminal and text fields: {theirs}");
        }
        // The screenshot mode has no lifetime and makes its own window.
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime refused && Program.Refused(Program.Options))
        {
            // Ended by the main loop, as a refused --run is, before any window: none was made, so none closing ends it.
            UiThread.Post(() => refused.Shutdown(2));
        }
        else if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            Program.LetCommandGo();
            SystemEnd.TakeForWindows();
            // Only the person's window updates Passenger, and only a copy its installer or disk image put in place.
            Updates.Updater? updater = Updates.Updater.OfThisCopy(State.StateStore.DefaultRoot, out string notUpdating, out Updates.UpdatedElsewhere? elsewhere);
            MainWindow window = new()
            {
                AgentsAllowed = Program.Options.ListenForAgents, SelfUpdate = updater, UpdatesElsewhere = elsewhere, SaysLastCrash = true,
            };
            // The person's windows open on the layout and settings they left; headless ones keep the defaults.
            window.KeepState();
            // A theme named on the command line is the run's, over the one kept.
            Program.ApplyTheme(this, Program.Options);
            // A new state's first start asks the theme and dark or light before anything else, from the first frame.
            window.ShowFirstStartOnce();
            window.OpenWherePlaced();
            window.Opened += (_, _) =>
            {
                IdeErrors.Write($"Passenger {Product.Named} on {RuntimeInformation.OSDescription} "
                    + $"({Product.Runtime}): window shown {Durations.Said(Stopwatch.GetElapsedTime(Program.StartedAt))} after launch");
                window.Start(Program.Options);
                IdeErrors.Observe(Program.EndUnlessStartedAsync(window, desktop.Shutdown));
                // The process asks for the latest release once, in this window, which hands the watch on as it closes.
                IdeErrors.Observe(SayUpdatesAsync(updater, notUpdating));
                // Not held: memory an earlier Passenger's recorder left, which nothing drawn waits for.
                IdeErrors.Observe(BackgroundWork.Unheld(RecorderRegion.LetGoOfLeft));
                window.WatchForUpdates();
                // The notes of a version updated to, once; one an agent started to work in leaves them to the person's next start.
                if (Mcp.McpProxy.StartedForAgent)
                {
                    IdeErrors.Write("What's New: started for an agent, so no notes are shown");
                }
                else
                {
                    window.ShowWhatsNewOnce();
                }
                window.ShowActivityInDiscord();
            };
            desktop.MainWindow = window;
            // macOS hands the running Passenger what the Finder or the Dock's icon opens, rather than starting another.
            if (TryGetFeature(typeof(IActivatableLifetime)) is IActivatableLifetime activatable)
            {
                activatable.Activated += OnActivated;
            }
        }
        base.OnFrameworkInitializationCompleted();
    }

    /// <summary>Logs what this copy does about updates: only says a release is out, or, once whether a package manager owns
    /// it is known, is updated by that manager, by hand, or by itself.</summary>
    private static async Task SayUpdatesAsync(Updates.Updater? updater, string notUpdating)
    {
        if (updater is null)
        {
            IdeErrors.Write($"Updates: this copy only says when a newer release is out: {notUpdating}");
            return;
        }
        // Not held: the package databases asked answer a line of the log, which nothing drawn waits for.
        string updated = await BackgroundWork.Unheld(() => updater.UpdatedByAsync(CancellationToken.None));
        IdeErrors.Write($"Updates: {updated}");
    }

    private static void OnActivated(object? sender, ActivatedEventArgs e)
    {
        if (e is FileActivatedEventArgs { Files: { Count: > 0 } files })
        {
            string[] paths = [.. files.Select(f => f.TryGetLocalPath()).OfType<string>()];
            IdeErrors.Write($"Opened by the system: {string.Join(", ", paths)}");
            UiThread.Post(() => PassengerApp.OpenFromSystem(paths));
        }
    }
}
