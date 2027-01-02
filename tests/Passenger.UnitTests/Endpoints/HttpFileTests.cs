using Passenger.App.Endpoints;

namespace Passenger.UnitTests.Endpoints;

/// <summary>An .http file's criteria as read: one that does not read is a problem of the file at its text, and still its
/// request's criterion, which fails every answer saying why, so a typo never turns a check off.</summary>
public sealed class HttpFileTests
{
    /// <summary>A file's criterion that does not read is its problem and fails its request's check.</summary>
    [Fact]
    public void An_http_files_criteria_are_its_problem_where_they_do_not_read() => Cases.All(
        (nameof(A_criterion_that_does_not_read_is_the_files_problem_and_fails_its_requests_check),
            A_criterion_that_does_not_read_is_the_files_problem_and_fails_its_requests_check),
        (nameof(A_file_whose_criteria_all_read_has_no_problem), A_file_whose_criteria_all_read_has_no_problem));

    /// <summary>A request changed in its window is changed in its file alone, the file's comments, breaks and handlers as they
    /// were; one gone from the file meanwhile is added after the rest, and a change the file would read as another request is
    /// refused (#3621).</summary>
    [Fact]
    public void A_requests_changes_are_written_over_its_own_parts_of_its_file() => Cases.Each(
    [
        ("### A\nGET /a HTTP/1.1\n# kept\nX: 1\nY: 2\n\n### B\nPOST /b\n\nold\n\n> {%\n%}\n", "/a", new RequestChange("PUT", null, null, null, null),
            "### A\nPUT /a HTTP/1.1\n# kept\nX: 1\nY: 2\n\n### B\nPOST /b\n\nold\n\n> {%\n%}\n"),
        ("GET /a\n  ?x=1\n  &y=2\nX : 1\n", "/a?x=1&y=2", new RequestChange(null, "/a?x=3", null, null, null), "GET /a?x=3\nX : 1\n"),
        ("GET /a\n  ?x=1\n", "/a?x=1", new RequestChange("QUERY", null, null, null, null), "QUERY /a\n  ?x=1\n"),
        ("GET /a\nX :  1\nY: 2\n", "/a", new RequestChange(null, null, [(true, "X", "1"), (false, "Y", "2"), (true, "Z", "3")], null, null), "GET /a\nX :  1\n# Y: 2\nZ: 3\n"),
        ("### A\r\nPOST /a\r\n\r\n### B\r\nGET /b\r\n", "/a", new RequestChange(null, null, null, "one\ntwo\n", ["status 201"]),
            "### A\r\n# @expect status 201\r\nPOST /a\r\n\r\none\r\ntwo\r\n\r\n### B\r\nGET /b\r\n"),
        ("# @expect status 200\n# @expect time < 5\nGET /a\n\nold\n", "/a", new RequestChange(null, null, null, string.Empty, ["status 2xx"]), "# @expect status 2xx\nGET /a\n\n"),
        ("GET /other\n", "/a", new RequestChange(null, null, null, "typed", null), "GET /other\n\n###\nGET /a\n\ntyped\n"),
        // A header turned off under the others, or alone, is the headers' still: the body goes after it (#4212).
        ("POST /a\nX: 1\n# Token: t\n\n###\nGET /b\n", "/a", new RequestChange(null, null, null, "typed", null), "POST /a\nX: 1\n# Token: t\n\ntyped\n\n###\nGET /b\n"),
        ("POST /a\n# X: 1\n// Y: 2\n", "/a", new RequestChange(null, null, null, "typed", null), "POST /a\n# X: 1\n// Y: 2\n\ntyped\n"),
        ("POST /a\nX: 1\n# Y: 2\n", "/a", new RequestChange(null, null, [(false, "X", "1")], "typed", null), "POST /a\n# X: 1\n# Y: 2\n\ntyped\n"),
        ("POST /a\n\nold\n", "/a", new RequestChange(null, null, null, "one\n### two", null), null),
    ], row =>
    {
        (string text, string url, RequestChange change, string? wanted) = row;
        EndpointRequest was = HttpFile.Parse("api.http", text).Requests.FirstOrDefault(r => r.Url == url) ?? HttpFile.Parse("api.http", $"GET {url}\n").Requests[0];
        string? changed = HttpFileEdit.Changed(text, was, change, out _);
        Assert.True(changed == wanted, $"Changed in its window, the request {was.Method} {url} left its file\n{changed ?? "unwritten"}\nand not\n{wanted ?? "unwritten"}");
    });

