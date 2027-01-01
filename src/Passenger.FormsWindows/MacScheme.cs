using System.Runtime.InteropServices;
using Avalonia.Threading;
using Passenger.Win32;

namespace Passenger.FormsWindows;

/// <summary>The same on a Mac, where a web view takes who answers for a scheme from what it is made by alone (WKWebViewConfiguration): Avalonia makes that, so each is given ours as it is
/// made. For the main thread.</summary>
internal static unsafe partial class MacScheme
{
    private const string Objc = "/usr/lib/libobjc.dylib", WebKit = "/System/Library/Frameworks/WebKit.framework/WebKit";

    private static readonly Dictionary<nint, Func<PartAsked, Task<PartAnswer?>>> Heard = [];

    /// <summary>What was asked and isn't answered whole yet: WebKit ends a program that answers what it let go of.</summary>
    private static readonly HashSet<nint> Open = [];

    private static string[] schemes = [];
    private static nint handler, before;

    public static void Prepare(string[] of)
    {
        if (handler != 0)
        {
            return;
        }
        NativeLibrary.Load(WebKit);
        schemes = of;
        nint made = objc_allocateClassPair(objc_getClass("NSObject"), "PassengerPageScheme", 0);
        class_addMethod(made, sel_registerName("webView:startURLSchemeTask:"), (nint)(delegate* unmanaged<nint, nint, nint, nint, void>)&OnStart, "v@:@@");
        class_addMethod(made, sel_registerName("webView:stopURLSchemeTask:"), (nint)(delegate* unmanaged<nint, nint, nint, nint, void>)&OnStop, "v@:@@");
        objc_registerClassPair(made);
        handler = Send(Send(made, "alloc"), "init");
        nint method = class_getInstanceMethod(objc_getClass("WKWebViewConfiguration"), sel_registerName("init"));
        before = method_setImplementation(method, (nint)(delegate* unmanaged<nint, nint, nint>)&OnMade);
    }

    public static Action Hear(nint view, Func<PartAsked, Task<PartAnswer?>> answers)
    {
        Heard[view] = answers;
        return () => Heard.Remove(view);
    }

    [UnmanagedCallersOnly]
    private static nint OnMade(nint self, nint what)
    {
        nint made = ((delegate* unmanaged<nint, nint, nint>)before)(self, what);
        foreach (string scheme in schemes)
        {
            nint name = Words(scheme);
            objc_msgSend(made, sel_registerName("setURLSchemeHandler:forURLScheme:"), handler, name);
            Send(name, "release");
        }
        return made;
    }

    [UnmanagedCallersOnly]
    private static void OnStart(nint self, nint what, nint view, nint task)
    {
        nint request = Send(task, "request");
        PartAsked asked = new(TextOf(Send(request, "HTTPMethod")), new Uri(TextOf(Send(Send(request, "URL"), "absoluteString"))), Headers(Send(request, "allHTTPHeaderFields")), Bytes(Send(request, "HTTPBody")));
        Send(task, "retain");
        Open.Add(task);
        Unawaited.Observe(PageReply.GiveAsync(asked, Heard.GetValueOrDefault(view) ?? (_ => Task.FromResult<PartAnswer?>(null)), answer =>
        {
            Dispatcher.UIThread.Post(() => Begin(task, asked, answer), DispatcherPriority.Send);
            return answer?.Content is null ? null : new PageRest(part => Hand(task, part), () => Finish(task));
        }));
    }

    [UnmanagedCallersOnly]
    private static void OnStop(nint self, nint what, nint view, nint task) => End(task, null);

    private static void Begin(nint task, PartAsked asked, PartAnswer? answer)
    {
        if (!Open.Contains(task))
        {
            return;
        }
        if (answer is null)
        {
            const int NoHost = -1003;
            // With the address, by which a page that isn't there is told as one that failed (MacFailures): without it nobody hears of it, and the program waits for good.
            nint domain = Words("NSURLErrorDomain"), name = Words("NSErrorFailingURLKey");
            nint at = objc_msgSend(objc_getClass("NSDictionary"), sel_registerName("dictionaryWithObject:forKey:"), Send(Send(task, "request"), "URL"), name);
            nint failure = objc_msgSend(objc_getClass("NSError"), sel_registerName("errorWithDomain:code:userInfo:"), domain, NoHost, at);
            Send(domain, "release");
            Send(name, "release");
            End(task, () => objc_msgSend(task, sel_registerName("didFailWithError:"), failure));
            return;
        }
        nint headers = Send(Send(objc_getClass("NSMutableDictionary"), "alloc"), "init"), version = Words("HTTP/1.1");
        foreach (IGrouping<string, string> of in answer.Headers.GroupBy(each => each.Key, each => each.Value, StringComparer.OrdinalIgnoreCase))
        {
            nint name = Words(of.Key), value = Words(string.Join(", ", of));
            objc_msgSend(headers, sel_registerName("setObject:forKey:"), value, name);
            Send(name, "release");
            Send(value, "release");
        }
        nint given = objc_msgSend(Send(objc_getClass("NSHTTPURLResponse"), "alloc"), sel_registerName("initWithURL:statusCode:HTTPVersion:headerFields:"), Send(Send(task, "request"), "URL"), answer.Status, version, headers);
        objc_msgSend(task, sel_registerName("didReceiveResponse:"), given);
        Send(given, "release");
        Send(version, "release");
        Send(headers, "release");
        if (answer.Content is null)
        {
            Finish(task);
        }
    }

