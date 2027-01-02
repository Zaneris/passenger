using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Avalonia.Platform;

namespace Passenger.FormsWindows;

/// <summary>Runs a program's script in a page as the system runs one of who shows it: once and as a script of its own, by no rule the page has for scripts (Content-Security-Policy). What
/// it fails by is told here alone, and not the page.</summary>
internal static unsafe partial class WebRuns
{
    private const string Gtk = "libwebkit2gtk-4.1.so.0", Core = "libjavascriptcoregtk-4.1.so.0", Glib = "libglib-2.0.so.0", Objects = "libgobject-2.0.so.0", Objc = "/usr/lib/libobjc.dylib";

    /// <summary>Where a program's script comes from, as GTK's web view tells the page: of any other address than such a one, or the page's own, it tells nothing at all.</summary>
    private const string From = "data:passenger-program";

    /// <summary>A Mac's says that each comes from the page itself: there so many empty lines stand before it.</summary>
    private const int Above = 5000;

    /// <summary>For each page before all else: keeps from it what a program's script failed by, itself or in what it called, which the web view raises as an error of the page's own.
    /// A Mac's page that has as many lines itself is told of both, as nothing says which it was.</summary>
    public static string Quiet { get; } = $$$"""
        addEventListener('error',function(e){var first=/([^\n]*)@(.*):(\d+):\d+$/.exec(e.error&&e.error.stack||''),file=first?first[2]:e.filename,line=first?first[3]:e.lineno;
        function page(u){return String(u).split('#')[0];}
        if((!first||first[1]==='global code')&&{{{(OperatingSystem.IsMacOS()
            ? $"line>{Above}&&page(file)===page(location.href)&&(document.documentElement||{{outerHTML:''}}).outerHTML.split('\\n').length<={Above}" : $"file==='{From}'")}}}){e.stopImmediatePropagation();e.preventDefault();}},true);
        """;

    /// <summary>What it came to, as JSON: {"gave":value}, with none for undefined, or {"failed":name,"message":text}; null where the page went first.</summary>
    public static Task<string?> RunAsync(IPlatformHandle? handle, string script)
    {
        TaskCompletionSource<string?> told = new(TaskCreationOptions.RunContinuationsAsynchronously);
        switch (handle)
        {
            case IGtkWebViewPlatformHandle gtk:
                nint view = gtk.WebKitWebView;
                WebBridge.OnGtk(() =>
                {
                    nint held = GCHandle.ToIntPtr(GCHandle.Alloc(told));
                    try
                    {
                        webkit_web_view_evaluate_javascript(view, script, Encoding.UTF8.GetByteCount(script), 0, From, 0, (nint)(delegate* unmanaged<nint, nint, nint, void>)&OnGtks, held);
                    }
                    catch (EntryPointNotFoundException older)
                    {
                        Win32.Failures.Of("a web page's scripts", older);
                        LetGo(held).SetResult(null);
                    }
                });
                break;
            case IAppleWKWebViewPlatformHandle apple:
                nint text = objc_msgSend(Send(objc_getClass("NSString"), "alloc"), sel_registerName("initWithUTF8String:"), new string('\n', Above) + script);
                // It lies here until the web view has copied it, with what it holds.
                Block block = new() { Kind = OnStack.Value, Runs = (nint)(delegate* unmanaged<Block*, nint, nint, void>)&OnMacs, Size = BlockSize.Value, Held = GCHandle.ToIntPtr(GCHandle.Alloc(told)) };
                objc_msgSend(apple.WKWebView, sel_registerName("evaluateJavaScript:completionHandler:"), text, (nint)(&block));
                Send(text, "release");
                break;
            default:
                told.SetResult(null);
                break;
        }
        return told.Task;
    }

    private static TaskCompletionSource<string?> LetGo(nint held)
    {
        GCHandle handle = GCHandle.FromIntPtr(held);
        TaskCompletionSource<string?> told = (TaskCompletionSource<string?>)handle.Target!;
        handle.Free();
        return told;
    }

    private const string Nothing = "{}", Object = """{"gave":{}}""";

