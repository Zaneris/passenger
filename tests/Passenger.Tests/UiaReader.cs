using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;
using System.Runtime.Versioning;

namespace Passenger.Tests;

/// <summary>UI Automation's own client on Windows, asking another program's window what a screen reader asks: its elements
/// in the order they are read, forward and backward, and what each says of itself. It asks on a thread of its own put on the
/// desktop the program shows its windows on, as a window answers no thread of another.</summary>
[SupportedOSPlatform("windows")]
internal sealed partial class UiaReader
{
    private const int Name = 30005;
    private const int HasKeys = 30008;
    private const int ClassName = 30012;
    private const int Value = 30045;
    private const int LiveRegionChanged = 20024;
    private const int Subtree = 7;

    private static readonly Guid Client = new("ff48dba4-60ef-4201-aa87-54103eef594e");

    private readonly IUIAutomation automation;
    private readonly IUIAutomationTreeWalker walker;

    private UiaReader()
    {
        Marshal.ThrowExceptionForHR(CoCreateInstance(Client, 0, InProcess, typeof(IUIAutomation).GUID, out automation));
        walker = automation.GetControlViewWalker();
    }

    /// <summary>What a reader on the desktop of a program's windows answers.</summary>
    public static async Task<T> AskAsync<T>(Process program, Func<UiaReader, T> question)
    {
        TaskCompletionSource<T> answer = new(TaskCreationOptions.RunContinuationsAsynchronously);
        Thread asking = new(() =>
        {
            try
            {
                if (!SetThreadDesktop(GetThreadDesktop(program.Threads[0].Id)))
                {
                    throw new System.ComponentModel.Win32Exception(Marshal.GetLastPInvokeError(), "The reader was not put on the desktop of the program's windows");
                }
                answer.SetResult(question(new UiaReader()));
            }
            catch (Exception failed)
            {
                answer.SetException(failed);
            }
        })
        { IsBackground = true, Name = "UI Automation reader" };
        asking.Start();
        return await answer.Task;
    }

    /// <summary>A window's elements as a reader meets them going on from its first to its last, or backward from its last:
    /// into an element's own, else on to the one beside it, else up and on. Ended at the first met again, last here, as a
    /// reader would go round from there.</summary>
    public (IReadOnlyList<Met> Met, Met? Again) Read(nint window, bool backward)
    {
        IUIAutomationElement top = automation.ElementFromHandle(window);
        string whole = IdOf(top);
        List<Met> met = [];
        HashSet<string> seen = [whole];
        IUIAutomationElement? at = backward ? Deepest(walker.GetLastChild(top)) : walker.GetFirstChild(top);
        while (at is not null)
        {
            Met now = MetAt(at);
            if (!seen.Add(now.Id))
            {
                return (met, now);
            }
            met.Add(now);
            at = backward ? Before(at, whole) : After(at, whole);
        }
        return (met, null);
    }

    /// <summary>Gives the keys to the first element met going on through a window that is the one <paramref name="wanted"/>
    /// tells, as a reader's person moves them; false where none is.</summary>
    public bool Focus(nint window, Predicate<Met> wanted)
    {
        IUIAutomationElement top = automation.ElementFromHandle(window);
        string whole = IdOf(top);
        HashSet<string> seen = [];
        for (IUIAutomationElement? at = walker.GetFirstChild(top); at is not null && seen.Add(IdOf(at)); at = After(at, whole))
        {
            if (wanted(MetAt(at)))
            {
                at.SetFocus();
                return true;
            }
        }
        return false;
    }

