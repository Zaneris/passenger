using System.Text;
using Passenger.App.Endpoints;
using Passenger.Roslyn.Extension;

namespace Passenger.UnitTests.Endpoints;

/// <summary>A request sent to the running app's address in place of the host its URL names keeps everything after that
/// host: its path, its query and its fragment, whichever comes first; and a route's request added to an .http file begins
/// as one from an app's OpenAPI document does.</summary>
public sealed class RouteRequestsTests
{
    /// <summary>A route's request keeps what follows its host and begins in a file as one from OpenAPI does.</summary>
    [Fact]
    public void A_routes_request_is_written_as_one_from_openapi() => Cases.All(
        (nameof(A_request_sent_to_another_address_keeps_what_follows_its_host), A_request_sent_to_another_address_keeps_what_follows_its_host),
        (nameof(A_routes_request_begins_in_a_file_as_one_from_OpenAPI_does), A_routes_request_begins_in_a_file_as_one_from_OpenAPI_does),
        (nameof(A_routes_request_is_made_up_with_what_its_type_takes_and_asks_first_where_it_takes_anything), A_routes_request_is_made_up_with_what_its_type_takes_and_asks_first_where_it_takes_anything));

    private void A_routes_request_is_made_up_with_what_its_type_takes_and_asks_first_where_it_takes_anything() =>
        Cases.Each<(string Method, string Template, RouteParameter[] Takes, string? BodyType, string? Body, bool Asks, string Url, string Sent)>(
    [
        ("GET", "/items", [new("db", "services", "Db")], null, null, false, "/items", ""),
        ("GET", "/items/{id:int}", [new("id", "route", "int", "int")], null, null, true, "/items/1", ""),
        ("GET", "/files/{*rest}", [new("rest", "route")], null, null, true, "/files/rest", ""),
        ("GET", "/items", [new("q", "query", "string"), new("page", "query", "int?", Optional: true)], null, null, true, "/items?q=q", ""),
        ("POST", "/items", [new("item", "body", "Item")], "Item", "{}", true, "/items", "{}"),
        ("POST", "/login", [new("name", "form", "string"), new("photo", "form", "IFormFile")], null, null, true, "/login", "name=name"),
    ], row =>
    {
        WebRoute route = new("/repo/Shop/Shop.csproj", RouteKinds.Minimal, [row.Method], row.Template, null, row.Takes, "Items", "/repo/Shop/Program.cs", new Place(0, 0), new Place(0, 0), string.Empty, BodyType: row.BodyType);
        RequestDraft made = RouteRequests.Made(route, row.Body, "/repo/Shop/Shop.http", "http://localhost:5123");
        Assert.Equal((row.Asks, "http://localhost:5123" + row.Url, row.Sent), (RouteRequests.Asks(route), made.Request.Url, made.Request.Body));
        Assert.True(made.Query.Where(q => !q.On).Select(q => q.Key).SequenceEqual(row.Takes.Where(p => p is { Source: "query", Optional: true }).Select(p => p.Name)),
            $"{row.Method} {row.Template} does not offer each value it may do without, turned off");
    });

    private void A_request_sent_to_another_address_keeps_what_follows_its_host() => Cases.Each<(string Url, string Sent)>(
    [
        ("http://example.com?key=123", "http://localhost:5000?key=123"),
        ("{{host}}?key=123", "http://localhost:5000?key=123"),
        ("http://example.com/items?key=123#top", "http://localhost:5000/items?key=123#top"),
        ("/items", "http://localhost:5000/items"),
    ], row => A_request_sent_to_another_address_keeps_what_follows_its_host(row.Url, row.Sent));

    private void A_request_sent_to_another_address_keeps_what_follows_its_host(string url, string sent)
    {
        string written = RouteRequests.WithHost(url, "http://localhost:5000/");
        Assert.True(written == sent, $"{url} was sent to the running app as {written}, not {sent}: what follows its host was not kept");
    }

    private void A_routes_request_begins_in_a_file_as_one_from_OpenAPI_does() => Cases.Each<(string Existing, string Before)>(
    [
        ("", "@Shop_HostAddress = http://localhost:5123\n\n"),
        ("GET http://localhost:5123/ping", "\n###\n@Shop_HostAddress = http://localhost:5123\n\n"),
        ("@Shop_HostAddress = http://localhost:5123\n\nGET {{Shop_HostAddress}}/ping\n\n###\n", ""),
    ], row => A_routes_request_begins_in_a_file_as_one_from_OpenAPI_does(row.Existing, row.Before));

    private void A_routes_request_begins_in_a_file_as_one_from_OpenAPI_does(string existing, string before)
    {
        WebRoute route = new("/repo/Shop/Shop.csproj", RouteKinds.Minimal, ["GET"], "/items", null, [], "Items", "/repo/Shop/Program.cs", new Place(0, 0), new Place(0, 0), string.Empty);
        StringBuilder preamble = new();
        HttpFile.Preamble(preamble, existing, RouteRequests.HostVariable(route.Project), "http://localhost:5123");
        string written = RouteRequests.Entry(RouteRequests.Made(route, null, "/repo/Shop/Shop.http", "http://localhost:5123").Request, route.Project, existing, "http://localhost:5123");
        Assert.True(preamble.ToString() == before && written.StartsWith(before + "# GET /items\nGET {{Shop_HostAddress}}/items\n", StringComparison.Ordinal),
            $"A route's request added to {(existing.Length == 0 ? "an empty file" : $"\"{existing}\"")} began \"{written}\", where one from OpenAPI begins \"{preamble}\": "
            + "the file reads two ways as each adds to it");
    }
}