    /// <summary>A secret typed in a request's window stays out of its file: a new header or query value goes, one typed over
    /// keeps what the file has, one the file holds already stays, turned off or under another name too, and one a variable
    /// stands in is written; each left out is named (#3621).</summary>
    [Fact]
    public void A_secret_typed_in_a_requests_window_is_left_out_of_its_file() => Cases.Each(
    [
        ("GET /a\nX: 1\n", new RequestChange(null, null, [(true, "X", "2"), (true, "Token", "abc")], null, null), "GET /a\nX: 2\n", "Token"),
        ("GET /a\nToken: {{token}}\n", new RequestChange(null, null, [(true, "token", "abc"), (true, "Y", "1")], null, null), "GET /a\nToken: {{token}}\nY: 1\n", "token"),
        ("GET /a\nToken: old\n", new RequestChange(null, null, [(false, "Token", "old"), (true, "Y", "1")], null, null), "GET /a\n# Token: old\nY: 1\n", string.Empty),
        ("GET /a\nToken: old\n", new RequestChange(null, null, [(true, "Token-2", "old")], null, null), "GET /a\nToken-2: old\n", string.Empty),
        ("GET /a\n", new RequestChange("PUT", null, [(true, "Token", "Bearer {{token}}")], null, null), "PUT /a\nToken: Bearer {{token}}\n", string.Empty),
        ("GET /a?x=1\n", new RequestChange(null, "/a?x=2&Token=abc&y=", null, null, null), "GET /a?x=2&y\n", "Token"),
        ("GET /a?Token={{t}}\n", new RequestChange(null, "/b?Token=abc", null, null, null), "GET /b?Token={{t}}\n", "Token"),
        ("GET http://shop/a\n", new RequestChange(null, "http://ada:pw@shop/a?x=1", null, null, null), "GET http://shop/a?x=1\n", EndpointWords.AddressName.English),
        ("GET shop/a\n", new RequestChange(null, "ada:pw@shop/a?x=1", null, null, null), "GET shop/a?x=1\n", EndpointWords.AddressName.English),
        ("GET http://shop/a\n", new RequestChange(null, "http://shop:80/@ada", null, null, null), "GET http://shop:80/@ada\n", string.Empty),
        ("GET /a\n", new RequestChange(null, "/a?Token=abc", [(true, "Token", "abc")], null, null), "GET /a\n", "Token"),
    ], row =>
    {
        (string text, RequestChange typed, string wanted, string named) = row;
        EndpointRequest was = HttpFile.Parse("api.http", text).Requests[0];
        RequestChange kept = typed.WithoutSecrets(was, (name, value) => name.StartsWith("token", StringComparison.OrdinalIgnoreCase) && !value.Contains("{{", StringComparison.Ordinal), out IReadOnlyList<Passenger.Core.Words> left);
        string? changed = kept.IsEmpty ? text : HttpFileEdit.Changed(text, was, kept, out _);
        Assert.True(changed == wanted && string.Join(", ", left.Select(l => l.English)) == named, $"{typed} left the file\n{changed}\nnaming [{string.Join(", ", left.Select(l => l.English))}], not\n{wanted}\nnaming [{named}]");
    });

    private void A_criterion_that_does_not_read_is_the_files_problem_and_fails_its_requests_check()
    {
        string[] lines = ["### Health", "# @expect status 20O", "# @expect body contains ok", "GET http://localhost:5000/health"];
        HttpFile file = HttpFile.Parse("api.http", string.Join("\n", lines));

        HttpFileProblem problem = Assert.Single(file.Problems);
        Assert.Equal((1, "status 20O"), (problem.Line, lines[problem.Line].Substring(problem.Column, problem.Length)));
        Assert.Contains("status takes a number", problem.Why.English, StringComparison.Ordinal);

        EndpointRequest request = Assert.Single(file.Requests);
        EndpointResponse answer = new() { Status = 200, Body = "ok" };
        ExpectationResult[] results = [.. request.Expectations.Select(e => e.Check(answer))];
        Assert.Equal(["status 20O", "body contains ok"], results.Select(r => r.Expectation.ToString()));
        Assert.False(results[0].Passed, "A 200 passed \"status 20O\", a criterion that does not read: a typo turns the request's check off");
        Assert.Contains("status takes a number", results[0].Actual.English, StringComparison.Ordinal);
        Assert.True(results[1].Passed, $"The criterion that reads failed on a 200 whose body is ok: {results[1].Actual.English}");
    }

    private void A_file_whose_criteria_all_read_has_no_problem()
    {
        HttpFile file = HttpFile.Parse("api.http", "# @expect status 2xx\n# @expect json $.items[0].name equals \"Ada\"\nGET http://localhost:5000/items\n");

        Assert.Empty(file.Problems);
        Assert.Equal(["status 2xx", "json $.items[0].name equals Ada"], Assert.Single(file.Requests).Expectations.Select(e => e.ToString()));
    }
}
