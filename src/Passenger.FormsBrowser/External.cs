using System.Globalization;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using Passenger.Win32;

namespace Passenger.FormsBrowser;

/// <summary>What a page calls the program by: window.external, the object the program gave as ObjectForScripting, and nothing where it gave none. A page waits for what it
/// calls, so it asks by the one thing that holds its scripts and that no rule of a page's forbids, the dialog for a text (prompt), which is never shown: it begins with a
/// word nobody can guess, and what it is written by is kept before any script of the page's own runs. A script the program runs in the page meanwhile is the answer: the page runs it and asks again with what it gave, so neither waits for the
/// other.</summary>
/// <param name="thread">The program's thread, which the object is called on.</param>
/// <param name="given">The program's object as it is now; null for none.</param>
/// <param name="mayShow">Whether a page's menu may come up at a press, which the program hears of by that.</param>
internal sealed class External(int thread, Func<object?> given, Func<JsonElement, bool>? mayShow = null) : IDisposable
{
    private readonly string word = Convert.ToHexString(RandomNumberGenerator.GetBytes(16));

    /// <summary>The calls under way, the innermost on top: a script run in the page within one may call anew.</summary>
    private readonly Stack<Call> calls = [];
    private readonly CancellationTokenSource gone = new();

    /// <summary>A call of the page's: the request that waits now, and who waits for a script it was given.</summary>
    private sealed class Call(Request now)
    {
        public Request Now { get; set; } = now;

        public TaskCompletionSource<string?>? Script { get; set; }
    }

    /// <summary>One request, answered once.</summary>
    private sealed class Request(string body)
    {
        private readonly TaskCompletionSource<string> answer = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public string Body { get; } = body;

        public Task<string> Answer => answer.Task;

        public void Is(object what) => answer.TrySetResult(JsonSerializer.Serialize(what));

        private int isTaken;

        /// <summary>Whether it is taken by this, and not by who was before: the program, or the time it had for that.</summary>
        public bool Takes() => Interlocked.Exchange(ref isTaken, 1) == 0;
    }

    /// <summary>Whether the page waits for the program now, and so runs nothing but what it is answered with.</summary>
    public bool IsCalled => calls.Count > 0;

    /// <summary>The script a page begins with that puts the object there; null where the program gave none.</summary>
    public string? Script() => given() is null ? null : $"Object.defineProperty(window,'external',{{value:{ObjectScript()},configurable:true}});";

    /// <summary>How a page asks the program something and waits, as a script's function that knows the word.</summary>
    private string Asks => $$$"""
        var word='{{{word}}}',prompt=window.prompt.bind(window),run=window.eval,write=JSON.stringify,read=JSON.parse,Refused=EvalError;
        function ask(what){for(;;){var told=read(prompt(word+what))||{};
        if(!told.run){if(told.failed)throw new Error(told.failed);return told.value===null?undefined:told.value;}
        what='{"gave":null}';try{var gave=run(told.run),text=write(gave);what='{"gave":'+(text===undefined?'null':text)+'}';}catch(e){if(e instanceof Refused)what='{"gave":null,"refused":true}';}
        }}
        """;

    /// <summary>What a page begins with so that it asks at a right press whether its menu may come up, as the program decides that anew each time.</summary>
    /// <param name="number">A function that gives an element's number.</param>
    public string MenuScript(string number) => $$$"""
        (function(){'use strict';
        {{{Asks}}}
        window.addEventListener('contextmenu',function(e){if(!e.isTrusted)return;
        if(ask('{"menu":{"t":"contextmenu","b":2,"x":'+(e.clientX|0)+',"y":'+(e.clientY|0)+',"ox":'+(e.offsetX|0)+',"oy":'+(e.offsetY|0)+',"sx":'+(e.screenX|0)+',"sy":'+(e.screenY|0)+',"a":'+!!e.altKey+',"c":'+!!e.ctrlKey+',"s":'+!!e.shiftKey+',"e":'+write({{{number}}}(e.target))+'}}')===false)e.preventDefault();},true);
        })();
        """;