    private static void Finish(nint task) => End(task, () => Send(task, "didFinish"));

    private static void End(nint task, Action? says)
    {
        if (Open.Remove(task))
        {
            says?.Invoke();
            Send(task, "release");
        }
    }

    private static bool Hand(nint task, ReadOnlyMemory<byte> given)
    {
        if (!Open.Contains(task))
        {
            return false;
        }
        ReadOnlySpan<byte> part = given.Span;
        fixed (byte* at = part)
        {
            nint data = objc_msgSend(Send(objc_getClass("NSData"), "alloc"), sel_registerName("initWithBytes:length:"), (nint)at, part.Length);
            objc_msgSend(task, sel_registerName("didReceiveData:"), data);
            Send(data, "release");
        }
        return true;
    }

    private static List<KeyValuePair<string, string>> Headers(nint fields)
    {
        nint names = Send(fields, "allKeys");
        List<KeyValuePair<string, string>> all = [];
        for (nint i = 0, count = names == 0 ? 0 : Send(names, "count"); i < count; i++)
        {
            nint name = objc_msgSend(names, sel_registerName("objectAtIndex:"), i);
            all.Add(new(TextOf(name), TextOf(objc_msgSend(fields, sel_registerName("objectForKey:"), name))));
        }
        return all;
    }

    private static byte[]? Bytes(nint data) => data == 0 ? null : new ReadOnlySpan<byte>((void*)Send(data, "bytes"), (int)Send(data, "length")).ToArray();

    private static string TextOf(nint text) => Marshal.PtrToStringUTF8(Send(text, "UTF8String")) ?? string.Empty;

    private static nint Words(string text) => objc_msgSend(Send(objc_getClass("NSString"), "alloc"), sel_registerName("initWithUTF8String:"), text);

    private static nint Send(nint to, string what) => objc_msgSend(to, sel_registerName(what));

    [LibraryImport(Objc, StringMarshalling = StringMarshalling.Utf8)]
    private static partial nint objc_getClass(string name);

    [LibraryImport(Objc, StringMarshalling = StringMarshalling.Utf8)]
    private static partial nint sel_registerName(string name);

    [LibraryImport(Objc, StringMarshalling = StringMarshalling.Utf8)]
    private static partial nint objc_allocateClassPair(nint from, string name, nint more);

    [LibraryImport(Objc)]
    private static partial void objc_registerClassPair(nint made);

    [LibraryImport(Objc, StringMarshalling = StringMarshalling.Utf8)]
    private static partial byte class_addMethod(nint to, nint what, nint does, string types);

    [LibraryImport(Objc)]
    private static partial nint class_getInstanceMethod(nint of, nint what);

    [LibraryImport(Objc)]
    private static partial nint method_setImplementation(nint method, nint does);

    [LibraryImport(Objc)]
    private static partial nint objc_msgSend(nint to, nint what);

    [LibraryImport(Objc)]
    private static partial nint objc_msgSend(nint to, nint what, nint with);

    [LibraryImport(Objc, StringMarshalling = StringMarshalling.Utf8)]
    private static partial nint objc_msgSend(nint to, nint what, string with);

    [LibraryImport(Objc)]
    private static partial nint objc_msgSend(nint to, nint what, nint first, nint second);

    [LibraryImport(Objc)]
    private static partial nint objc_msgSend(nint to, nint what, nint first, nint second, nint third);

    [LibraryImport(Objc)]
    private static partial nint objc_msgSend(nint to, nint what, nint first, nint second, nint third, nint fourth);
}

/// <summary>Takes the rest of an answer as it is read, and hands each part to WebKit on the main thread.</summary>
/// <param name="takes">Whether the page still wants it.</param>
internal sealed class PageRest(Func<ReadOnlyMemory<byte>, bool> takes, Action ends) : Stream
{
    private bool ended;

    public override bool CanRead => false;

    public override bool CanSeek => false;

    public override bool CanWrite => true;

    public override long Length => throw new NotSupportedException();

    public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }

    public override Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) => WriteAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

    /// <summary>Waits until the part is taken, so that no more is read than the page has room for; fails once the page wants no more.</summary>
    public override async ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
    {
        if (!await Dispatcher.UIThread.InvokeAsync(() => takes(buffer), DispatcherPriority.Send, cancellationToken))
        {
            throw new IOException("the page asks for no more of it");
        }
    }

    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

    public override void Flush()
    {
    }

    public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

    public override void SetLength(long value) => throw new NotSupportedException();

    protected override void Dispose(bool disposing)
    {
        if (!ended)
        {
            ended = true;
            Dispatcher.UIThread.Post(ends, DispatcherPriority.Send);
        }
        base.Dispose(disposing);
    }
}
