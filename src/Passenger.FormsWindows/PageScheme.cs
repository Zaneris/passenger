using System.Collections.Concurrent;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using Avalonia.Platform;
using Avalonia.Threading;
using Passenger.Win32;

namespace Passenger.FormsWindows;

/// <summary>Has the program answer for pages of its own (<see cref="PartAsked.Scheme"/>): WebKit asks for each part of one here, on GTK's thread or on a Mac's main one, and is answered
/// once the program has.</summary>
internal static unsafe partial class PageScheme
{
    private const string Gtk = "libwebkit2gtk-4.1.so.0", Glib = "libglib-2.0.so.0", Objects = "libgobject-2.0.so.0", Streams = "libgio-2.0.so.0", Soup = "libsoup-3.0.so.0";

    private static readonly string[] Schemes = [PartAsked.Scheme + "https", PartAsked.Scheme + "http"];

    /// <summary>Before a web view is made: a Mac's takes no scheme once it is there.</summary>
    public static void Prepare()
    {
        if (OperatingSystem.IsMacOS())
        {
            MacScheme.Prepare(Schemes);
        }
    }

    /// <returns>What is to be done as the view goes.</returns>
    public static Action? Hear(IPlatformHandle? handle, Func<PartAsked, Task<PartAnswer?>> answers)
    {
        switch (handle)
        {
            case IGtkWebViewPlatformHandle gtk:
                (nint view, nint held) = (gtk.WebKitWebView, GCHandle.ToIntPtr(GCHandle.Alloc(answers)));
                WebBridge.OnGtk(() =>
                {
                    nint context = webkit_web_view_get_context(view), rules = webkit_web_context_get_security_manager(context);
                    foreach (string scheme in Schemes)
                    {
                        webkit_security_manager_register_uri_scheme_as_secure(rules, scheme);
                        webkit_security_manager_register_uri_scheme_as_cors_enabled(rules, scheme);
                        // Let go of with its context, once: the first scheme's alone.
                        webkit_web_context_register_uri_scheme(context, scheme, (nint)(delegate* unmanaged<nint, nint, void>)&OnAsked, held, scheme == Schemes[0] ? (nint)(delegate* unmanaged<nint, void>)&LetGo : 0);
                    }
                });
                return null;
            case IAppleWKWebViewPlatformHandle apple:
                return MacScheme.Hear(apple.WKWebView, answers);
            default:
                return null;
        }
    }

    [UnmanagedCallersOnly]
    private static void LetGo(nint held) => GCHandle.FromIntPtr(held).Free();

    /// <summary>On GTK's thread, which goes on: the request is kept until it is answered.</summary>
    [UnmanagedCallersOnly]
    private static void OnAsked(nint request, nint held)
    {
        g_object_ref(request);
        List<KeyValuePair<string, string>> headers = [];
        GCHandle into = GCHandle.Alloc(headers);
        soup_message_headers_foreach(webkit_uri_scheme_request_get_http_headers(request), (nint)(delegate* unmanaged<nint, nint, nint, void>)&OnHeader, GCHandle.ToIntPtr(into));
        into.Free();
        PartAsked asked = new(Text(webkit_uri_scheme_request_get_http_method(request)), new Uri(Text(webkit_uri_scheme_request_get_uri(request))), headers, Sent(request));
        Unawaited.Observe(AnswerAsync(request, asked, (Func<PartAsked, Task<PartAnswer?>>)GCHandle.FromIntPtr(held).Target!));
    }

    [UnmanagedCallersOnly]
    private static void OnHeader(nint name, nint value, nint into) => ((List<KeyValuePair<string, string>>)GCHandle.FromIntPtr(into).Target!).Add(new(Text(name), Text(value)));

    private static string Text(nint text) => Marshal.PtrToStringUTF8(text) ?? string.Empty;

    /// <summary>What a page sends with its question, which lies in memory.</summary>
    private static byte[]? Sent(nint request)
    {
        const int Most = 16384;
        nint stream = webkit_uri_scheme_request_get_http_body(request);
        if (stream == 0)
        {
            return null;
        }
        using MemoryStream all = new();
        byte[] part = new byte[Most];
        fixed (byte* at = part)
        {
            for (nint read; (read = g_input_stream_read(stream, at, Most, 0, 0)) > 0;)
            {
                all.Write(part, 0, (int)read);
            }
        }
        g_object_unref(stream);
        return all.ToArray();
    }

    /// <summary>Answers on GTK's thread, and gives what is answered through a pipe as the program's stream has it, however long that goes on.</summary>
    private static Task AnswerAsync(nint request, PartAsked asked, Func<PartAsked, Task<PartAnswer?>> answers) => PageReply.GiveAsync(asked, answers, answer =>
    {
        AnonymousPipeServerStream? pipe = answer?.Content is null ? null : new(PipeDirection.Out);
        int end = -1;
        if (pipe is not null)
        {
            end = (int)pipe.ClientSafePipeHandle.DangerousGetHandle();
            // WebKit's to close from here on.
            pipe.ClientSafePipeHandle.SetHandleAsInvalid();
        }
        WebBridge.OnGtk(() =>
        {
            if (answer is null)
            {
                nint failure = g_error_new_literal(g_quark_from_string("passenger-forms"), 1, "nobody answers");
                webkit_uri_scheme_request_finish_error(request, failure);
                g_error_free(failure);
            }
            else
            {
                const int OfAnswer = 1;
                nint stream = end < 0 ? g_memory_input_stream_new() : g_unix_input_stream_new(end, 1), given = webkit_uri_scheme_response_new(stream, end < 0 ? 0 : -1);
                webkit_uri_scheme_response_set_status(given, (uint)answer.Status, answer.Reason);
                nint headers = soup_message_headers_new(OfAnswer);
                foreach ((string name, string value) in answer.Headers)
                {
                    soup_message_headers_append(headers, name, value);
                }
                webkit_uri_scheme_response_set_http_headers(given, headers);
                if (answer.Kind is { } kind)
                {
                    webkit_uri_scheme_response_set_content_type(given, kind);
                }
                webkit_uri_scheme_request_finish_with_response(request, given);
                g_object_unref(given);
                g_object_unref(stream);
            }
            g_object_unref(request);
        });
        return pipe;
    });