    /// <summary>What makes the object in a page: one thing, with a value.</summary>
    public string ObjectScript()
    {
        object held = given()!;
        MemberInfo[] members = Members(held);
        string methods = Names(members.OfType<MethodInfo>()), values = Names(members.Where(each => each is PropertyInfo or FieldInfo));
        return $$$"""
            (function(methods,values){'use strict';
            {{{Asks}}}
            var it=Object.create(null),has=Object.create(null);
            function plain(a){var all='';for(var i=0;i<a.length;i++){var v=a[i],kind=typeof v;all+=(i?',':'')+(kind==='string'||kind==='number'||kind==='boolean'?write(v):'null');}return '['+all+']';}
            function named(n){return typeof n==='string'?n.toLowerCase():'';}
            methods.forEach(function(n){it[n]=function(){return ask('{"call":'+write(n)+',"with":'+plain(arguments)+'}');};});
            values.forEach(function(n){has[n]=true;});
            return new Proxy({},{
            get:function(t,n){n=named(n);return it[n]||(has[n]?ask('{"get":'+write(n)+'}'):undefined);},
            set:function(t,n,v){n=named(n);if(has[n])ask('{"set":'+write(n)+',"with":'+plain([v])+'}');return true;},
            has:function(t,n){n=named(n);return !!(it[n]||has[n]);}});
            })({{{methods}}},{{{values}}})
            """;
    }

    private static string Names(IEnumerable<MemberInfo> members) => JsonSerializer.Serialize(members.Select(each => each.Name.ToLowerInvariant()).Distinct());

    /// <summary>What a page may call: what the program's class has for everybody, but for what every object has.</summary>
    private static MemberInfo[] Members(object held) =>
        [.. held.GetType().GetMembers(BindingFlags.Public | BindingFlags.Instance).Where(each => each.DeclaringType != typeof(object) && each is MethodInfo { IsSpecialName: false, IsGenericMethod: false } or PropertyInfo or FieldInfo)];

    /// <summary>What a page asked by its dialog for a text, if it is a call of the program: the answer once there is one, and none that waits for ever. Null for a dialog of the
    /// page's own, which doesn't know the word.</summary>
    /// <param name="by">Who asks: a frame in the page never has the program's object, whatever it found out.</param>
    public Task<string>? Asked(string text, PageSpeaker by)
    {
        if (by.IsFrame == true || text.Length < word.Length || !CryptographicOperations.FixedTimeEquals(MemoryMarshal.AsBytes(text.AsSpan(0, word.Length)), MemoryMarshal.AsBytes(word.AsSpan())))
        {
            return null;
        }
        Request request = new(text[word.Length..]);
        // The page or the browser may go meanwhile, and a system's dialog has to be answered all the same.
        CancellationTokenRegistration ends = gone.Token.Register(() => request.Is(new { value = (object?)null }));
        request.Answer.GetAwaiter().OnCompleted(() => ends.Dispose());
        Desk.Queue(thread).Tell(() => Take(request));
        if (request.Body.StartsWith($"{{\"{Menu}\":", StringComparison.Ordinal))
        {
            Unawaited.Observe(GoesOnAsync(request));
        }
        return request.Answer;
    }

    private const string Menu = "menu";

    /// <summary>A page goes on without its menu where the program is too busy to be asked about it.</summary>
    private static async Task GoesOnAsync(Request request)
    {
        TimeSpan most = TimeSpan.FromSeconds(2);
        await Task.Delay(most).ConfigureAwait(false);
        if (request.Takes())
        {
            request.Is(new { value = false });
        }
    }

    /// <summary>On the program's thread: a call of the page's, or what a script it was answered with gave.</summary>
    private void Take(Request request)
    {
        const string Gave = "gave", Refused = "refused";
        JsonDocument read;
        try
        {
            read = JsonDocument.Parse(request.Body);
        }
        catch (JsonException)
        {
            request.Is(new { value = (object?)null });
            return;
        }
        using (read)
        {
            JsonElement asked = read.RootElement;
            if (asked.ValueKind != JsonValueKind.Object)
            {
                request.Is(new { value = (object?)null });
            }
            else if (asked.TryGetProperty(Gave, out JsonElement value))
            {
                // Only what was asked for is taken; a page that says more is let go on.
                if (calls.TryPeek(out Call? waits) && waits.Script is { } script)
                {
                    (waits.Now, waits.Script) = (request, null);
                    if (asked.TryGetProperty(Refused, out _))
                    {
                        Failures.Tell("a web page that forbids scripts made of texts (Content-Security-Policy) gives the program nothing while it waits for it");
                    }
                    script.SetResult(value.GetRawText());
                }
                else
                {
                    request.Is(new { value = (object?)null });
                }
            }
            else if (request.Takes())
            {
                Call call = new(request);
                calls.Push(call);
                object answer = asked.TryGetProperty(Menu, out JsonElement pressed) ? new { value = mayShow?.Invoke(pressed) ?? true } : Called(asked);
                calls.Pop();
                call.Now.Is(answer);
            }
        }
    }