    /// <summary>Whether a reader that asked nothing of a window but to be told what it says is told the words <paramref
    /// name="wanted"/> tells, once <paramref name="act"/> has them said: the way up to the words, unmet until then, is all it
    /// needs of the window's tree. What it was told instead, else null.</summary>
    public static async Task<string?> HearAsync(Process program, nint window, Func<Task> act, Predicate<string> wanted, TimeSpan limit)
    {
        TaskCompletionSource listening = new(TaskCreationOptions.RunContinuationsAsynchronously);
        using ManualResetEvent heard = new(false);
        using ManualResetEvent acted = new(false);
        List<string> told = [];
        Task<bool> asked = AskAsync(program, reader =>
        {
            Listener listener = new(words =>
            {
                lock (told)
                {
                    told.Add(words);
                }
                if (wanted(words))
                {
                    heard.Set();
                }
            });
            IUIAutomationElement top = reader.automation.ElementFromHandle(window);
            reader.automation.AddAutomationEventHandler(LiveRegionChanged, top, Subtree, 0, listener);
            listening.SetResult();
            acted.WaitOne(limit);
            bool came = heard.WaitOne(limit);
            reader.automation.RemoveAutomationEventHandler(LiveRegionChanged, top, listener);
            return came;
        });
        // A reader that failed before it listened says why.
        if (await Task.WhenAny(listening.Task, asked) == asked)
        {
            await asked;
        }
        await act();
        acted.Set();
        if (await asked)
        {
            return null;
        }
        lock (told)
        {
            return told.Count == 0 ? "nothing" : string.Join(", ", told.Select(words => $"\"{words}\""));
        }
    }

    /// <summary>What a reader is told of a live region changed: its words now.</summary>
    [GeneratedComClass]
    private sealed partial class Listener(Action<string> told) : IUIAutomationEventHandler
    {
        public void HandleAutomationEvent(IUIAutomationElement sender, int id) => told(Said(sender, Name));
    }

    /// <summary>A property of an element as words, empty where it has none.</summary>
    private static unsafe string Said(IUIAutomationElement element, int property)
    {
        ComVariant value;
        element.GetCurrentPropertyValue(property, &value);
        try
        {
            return value.VarType switch
            {
                VarEnum.VT_BSTR => value.As<string>() ?? string.Empty,
                VarEnum.VT_BOOL => value.As<bool>() ? "true" : "false",
                _ => string.Empty,
            };
        }
        finally
        {
            value.Dispose();
        }
    }

    private IUIAutomationElement? After(IUIAutomationElement from, string whole)
    {
        if (walker.GetFirstChild(from) is { } first)
        {
            return first;
        }
        for (IUIAutomationElement? up = from; up is not null && IdOf(up) != whole; up = walker.GetParent(up))
        {
            if (walker.GetNextSibling(up) is { } next)
            {
                return next;
            }
        }
        return null;
    }

    private IUIAutomationElement? Before(IUIAutomationElement from, string whole) => walker.GetPreviousSibling(from) is { } previous ? Deepest(previous)
        : walker.GetParent(from) is { } up && IdOf(up) != whole ? up : null;

    private IUIAutomationElement? Deepest(IUIAutomationElement? from)
    {
        IUIAutomationElement? last = from;
        for (int depth = 0; last is not null && depth < 200 && walker.GetLastChild(last) is { } below; depth++)
        {
            last = below;
        }
        return last;
    }

    /// <summary>What tells an element apart from every other: its runtime id, a SAFEARRAY of numbers.</summary>
    private static unsafe string IdOf(IUIAutomationElement element)
    {
        nint array = element.GetRuntimeId();
        try
        {
            Marshal.ThrowExceptionForHR(SafeArrayGetUBound(array, 1, out int last));
            Marshal.ThrowExceptionForHR(SafeArrayAccessData(array, out int* numbers));
            string id = string.Join('.', new ReadOnlySpan<int>(numbers, last + 1).ToArray());
            Marshal.ThrowExceptionForHR(SafeArrayUnaccessData(array));
            return id;
        }
        finally
        {
            Marshal.ThrowExceptionForHR(SafeArrayDestroy(array));
        }
    }

    private static Met MetAt(IUIAutomationElement at) => new(IdOf(at), Said(at, ClassName), Said(at, Name), Said(at, HasKeys) == "true", Said(at, Value));

    /// <summary>An element met: what tells it apart, its control's class, its name, whether it has the keys, and its value.</summary>
    public sealed record Met(string Id, string Class, string Name, bool Keys, string Value)
    {
        public override string ToString() => $"{Class} '{Name}'";
    }