    /// <summary>By the name of what was thrown, none where that is no object, as on Windows.</summary>
    private static string Failed(string message) => JsonSerializer.Serialize(new { failed = Named().Match(message) is { Success: true } named ? named.Value : string.Empty, message });

    [GeneratedRegex(@"^[A-Za-z]\w*(?=: )|^\w*Error$|(?<=^\[object )\w+(?=\]$)", RegexOptions.CultureInvariant)]
    private static partial Regex Named();

    /// <summary>Where in the page it failed, which GTK's web view has before the message.</summary>
    [GeneratedRegex(@"^\S*?:\d+(?::\d+)?: ", RegexOptions.CultureInvariant)]
    private static partial Regex Placed();

    [UnmanagedCallersOnly]
    private static void OnGtks(nint view, nint result, nint held)
    {
        const int ScriptFailed = 699, NoSuchValue = 601;
        TaskCompletionSource<string?> told = LetGo(held);
        PageFailures.Failure* failure = null;
        nint value = webkit_web_view_evaluate_javascript_finish(view, result, &failure);
        if (failure != null)
        {
            string says = Marshal.PtrToStringUTF8(failure->Says) ?? string.Empty;
            told.SetResult(failure->Code switch { ScriptFailed => Failed(Placed().Replace(says, string.Empty)), NoSuchValue => Object, _ => null });
            g_error_free((nint)failure);
            return;
        }
        nint json = jsc_value_to_json(value, 0);
        told.SetResult(json != 0 ? $$"""{"gave":{{Marshal.PtrToStringUTF8(json)}}}""" : jsc_value_is_function(value) != 0 ? Object : Nothing);
        g_free(json);
        g_object_unref(value);
    }

    /// <summary>What Objective-C calls back, with what it is to hold.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct Block
    {
        public nint Kind;
        public int Flags, Unused;
        public nint Runs, Size, Held;
    }

    private static readonly Lazy<nint> OnStack = new(() => NativeLibrary.GetExport(NativeLibrary.Load("/usr/lib/libSystem.B.dylib"), "_NSConcreteStackBlock"));

    private static readonly Lazy<nint> BlockSize = new(() =>
    {
        nint* made = (nint*)NativeMemory.Alloc(2, (nuint)sizeof(nint));
        (made[0], made[1]) = (0, sizeof(Block));
        return (nint)made;
    });

    [UnmanagedCallersOnly]
    private static void OnMacs(Block* block, nint value, nint failure)
    {
        const int ScriptFailed = 4, NoSuchValue = 5;
        TaskCompletionSource<string?> told = LetGo(block->Held);
        if (failure != 0)
        {
            told.SetResult((int)Send(failure, "code") switch
            {
                ScriptFailed => Failed(TextOf(objc_msgSend(Send(failure, "userInfo"), sel_registerName("objectForKey:"), Send(Words("WKJavaScriptExceptionMessage"), "autorelease")))),
                NoSuchValue => Object,
                _ => null,
            });
            return;
        }
        if (value == 0)
        {
            told.SetResult(Nothing);
            return;
        }
        told.SetResult(Gave(value));
    }

    /// <summary>What a script gave, as JSON; an object of nothing for what can't be said so (one held in another a thousand deep), as an exception here would end the app.</summary>
    private static string Gave(nint value)
    {
        using MemoryStream into = new();
        try
        {
            using Utf8JsonWriter json = new(into);
            json.WriteStartObject();
            json.WritePropertyName("gave");
            Write(json, value);
            json.WriteEndObject();
        }
        catch (Exception unsaid) when (unsaid is InvalidOperationException or ArgumentException)
        {
            Win32.Failures.Of("a web page's scripts", unsaid);
            return Object;
        }
        return Encoding.UTF8.GetString(into.ToArray());
    }

