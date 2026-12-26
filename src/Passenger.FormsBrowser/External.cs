using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Passenger.Win32;

namespace Passenger.FormsBrowser;

/// <summary>What a page calls the program by: window.external, the object the program gave as ObjectForScripting, and nothing where it gave none. A page waits for what it
/// calls, so it asks by a request that holds its scripts, of this machine alone and by a word nobody can guess. A script the program runs in the page meanwhile is the
/// request's answer: the page runs it and asks again with what it gave, so neither waits for the other.</summary>
/// <param name="thread">The program's thread, which the object is called on.</param>
/// <param name="given">The program's object as it is now; null for none.</param>
internal sealed class External(int thread, Func<object?> given) : IDisposable
{
    private readonly string word = Convert.ToHexString(RandomNumberGenerator.GetBytes(16));

    /// <summary>The calls under way, the innermost on top: a script run in the page within one may call anew.</summary>
    private readonly Stack<Call> calls = [];
    private readonly CancellationTokenSource gone = new();
    private TcpListener? listener;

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
    }

    /// <summary>Whether the page waits for the program now, and so runs nothing but what it is answered with.</summary>
    public bool IsCalled => calls.Count > 0;

    /// <summary>The script a page begins with that puts the object there; null where the program gave none.</summary>
    public string? Script()
    {
        if (given() is not { } held)
        {
            return null;
        }
        if (listener is null)
        {
            listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            Unawaited.Observe(Task.Run(ListenAsync));
        }
        MemberInfo[] members = Members(held);
        string methods = Names(members.OfType<MethodInfo>()), values = Names(members.Where(each => each is PropertyInfo or FieldInfo));
        int port = ((IPEndPoint)listener.LocalEndpoint).Port;
        return $$$"""
            (function(at,methods,values){
            var X=XMLHttpRequest,open=X.prototype.open,send=X.prototype.send,run=window.eval,write=JSON.stringify,read=JSON.parse;
            function ask(what){for(;;){var x=new X();open.call(x,'POST',at,false);send.call(x,write(what));var told=read(x.responseText);
            if(!told.run){if(told.failed)throw new Error(told.failed);return told.value===null?undefined:told.value;}
            var gave=null;try{gave=run(told.run);}catch(e){}what={gave:gave===undefined?null:gave};}}
            function plain(a){return Array.prototype.map.call(a,function(v){return v===undefined||typeof v==='function'||(typeof v==='object'&&v!==null)?null:v;});}
            var it={};
            methods.forEach(function(n){it[n]=function(){return ask({call:n,with:plain(arguments)});};});
            var object=new Proxy({},{
            get:function(t,n){n=String(n).toLowerCase();return it[n]||(values.indexOf(n)>=0?ask({get:n}):undefined);},
            set:function(t,n,v){n=String(n).toLowerCase();if(values.indexOf(n)>=0)ask({set:n,with:plain([v])});return true;},
            has:function(t,n){n=String(n).toLowerCase();return n in it||values.indexOf(n)>=0;}});
            Object.defineProperty(window,'external',{value:object,configurable:true});
            })('http://127.0.0.1:{{{port.ToString(CultureInfo.InvariantCulture)}}}/{{{word}}}',{{{methods}}},{{{values}}});
            """;
    }

    private static string Names(IEnumerable<MemberInfo> members) => JsonSerializer.Serialize(members.Select(each => each.Name.ToLowerInvariant()).Distinct());

    /// <summary>What a page may call: what the program's class has for everybody, but for what every object has.</summary>
    private static MemberInfo[] Members(object held) =>
        [.. held.GetType().GetMembers(BindingFlags.Public | BindingFlags.Instance).Where(each => each.DeclaringType != typeof(object) && each is MethodInfo { IsSpecialName: false, IsGenericMethod: false } or PropertyInfo or FieldInfo)];

    private async Task ListenAsync()
    {
        while (!gone.IsCancellationRequested)
        {
            try
            {
                TcpClient client = await listener!.AcceptTcpClientAsync(gone.Token).ConfigureAwait(false);
                Unawaited.Observe(Task.Run(() => AnswerAsync(client)));
            }
            catch (Exception ended) when (ended is OperationCanceledException or SocketException or ObjectDisposedException)
            {
                return;
            }
        }
    }

    /// <summary>Hears one request and answers it once the program did.</summary>
    private async Task AnswerAsync(TcpClient client)
    {
        using (client)
        {
            try
            {
                NetworkStream stream = client.GetStream();
                if (await HeardAsync(stream).ConfigureAwait(false) is not { } body)
                {
                    return;
                }
                Request request = new(body);
                Desk.Queue(thread).Tell(() => Take(request));
                byte[] answer = Encoding.UTF8.GetBytes(await request.Answer.WaitAsync(gone.Token).ConfigureAwait(false));
                string head = $"HTTP/1.1 200 OK\r\nContent-Type: application/json; charset=utf-8\r\nContent-Length: {answer.Length.ToString(CultureInfo.InvariantCulture)}\r\n"
                    + "Access-Control-Allow-Origin: *\r\nCache-Control: no-store\r\nConnection: close\r\n\r\n";
                await stream.WriteAsync((byte[])[.. Encoding.ASCII.GetBytes(head), .. answer], gone.Token).ConfigureAwait(false);
            }
            catch (Exception ended) when (ended is OperationCanceledException or IOException or SocketException or ObjectDisposedException)
            {
                // The page or the browser went meanwhile: nobody waits for it.
            }
        }
    }

    /// <summary>A request's body; null for one that doesn't know the word, or is no request.</summary>
    private async Task<string?> HeardAsync(NetworkStream stream)
    {
        const int MostHead = 16 * 1024, MostBody = 64 * 1024 * 1024;
        const string Length = "Content-Length:";
        List<byte> head = [];
        byte[] one = new byte[1];
        while (head.Count < 4 || !(head[^4] == '\r' && head[^3] == '\n' && head[^2] == '\r' && head[^1] == '\n'))
        {
            if (head.Count >= MostHead || await stream.ReadAsync(one, gone.Token).ConfigureAwait(false) == 0)
            {
                return null;
            }
            head.Add(one[0]);
        }
        string[] lines = Encoding.ASCII.GetString([.. head]).Split("\r\n");
        bool knows = CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(lines[0]), Encoding.ASCII.GetBytes($"POST /{word} HTTP/1.1"));
        string? length = lines.FirstOrDefault(each => each.StartsWith(Length, StringComparison.OrdinalIgnoreCase));
        if (!knows || length is null || !int.TryParse(length.AsSpan(Length.Length).Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out int bytes) || bytes > MostBody)
        {
            return null;
        }
        byte[] body = new byte[bytes];
        await stream.ReadExactlyAsync(body, gone.Token).ConfigureAwait(false);
        return Encoding.UTF8.GetString(body);
    }

    /// <summary>On the program's thread: a call of the page's, or what a script it was answered with gave.</summary>
    private void Take(Request request)
    {
        const string Gave = "gave";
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
                    script.SetResult(value.GetRawText());
                }
                else
                {
                    request.Is(new { value = (object?)null });
                }
            }
            else
            {
                Call call = new(request);
                calls.Push(call);
                object answer = Called(asked);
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

    public void Dispose()
    {
        gone.Cancel();
        listener?.Dispose();
    }
}
