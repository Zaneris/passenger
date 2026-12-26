// A minimal API that asks its own handlers once it listens, so a test stops in them with no client of its own; the last
// it asks again and again, as requests come to a web app. It renders a Razor component and asks for a page too, whose markup a test stops in.
using Microsoft.AspNetCore.Components.Web;
using MinimalApiApp;

WebApplicationBuilder builder = WebApplication.CreateBuilder(args);
builder.Services.AddRazorPages();
WebApplication app = builder.Build();
app.MapRazorPages();
app.Urls.Add("http://127.0.0.1:0");

app.MapGet("/add/{a:int}/{b:int}", (int a, int b) =>
{
    int sum = a + b;
    return Results.Ok(sum);
});

app.MapGet("/later/{n:int}", async (int n) =>
{
    await Task.Yield();
    int twice = n * 2;
    return Results.Ok(twice);
});

app.MapGet("/handled/{n:int}", (int n) =>
{
    int handled = n + 1;
    return Results.Ok(handled);
});

await app.StartAsync();
string address = app.Urls.First();
using HttpClient client = new();
Console.WriteLine($"added {await client.GetStringAsync($"{address}/add/2/3")}");
Console.WriteLine($"later {await client.GetStringAsync($"{address}/later/4")}");
for (int turn = 1; turn <= 20; turn++)
{
    await client.GetStringAsync($"{address}/handled/{turn}");
}
Console.WriteLine("handled 20 requests");
await using (HtmlRenderer renderer = new(app.Services, app.Services.GetRequiredService<ILoggerFactory>()))
{
    string html = await renderer.Dispatcher.InvokeAsync(async () => (await renderer.RenderComponentAsync<Shelf>()).ToHtmlString());
    Console.WriteLine($"rendered {html.ReplaceLineEndings(string.Empty)}");
}
string page = await client.GetStringAsync($"{address}/Label");
Console.WriteLine($"page {page.ReplaceLineEndings(string.Empty)}");
await app.StopAsync();