    /// <summary>Runs a script in the page that waits for the program, and waits for what it gives; null where the page is gone.</summary>
    public string? Ask(string script)
    {
        Call call = calls.Peek();
        TaskCompletionSource<string?> gives = new(TaskCreationOptions.RunContinuationsAsynchronously);
        call.Script = gives;
        call.Now.Is(new { run = script });
        using CancellationTokenRegistration ends = gone.Token.Register(() => gives.TrySetResult(null));
        Task<string?> gave = gives.Task;
        Desk.Mine.WaitFor(gave);
        return gave.IsCompletedSuccessfully ? gave.Result : null;
    }

    /// <summary>Calls the program's object, by its members' names in any letters as a script does; what it gives, or what failed.</summary>
    private object Called(JsonElement asked)
    {
        const string Method = "call", Get = "get", Set = "set", With = "with";
        if (given() is not { } held)
        {
            return new { failed = "the program has no object for scripts" };
        }
        try
        {
            object?[] with = asked.TryGetProperty(With, out JsonElement list) && list.ValueKind == JsonValueKind.Array ? [.. list.EnumerateArray().Select(Plain)] : [];
            MemberInfo[] members = Members(held);
            if (Named(Method) is { } method)
            {
                MethodInfo called = members.OfType<MethodInfo>().Where(each => Is(each, method)).OrderBy(each => Math.Abs(each.GetParameters().Length - with.Length)).FirstOrDefault() ?? throw new MissingMethodException(method);
                return new { value = Given(called.Invoke(held, Fitted(called.GetParameters(), with))) };
            }
            if (Named(Get) is { } wanted)
            {
                MemberInfo? value = Array.Find(members, each => each is PropertyInfo or FieldInfo && Is(each, wanted));
                return new { value = Given(value is PropertyInfo property ? property.GetValue(held) : (value as FieldInfo)?.GetValue(held)) };
            }
            if (Named(Set) is { } changed && with.Length > 0)
            {
                switch (Array.Find(members, each => each is PropertyInfo or FieldInfo && Is(each, changed)))
                {
                    case PropertyInfo { CanWrite: true } property:
                        property.SetValue(held, As(with[0], property.PropertyType));
                        break;
                    case FieldInfo field:
                        field.SetValue(held, As(with[0], field.FieldType));
                        break;
                }
            }
            return new { value = (object?)null };
        }
        catch (Exception failed) when (failed is TargetInvocationException or MissingMethodException or InvalidCastException or FormatException or OverflowException or ArgumentException)
        {
            // As on Windows it is an error to the page's script, which goes on or stops there.
            return new { failed = (failed.InnerException ?? failed).Message };
        }

        string? Named(string what) => asked.TryGetProperty(what, out JsonElement name) && name.ValueKind == JsonValueKind.String ? name.GetString() : null;

        static bool Is(MemberInfo member, string name) => string.Equals(member.Name, name, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>What a script hands over, for each of a method's parameters: what is too much is left out, and what lacks is the parameter's own or none.</summary>
    private static object?[] Fitted(ParameterInfo[] wanted, object?[] with) =>
        [.. wanted.Select((each, at) => at < with.Length ? As(with[at], each.ParameterType) : each.HasDefaultValue ? each.DefaultValue : As(null, each.ParameterType))];

    private static object? As(object? value, Type type)
    {
        Type wanted = Nullable.GetUnderlyingType(type) ?? type;
        return value is null ? wanted.IsValueType && wanted == type ? Activator.CreateInstance(type) : null
            : wanted.IsInstanceOfType(value) ? value : wanted.IsEnum ? Enum.ToObject(wanted, Convert.ToInt32(value, CultureInfo.InvariantCulture)) : Convert.ChangeType(value, wanted, CultureInfo.InvariantCulture);
    }

    private static object? Plain(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.String => value.GetString(),
        JsonValueKind.True => true,
        JsonValueKind.False => false,
        JsonValueKind.Number => value.TryGetInt32(out int whole) ? whole : value.GetDouble(),
        _ => null,
    };

    /// <summary>What a method gave as a script can have it.</summary>
    private static object? Given(object? value)
    {
        switch (value)
        {
            case null or string or bool:
                return value;
            case char letter:
                return letter.ToString();
            case Enum number:
                return Convert.ToInt64(number, CultureInfo.InvariantCulture);
            case double or float when !double.IsFinite(Convert.ToDouble(value, CultureInfo.InvariantCulture)):
                return null;
            case IConvertible and not DateTime:
                return value;
            default:
                Failures.Tell($"an object the program gives a page's script ({value.GetType().Name}) isn't handed to it: texts, numbers and yes or no are");
                return null;
        }
    }

    public void Dispose() => gone.Cancel();
}