    /// <summary>A value as the Mac's web view hands it over, as JSON.stringify has it.</summary>
    private static void Write(Utf8JsonWriter json, nint value)
    {
        if (Is(value, "NSString"))
        {
            json.WriteStringValue(TextOf(value));
        }
        else if (Is(value, "NSNumber"))
        {
            nint numbers = objc_getClass("NSNumber"), kind = sel_registerName("numberWithBool:");
            if (value == objc_msgSend(numbers, kind, (byte)1) || value == objc_msgSend(numbers, kind, (byte)0))
            {
                json.WriteBooleanValue(value == objc_msgSend(numbers, kind, (byte)1));
            }
            else if (SendDouble(value, sel_registerName("doubleValue")) is var number && double.IsFinite(number))
            {
                json.WriteNumberValue(number);
            }
            else
            {
                json.WriteNullValue();
            }
        }
        else if (Is(value, "NSArray"))
        {
            json.WriteStartArray();
            foreach (nint each in All(value))
            {
                Write(json, each);
            }
            json.WriteEndArray();
        }
        else if (Is(value, "NSDictionary"))
        {
            json.WriteStartObject();
            foreach (nint name in All(Send(value, "allKeys")))
            {
                json.WritePropertyName(TextOf(name));
                Write(json, objc_msgSend(value, sel_registerName("objectForKey:"), name));
            }
            json.WriteEndObject();
        }
        else if (Is(value, "NSDate"))
        {
            if (Win32.ScriptDates.Of(SendDouble(value, sel_registerName("timeIntervalSince1970"))) is { } date)
            {
                json.WriteStringValue(date);
            }
            else
            {
                json.WriteNullValue();
            }
        }
        else
        {
            json.WriteNullValue();
        }
    }

    private static nint[] All(nint array) => [.. Enumerable.Range(0, (int)Send(array, "count")).Select(at => objc_msgSend(array, sel_registerName("objectAtIndex:"), at))];

    private static bool Is(nint value, string kind) => (objc_msgSend(value, sel_registerName("isKindOfClass:"), objc_getClass(kind)) & byte.MaxValue) != 0;

    private static nint Words(string text) => objc_msgSend(Send(objc_getClass("NSString"), "alloc"), sel_registerName("initWithUTF8String:"), text);

    private static string TextOf(nint text) => Marshal.PtrToStringUTF8(Send(text, "UTF8String")) ?? string.Empty;

    private static nint Send(nint to, string what) => objc_msgSend(to, sel_registerName(what));

    [LibraryImport(Gtk, StringMarshalling = StringMarshalling.Utf8)]
    private static partial void webkit_web_view_evaluate_javascript(nint view, string script, nint length, nint world, string source, nint cancels, nint tells, nint held);

    [LibraryImport(Gtk)]
    private static partial nint webkit_web_view_evaluate_javascript_finish(nint view, nint result, PageFailures.Failure** failure);

    [LibraryImport(Core)]
    private static partial nint jsc_value_to_json(nint value, uint indent);

    [LibraryImport(Core)]
    private static partial int jsc_value_is_function(nint value);

    [LibraryImport(Glib)]
    private static partial void g_free(nint held);

    [LibraryImport(Glib)]
    private static partial void g_error_free(nint failure);

    [LibraryImport(Objects)]
    private static partial void g_object_unref(nint held);

    [LibraryImport(Objc, StringMarshalling = StringMarshalling.Utf8)]
    private static partial nint objc_getClass(string name);

    [LibraryImport(Objc, StringMarshalling = StringMarshalling.Utf8)]
    private static partial nint sel_registerName(string name);

    [LibraryImport(Objc)]
    private static partial nint objc_msgSend(nint to, nint what);

    [LibraryImport(Objc)]
    private static partial nint objc_msgSend(nint to, nint what, nint with);

    [LibraryImport(Objc)]
    private static partial nint objc_msgSend(nint to, nint what, nint with, nint tells);

    [LibraryImport(Objc)]
    private static partial nint objc_msgSend(nint to, nint what, byte with);

    [LibraryImport(Objc, EntryPoint = "objc_msgSend")]
    private static partial double SendDouble(nint to, nint what);

    [LibraryImport(Objc, StringMarshalling = StringMarshalling.Utf8)]
    private static partial nint objc_msgSend(nint to, nint what, string with);
}