    [LibraryImport(Gtk)]
    private static partial nint webkit_web_view_get_context(nint view);

    [LibraryImport(Gtk)]
    private static partial nint webkit_web_context_get_security_manager(nint context);

    [LibraryImport(Gtk, StringMarshalling = StringMarshalling.Utf8)]
    private static partial void webkit_security_manager_register_uri_scheme_as_secure(nint rules, string scheme);

    [LibraryImport(Gtk, StringMarshalling = StringMarshalling.Utf8)]
    private static partial void webkit_security_manager_register_uri_scheme_as_cors_enabled(nint rules, string scheme);

    [LibraryImport(Gtk, StringMarshalling = StringMarshalling.Utf8)]
    private static partial void webkit_web_context_register_uri_scheme(nint context, string scheme, nint does, nint held, nint letsGo);

    [LibraryImport(Gtk)]
    private static partial nint webkit_uri_scheme_request_get_uri(nint request);

    [LibraryImport(Gtk)]
    private static partial nint webkit_uri_scheme_request_get_http_method(nint request);

    [LibraryImport(Gtk)]
    private static partial nint webkit_uri_scheme_request_get_http_headers(nint request);

    [LibraryImport(Gtk)]
    private static partial nint webkit_uri_scheme_request_get_http_body(nint request);

    [LibraryImport(Gtk)]
    private static partial void webkit_uri_scheme_request_finish_error(nint request, nint failure);

    [LibraryImport(Gtk)]
    private static partial void webkit_uri_scheme_request_finish_with_response(nint request, nint response);

    [LibraryImport(Gtk)]
    private static partial nint webkit_uri_scheme_response_new(nint stream, long length);

    [LibraryImport(Gtk, StringMarshalling = StringMarshalling.Utf8)]
    private static partial void webkit_uri_scheme_response_set_status(nint response, uint status, string reason);

    [LibraryImport(Gtk, StringMarshalling = StringMarshalling.Utf8)]
    private static partial void webkit_uri_scheme_response_set_content_type(nint response, string kind);

    [LibraryImport(Gtk)]
    private static partial void webkit_uri_scheme_response_set_http_headers(nint response, nint headers);

    [LibraryImport(Soup)]
    private static partial nint soup_message_headers_new(int kind);

    [LibraryImport(Soup, StringMarshalling = StringMarshalling.Utf8)]
    private static partial void soup_message_headers_append(nint headers, string name, string value);

    [LibraryImport(Soup)]
    private static partial void soup_message_headers_foreach(nint headers, nint does, nint held);

    [LibraryImport(Streams)]
    private static partial nint g_input_stream_read(nint stream, byte* into, nint most, nint cancels, nint failure);

    [LibraryImport(Streams)]
    private static partial nint g_memory_input_stream_new();

    [LibraryImport(Streams)]
    private static partial nint g_unix_input_stream_new(int file, int closes);

    [LibraryImport(Objects)]
    private static partial nint g_object_ref(nint held);

    [LibraryImport(Objects)]
    private static partial void g_object_unref(nint held);

    [LibraryImport(Glib, StringMarshalling = StringMarshalling.Utf8)]
    private static partial uint g_quark_from_string(string name);

    [LibraryImport(Glib, StringMarshalling = StringMarshalling.Utf8)]
    private static partial nint g_error_new_literal(uint of, int code, string says);

    [LibraryImport(Glib)]
    private static partial void g_error_free(nint failure);
}

/// <summary>How an answer of the program's is given, whoever asks.</summary>
internal static class PageReply
{
    private const int Part = 65536;

    /// <summary>Asks the program, tells what it answered, and hands on what there is to read of it as it comes.</summary>
    /// <param name="tells">Tells the answer, null for none; gives what takes the rest, null where there is no rest.</param>
    public static async Task GiveAsync(PartAsked asked, Func<PartAsked, Task<PartAnswer?>> answers, Func<PartAnswer?, Stream?> tells)
    {
        await Task.CompletedTask.ConfigureAwait(ConfigureAwaitOptions.ForceYielding);
        PartAnswer? answer = null;
        try
        {
            answer = await answers(asked).ConfigureAwait(false);
        }
        finally
        {
            await using Stream? into = tells(answer);
            if (into is not null)
            {
                await CopyAsync(answer!.Content!, into).ConfigureAwait(false);
            }
        }
    }

    private static async Task CopyAsync(Stream from, Stream into)
    {
        try
        {
            await from.CopyToAsync(into, Part).ConfigureAwait(false);
        }
        catch (IOException)
        {
            // The page went before it had it all, or the program's own stream failed: what there was of it is what the page has.
        }
    }
}
