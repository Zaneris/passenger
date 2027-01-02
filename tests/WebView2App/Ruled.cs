using System.Text;
using Microsoft.Web.WebView2.Core;

namespace WebView2App;

/// <summary>What a program's scripts give and do on a page whose own rule forbids that a text is run as a script (Content-Security-Policy with no 'unsafe-eval'), and on the same page without one.</summary>
internal static class Ruled
{
    private const string Host = "https://ruled.example/";

    private const string Page = """
        <!doctype html><title>Ruled</title><script>
        var n=0,heard=[];function up(){return ++n;}function bad(){n++;throw new TypeError('bad');}addEventListener('error',function(e){heard.push(e.message);});
        </script>
        """;

    /// <summary>A script of the page's own that fails far down, which the page is told of as of any.</summary>
    private static readonly string Long = $"{new string('\n', 5999)}nothing.here;";

    /// <summary>In turn: each has what the ones before it left. How often something was done is asked after it.</summary>
    private static readonly string[] Scripts =
    [
        "[window.first,window.third]", "heard.length", "up();0", "n", "var a=1;a", "a", "let b=2;b", "b", "up();up()", "up();", "n", "up();bad();up()", "n", "bad()", "n", "up(;", "up();(", "n", "nothing.there", "up();nothing.there", "n", "Promise.resolve(1)", "up();Promise.resolve(1)",
        "'a;b'", "up();'a;b'", "up(); // done; really", "n", "function g(){return 5}", "up();function h(){return 6}", "g()+h()", "if(n){up();7}", "for(var i=0;i<3;i++)up()", "n", "document.title='Set';document.title", "var o={a:1};o", "window", "new Date(0)", "({f(){},a:1,u:undefined,d:new Date(0),n:NaN})", "[function(){},1]", "throw 5", "up();throw {name:'Own',message:'m'}", "n", "heard.length",
    ];

    public static async Task AskAsync(CoreWebView2 core, Func<string, Func<Task>, List<string>, Task> step, Action<string, string> tell)
    {
        foreach ((string named, string rule) in ((string, string)[])[("free", string.Empty), ("ruled", "\r\nContent-Security-Policy: default-src 'self'; script-src 'self' 'unsafe-inline'")])
        {
            void Answers(object? sender, CoreWebView2WebResourceRequestedEventArgs asked)
            {
                string? text = asked.Request.Uri[Host.Length..] switch { "short.html" => $"{Page}<script src='long.js'></script>", "long.html" => $"{Page}<script>{Long}</script>", "long.js" => Long, _ => null };
                asked.Response = text is null ? core.Environment.CreateWebResourceResponse(null, 404, "Not here", string.Empty)
                    : core.Environment.CreateWebResourceResponse(new MemoryStream(Encoding.UTF8.GetBytes(text)), 200, "Fine", $"Content-Type: text/{(asked.Request.Uri.EndsWith("js", StringComparison.Ordinal) ? "javascript" : "html")}{rule}");
            }

            Task GoAsync(string page) => step($"{named}: the page {page}", () =>
            {
                core.Navigate($"{Host}{page}.html");
                return Task.CompletedTask;
            }, []);
            core.WebResourceRequested += Answers;
            core.AddWebResourceRequestedFilter($"{Host}*", CoreWebView2WebResourceContext.All);
            // One that can't be read keeps none of the others from the page.
            string[] first = [await core.AddScriptToExecuteOnDocumentCreatedAsync("var first=typeof up;let kept=1"), await core.AddScriptToExecuteOnDocumentCreatedAsync("(;"), await core.AddScriptToExecuteOnDocumentCreatedAsync("window.third=typeof kept")];
            await GoAsync("short");
            foreach (string script in Scripts)
            {
                CoreWebView2ExecuteScriptResult result = await core.ExecuteScriptWithResultAsync(script);
                tell($"{named}: {script}", result.Succeeded ? result.ResultAsJson : $"{result.ResultAsJson} failed {result.Exception.Name}");
            }
            await GoAsync("long");
            tell($"{named}: told of its own script", await core.ExecuteScriptAsync("heard.length"));
            Array.ForEach(first, core.RemoveScriptToExecuteOnDocumentCreated);
            core.WebResourceRequested -= Answers;
            core.RemoveWebResourceRequestedFilter($"{Host}*", CoreWebView2WebResourceContext.All);
        }
    }
}