    /// <summary>CLSCTX_INPROC_SERVER.</summary>
    private const uint InProcess = 1;

    [LibraryImport("ole32.dll")]
    private static partial int CoCreateInstance(in Guid type, nint outer, uint context, in Guid face, [MarshalUsing(typeof(ComInterfaceMarshaller<IUIAutomation>))] out IUIAutomation made);

    [LibraryImport("oleaut32.dll")]
    private static partial int SafeArrayGetUBound(nint array, uint dimension, out int last);

    [LibraryImport("oleaut32.dll")]
    private static unsafe partial int SafeArrayAccessData(nint array, out int* data);

    [LibraryImport("oleaut32.dll")]
    private static partial int SafeArrayUnaccessData(nint array);

    [LibraryImport("oleaut32.dll")]
    private static partial int SafeArrayDestroy(nint array);

    [LibraryImport("user32.dll", SetLastError = true)]
    private static partial nint GetThreadDesktop(int thread);

    [LibraryImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetThreadDesktop(nint desktop);
}

// UI Automation's client interfaces as UIAutomationClient.h lays out their tables, as far as the reader asks; a method it
// never calls keeps its place alone.

[GeneratedComInterface]
[Guid("30cbe57d-d9d0-452a-ab13-7ac5ac4825ee")]
internal partial interface IUIAutomation
{
    void CompareElements();

    void CompareRuntimeIds();

    void GetRootElement();

    IUIAutomationElement ElementFromHandle(nint window);

    void ElementFromPoint();

    void GetFocusedElement();

    void GetRootElementBuildCache();

    void ElementFromHandleBuildCache();

    void ElementFromPointBuildCache();

    void GetFocusedElementBuildCache();

    void CreateTreeWalker();

    IUIAutomationTreeWalker GetControlViewWalker();

    void GetContentViewWalker();

    void GetRawViewWalker();

    void GetRawViewCondition();

    void GetControlViewCondition();

    void GetContentViewCondition();

    void CreateCacheRequest();

    void CreateTrueCondition();

    void CreateFalseCondition();

    void CreatePropertyCondition();

    void CreatePropertyConditionEx();

    void CreateAndCondition();

    void CreateAndConditionFromArray();

    void CreateAndConditionFromNativeArray();

    void CreateOrCondition();

    void CreateOrConditionFromArray();

    void CreateOrConditionFromNativeArray();

    void CreateNotCondition();

    void AddAutomationEventHandler(int id, IUIAutomationElement of, int scope, nint cached, IUIAutomationEventHandler handler);

    void RemoveAutomationEventHandler(int id, IUIAutomationElement of, IUIAutomationEventHandler handler);
}

[GeneratedComInterface]
[Guid("146c3c17-f12e-4e22-8c27-f894b9b79c69")]
internal partial interface IUIAutomationEventHandler
{
    void HandleAutomationEvent(IUIAutomationElement sender, int id);
}

[GeneratedComInterface]
[Guid("d22108aa-8ac5-49a5-837b-37bbb3d7591e")]
internal partial interface IUIAutomationElement
{
    void SetFocus();

    nint GetRuntimeId();

    void FindFirst();

    void FindAll();

    void FindFirstBuildCache();

    void FindAllBuildCache();

    void BuildUpdatedCache();

    unsafe void GetCurrentPropertyValue(int property, ComVariant* value);
}

[GeneratedComInterface]
[Guid("4042c624-389c-4afc-a630-9df854a541fc")]
internal partial interface IUIAutomationTreeWalker
{
    IUIAutomationElement? GetParent(IUIAutomationElement of);

    IUIAutomationElement? GetFirstChild(IUIAutomationElement of);

    IUIAutomationElement? GetLastChild(IUIAutomationElement of);

    IUIAutomationElement? GetNextSibling(IUIAutomationElement of);

    IUIAutomationElement? GetPreviousSibling(IUIAutomationElement of);
}
