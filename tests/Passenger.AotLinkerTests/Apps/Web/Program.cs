// A web API with the server garbage collector and EventPipe, which loads itself and says what came of it.
using System.Collections.Concurrent; using System.Diagnostics; using System.Diagnostics.Tracing; using System.Runtime; using System.Text.Json.Serialization;
// The listener first, while no other thread runs: made beside another's first use of a Task, .NET 11.0.1 can wait for itself for ever.
bool quiet = args.Contains("quiet"); using Heard? heard = quiet ? null : new();
WebApplicationBuilder b = WebApplication.CreateSlimBuilder(args); b.Logging.ClearProviders(); b.WebHost.UseUrls("http://127.0.0.1:0");
b.Services.ConfigureHttpJsonOptions(o => o.SerializerOptions.TypeInfoResolverChain.Insert(0, Json.Default));
WebApplication app = b.Build(); ConcurrentDictionary<int, Order> held = new();
app.MapGet("/orders/{id}", (int id) => held.TryGetValue(id, out Order? o) ? Results.Ok(o) : Results.NotFound());
app.MapPost("/orders", (Order o) => { held[o.Id] = o; return Results.Created($"/orders/{o.Id}", o); });
app.MapGet("/boom", string () => throw new InvalidOperationException("meant"));
long start = Stopwatch.GetTimestamp(); await app.StartAsync(); string at = app.Urls.First();
using HttpClient client = new() { BaseAddress = new Uri(at) };
int bad = 0; long began = Stopwatch.GetTimestamp(); const int Count = 40000;
await Parallel.ForEachAsync(Enumerable.Range(0, Count), new ParallelOptions { MaxDegreeOfParallelism = 16 }, async (i, _) =>
{
    using HttpResponseMessage made = await client.PostAsJsonAsync("/orders", new Order(i, i * 1.5m, new string('x', i % 200)), Json.Default.Order);
    Order? back = await client.GetFromJsonAsync($"/orders/{i}", Json.Default.Order);
    if (back is null || back.Id != i || back.Total != i * 1.5m || (int)made.StatusCode != 201) Interlocked.Increment(ref bad);
});
double seconds = Stopwatch.GetElapsedTime(began).TotalSeconds;
using HttpResponseMessage boom = await client.GetAsync("/boom"); using HttpResponseMessage none = await client.GetAsync("/orders/999999999");
GC.Collect();
Console.WriteLine($"server GC {GCSettings.IsServerGC}, {2 * Count / seconds:F0} requests/s, wrong {bad}, failing answers {(int)boom.StatusCode} and {(int)none.StatusCode}, collections {GC.CollectionCount(0)}/{GC.CollectionCount(2)}, runtime events heard {heard?.Runtime}, sampled allocations {heard?.Sampled}, peak {Process.GetCurrentProcess().PeakWorkingSet64 >> 20} MB");
if (args.Contains("stay")) { Console.WriteLine($"pid {Environment.ProcessId}"); Console.Out.Flush(); await Task.Delay(TimeSpan.FromSeconds(40)); }
await app.StopAsync(); return bad == 0 && (quiet || heard!.Runtime > 0) ? 0 : 1;
public sealed record Order(int Id, decimal Total, string Note);
[JsonSourceGenerationOptions(System.Text.Json.JsonSerializerDefaults.Web)] [JsonSerializable(typeof(Order))] internal sealed partial class Json : JsonSerializerContext;
sealed class Heard : EventListener
{
    public int Runtime, Sampled;
    // The collector's events and .NET 10's sampled allocations, each thread's sampling started from its own random numbers.
    protected override void OnEventSourceCreated(EventSource s) { if (s.Name == "Microsoft-Windows-DotNETRuntime") EnableEvents(s, EventLevel.Informational, (EventKeywords)(0x1 | 0x80000000000)); }
    protected override void OnEventWritten(EventWrittenEventArgs e) { Interlocked.Increment(ref Runtime); if (e.EventId == 303) Interlocked.Increment(ref Sampled); }
}
