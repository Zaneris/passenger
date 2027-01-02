using System.Collections;
using System.ComponentModel;
using System.ComponentModel.Design;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Windows.Forms;
using System.Windows.Forms.Design;
using Passenger.Core;

namespace Passenger.WinFormsDesigner;

/// <summary>A control its own code stops, which the design shows as a box saying why: one calling a function, a library or a
/// component that is not on this system, where Windows has it or its maker's setup puts it there, or one that fails on
/// any.</summary>
internal static partial class Stopped
{
    /// <summary>Why a control is not drawn: the reason of one drawn as a box, or what its designer heard it fail with as its
    /// window was made or drawn; null for one that is.</summary>
    public static DesignerSaid? Of(Control control, IDesignerHost host) => control is Absent absent ? absent.Stands?.Why
        : HeardOf(control, host) is { } failed ? Said(control.GetType().Name, failed) : null;

    /// <summary>Each control of the design whose designer heard it fail, a control it holds failing with none of its own to hear
    /// it among them.</summary>
    public static List<(Control Control, Exception Failed)> Heard(Control root, IDesignerHost host) =>
        [.. host.Container.Components.OfType<Control>().Select(c => (c, HeardOf(c, host))).Where(h => h.Item2 is not null).Select(h => (h.c, h.Item2!))];

    /// <summary>The components among a design's that a failure is of, where it stopped another: the one whose statement ran, or the
    /// one that holds them. Found by the failure's stack, whose calls name a type of theirs, Windows Forms' own but for its controls left out; each added with why, and whether
    /// one was.</summary>
    public static bool Add(Dictionary<string, Stop> stopped, Exception failure, Dictionary<string, object> made, object other)
    {
        for (Exception? at = Deepest(failure); at is not null; at = at == failure ? null : failure)
        {
            foreach (StackFrame call in new StackTrace(at, false).GetFrames())
            {
                if (call.GetMethod()?.DeclaringType is not { } type || !(type.IsSubclassOf(typeof(Control)) || (typeof(IComponent).IsAssignableFrom(type) && type.Assembly != typeof(Control).Assembly)) || type.IsInstanceOfType(other))
                {
                    continue;
                }
                List<string> theirs = [.. made.Where(m => type.IsInstanceOfType(m.Value) && !stopped.ContainsKey(m.Key)).Select(m => m.Key)];
                foreach (string field in theirs)
                {
                    string named = made[field].GetType().Name;
                    stopped[field] = new Stop(named, Said(named, failure), made[field] is Control);
                }
                if (theirs.Count > 0)
                {
                    return true;
                }
            }
        }
        return false;
    }

    /// <summary>The nearest of a design's components a control is or lies in, whose failure it is where the failure's stack names none: a method that names what can't be loaded is never entered, and so
    /// in no stack.</summary>
    public static bool AddAt(Dictionary<string, Stop> stopped, Exception failure, Dictionary<string, object> made, Control? at)
    {
        for (; at is not null; at = at.Parent)
        {
            if (made.FirstOrDefault(m => m.Value == at) is { Key: { } field } && at is not Absent && !stopped.ContainsKey(field))
            {
                stopped[field] = new Stop(at.GetType().Name, Said(at.GetType().Name, failure));
                return true;
            }
        }
        return false;
    }

    /// <summary>What a control's designer keeps of a failure of its window, which it draws over the control in words of its own.</summary>
    private static Exception? HeardOf(Control control, IDesignerHost host) => host.GetDesigner(control) is ControlDesigner designer ? Failure?.GetValue(designer) as Exception : null;

    private static readonly FieldInfo? Failure = typeof(ControlDesigner).GetField("_thrownException", BindingFlags.NonPublic | BindingFlags.Instance);

    /// <summary>Why a type's control is not drawn, as its failure says.</summary>
    public static DesignerSaid Said(string type, Exception failure) =>
        Missing(type, failure) ?? (Deepest(failure) is var why && why is DesignerException own ? own.Said : DesignerSays.Failed(type, why.Message));

    /// <summary>What .NET 10 and later keep of .NET Framework's Windows Forms by name alone, each failing as it is made, on
    /// Windows too, with what took its place.</summary>
    private static readonly Dictionary<string, string> Gone = new(StringComparer.Ordinal)
    {
        ["MainMenu"] = nameof(MenuStrip),
        ["ContextMenu"] = nameof(ContextMenuStrip),
        ["MenuItem"] = nameof(ToolStripMenuItem),
        ["StatusBar"] = nameof(StatusStrip),
        ["StatusBarPanel"] = nameof(ToolStripStatusLabel),
        ["ToolBar"] = nameof(ToolStrip),
        ["ToolBarButton"] = nameof(ToolStripButton),
        ["DataGrid"] = nameof(DataGridView),
    };

    /// <summary>What a failure says is not on this system, said of the type that needs it; null for any other failure.</summary>
    public static DesignerSaid? Missing(string type, Exception failure)
    {
        const int ClassNotRegistered = unchecked((int)0x80040154);
        for (Exception? at = failure; at is not null; at = at.InnerException)
        {
            switch (at)
            {
                case PlatformNotSupportedException when Gone.TryGetValue(type, out string? instead):
                    return DesignerSays.Gone(type, instead);
                case PlatformNotSupportedException when new StackTrace(at, false).GetFrame(0)?.GetMethod()?.DeclaringType?.Name is { } on && Gone.TryGetValue(on, out string? instead):
                    return DesignerSays.BuiltOnGone(type, on, instead);
                case TypeLoadException when Quoted().Matches(at.Message) is [var missing, var assembly, ..] && Framework().IsMatch(assembly.Groups[1].Value):
                    return DesignerSays.FrameworkOnly(type, missing.Groups[1].Value);
                case FileNotFoundException { FileName: { } absent } when Framework().IsMatch(absent) && absent.StartsWith("System.Web", StringComparison.Ordinal):
                    return DesignerSays.FrameworkOnly(type, absent.Split(',')[0]);
                // An assembly by its whole name, none where a file of another kind is missing.
                case FileNotFoundException { FileName: { } lacking } when lacking.Contains(", Version=", StringComparison.Ordinal):
                    return DesignerSays.NeedsLibrary(type, lacking.Split(',')[0]);
                case EntryPointNotFoundException when Quoted().Matches(at.Message) is [var function, var library, ..]:
                    return DesignerSays.CallsAbsent(type, function.Groups[1].Value, library.Groups[1].Value);
                case DllNotFoundException when Quoted().Match(at.Message) is { Success: true } library:
                    return DesignerSays.NeedsLibrary(type, library.Groups[1].Value);
                case COMException { HResult: ClassNotRegistered } when !OperatingSystem.IsWindows() && new StackTrace(at, false).GetFrames().Any(frame => frame.GetMethod()?.DeclaringType == typeof(AxHost)):
                    return DesignerSays.ActiveX(type);
                case COMException { HResult: ClassNotRegistered }:
                    return DesignerSays.NeedsComponent(type);
            }
        }
        return null;
    }

    /// <summary>The failure a call by reflection or a type's making passes on.</summary>
    public static Exception Deepest(Exception failure) => failure is TargetInvocationException or TypeInitializationException && failure.InnerException is { } inner ? Deepest(inner) : failure;

    /// <summary>A name as the runtime writes it in a failure's words, which it says in English alone off Windows.</summary>
    [GeneratedRegex("'([^']+)'", RegexOptions.CultureInvariant)]
    private static partial Regex Quoted();

    /// <summary>One of .NET Framework's own assemblies as a library built for it names it, by its version, which modern .NET answers
    /// for with those types it still has.</summary>
    [GeneratedRegex(@"^(mscorlib|System(\.[\w.]+)?), Version=4\.0\.0\.0,", RegexOptions.CultureInvariant)]
    private static partial Regex Framework();
}

/// <summary>What Windows Forms' designers tell the person at a desk of their own, written to the log: no one sees a box of a
/// designer that shows nothing, which would wait for an answer for good.</summary>
internal sealed class Untold : IUIService
{
    /// <summary>The last failure told.</summary>
    public Exception? Failed { get; private set; }

    public IDictionary Styles { get; } = new Hashtable();

    public bool CanShowComponentEditor(object component) => false;

    public IWin32Window GetDialogOwnerWindow() => new NativeWindow();

    public void SetUIDirty()
    {
    }

    public bool ShowComponentEditor(object component, IWin32Window parent) => false;

    public DialogResult ShowDialog(Form form) => DialogResult.Cancel;

    public void ShowError(string message) => StandardOutput.Log.WriteLine(message);

    public void ShowError(Exception ex) => ShowError(ex, ex.Message);

    public void ShowError(Exception ex, string message)
    {
        Failed = ex;
        ShowError($"{message}: {ex}");
    }

    public void ShowMessage(string message) => ShowError(message);

    public void ShowMessage(string message, string caption) => ShowError($"{caption}: {message}");

    public DialogResult ShowMessage(string message, string caption, MessageBoxButtons buttons)
    {
        ShowMessage(message, caption);
        return buttons is MessageBoxButtons.OK ? DialogResult.OK : buttons is MessageBoxButtons.YesNo ? DialogResult.No : DialogResult.Cancel;
    }

    public bool ShowToolWindow(Guid toolWindow) => false;
}
