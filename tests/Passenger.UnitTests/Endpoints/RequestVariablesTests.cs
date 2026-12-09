using Passenger.App.Endpoints;

namespace Passenger.UnitTests.Endpoints;

/// <summary>Request variables as Visual Studio's .http files write them: a value taken from the last exchange of a request
/// the file names, its answer's or what it sent, a header by its name, the body whole, by a JSONPath or by an XPath; a
/// request not yet sent named for the person to send, and each value taken kept with the header it went in.</summary>
public sealed class RequestVariablesTests
{
    private static readonly SentExchange Login = new(
        [new("Content-Type", "application/json"), new("X-Trace", "t-42")],
        """{"user":"ada"}""",
        new EndpointResponse
        {
            Status = 200,
            Headers = [new("Location", "/users/7"), new("Set-Cookie", "a=1"), new("set-cookie", "b=2")],
            Body = """{"accessToken":"t0k3n-of-login","items":[{"name":"Ada"},{"name":"Grace","age":36}]}""",
        });

    private static readonly SentExchange Xml = new([], string.Empty, new EndpointResponse
    {
        Status = 200,
        Body = """<auth><token kind="bearer">x1</token></auth>""",
    });

    private static readonly FileRequests Requests = new(["login", "xml", "refresh", "Get a token"],
        new Dictionary<string, SentExchange>(StringComparer.Ordinal) { ["login"] = Login, ["xml"] = Xml, ["Get a token"] = Login });

    /// <summary>Each request variable takes its value from its request's last exchange, or says why it takes none.</summary>
    [Fact]
    public void A_request_variable_takes_its_value_from_its_requests_last_exchange() => Cases.All(
        (nameof(A_header_is_read_by_its_name_in_any_case_from_the_answer_or_from_what_was_sent), A_header_is_read_by_its_name_in_any_case_from_the_answer_or_from_what_was_sent),
        (nameof(A_star_is_the_whole_body_of_the_answer_or_of_what_was_sent), A_star_is_the_whole_body_of_the_answer_or_of_what_was_sent),
        (nameof(A_JSONPath_reads_into_an_array_and_one_reaching_nothing_says_where), A_JSONPath_reads_into_an_array_and_one_reaching_nothing_says_where),
        (nameof(An_XPath_reads_an_XML_body_and_a_DTD_is_refused), An_XPath_reads_an_XML_body_and_a_DTD_is_refused),
        (nameof(A_request_not_yet_sent_is_named_to_send_first_and_a_name_no_request_has_is_no_request_variable),
            A_request_not_yet_sent_is_named_to_send_first_and_a_name_no_request_has_is_no_request_variable),
        (nameof(Each_value_taken_is_kept_with_its_reference_and_the_header_it_went_in), Each_value_taken_is_kept_with_its_reference_and_the_header_it_went_in));

    private void A_header_is_read_by_its_name_in_any_case_from_the_answer_or_from_what_was_sent()
    {
        Assert.Equal("/users/7", Filled("{{login.response.headers.location}}"));
        Assert.Equal("a=1, b=2", Filled("{{login.response.headers.Set-Cookie}}"));
        Assert.Equal("t-42", Filled("{{ login.request.headers.X-TRACE }}"));
        Assert.Equal(["the last answer of login has no ETag header"], Unread("{{login.response.headers.ETag}}"));
    }

    private void A_star_is_the_whole_body_of_the_answer_or_of_what_was_sent()
    {
        Assert.Equal(Login.Response.Body, Filled("{{login.response.body.*}}"));
        Assert.Equal("""{"user":"ada"}""", Filled("{{login.request.body.*}}"));
    }

    private void A_JSONPath_reads_into_an_array_and_one_reaching_nothing_says_where()
    {
        Assert.Equal("Bearer t0k3n-of-login", Filled("Bearer {{login.response.body.$.accessToken}}"));
        Assert.Equal("Grace is 36", Filled("{{login.response.body.$.items[1].name}} is {{login.response.body.$.items[1].age}}"));
        Assert.Equal("""{"name":"Grace","age":36}""", Filled("{{login.response.body.$.items[1]}}"));
        Assert.Equal(["the last answer of login has nothing at $.items[5].name"], Unread("{{login.response.body.$.items[5].name}}"));
        Assert.Equal(["the body is no JSON"], Unread("{{xml.response.body.$.token}}"));
        Assert.StartsWith("\"$..name\" is no path", Assert.Single(Unread("{{login.response.body.$..name}}")), StringComparison.Ordinal);
    }

    private void An_XPath_reads_an_XML_body_and_a_DTD_is_refused()
    {
        Assert.Equal("x1", Filled("{{xml.response.body./auth/token}}"));
        Assert.Equal("bearer", Filled("{{xml.response.body.//token/@kind}}"));
        Assert.Equal("1", Filled("{{xml.response.body.count(//token)}}"));
        Assert.Equal(["the last answer of xml has nothing at /auth/user"], Unread("{{xml.response.body./auth/user}}"));
        SentExchange dtd = Xml with { Response = Xml.Response with { Body = "<!DOCTYPE auth [<!ENTITY e SYSTEM \"file:///etc/passwd\">]><auth>&e;</auth>" } };
        FileRequests withDtd = Requests with { Sent = new Dictionary<string, SentExchange>(StringComparer.Ordinal) { ["xml"] = dtd } };
        HttpVariables.Filling filling = new() { Requests = withDtd };
        HttpVariables.Resolve("{{xml.response.body./auth}}", new Dictionary<string, string>(), filling);
        Assert.Equal(["the body is no XML"], filling.Unread.Select(u => u.Why.English));
    }

    private void A_request_not_yet_sent_is_named_to_send_first_and_a_name_no_request_has_is_no_request_variable()
    {
        HttpVariables.Filling filling = new() { Requests = Requests };
        string text = HttpVariables.Resolve("{{refresh.response.body.$.token}} {{nobody.response.body.$.token}}", new Dictionary<string, string>(), filling);
        Assert.Equal("{{refresh.response.body.$.token}} {{nobody.response.body.$.token}}", text);
        Assert.Equal([("{{refresh.response.body.$.token}}", "refresh")], filling.Unsent);
        Assert.Equal(["nobody.response.body.$.token"], filling.Unresolved);

        // The issue's example, through a file variable too: sent only once its request has been.
        EndpointRequest me = new("/f/api.http", 9, string.Empty, "GET", "http://localhost:5000/me", [new("Authorization", "{{auth}}")], string.Empty, []);
        Dictionary<string, string> variables = new(StringComparer.Ordinal) { ["auth"] = "Bearer {{refresh.response.body.$.accessToken}}" };
        (EndpointCall? call, Passenger.Core.Words? problem, string? first) = EndpointClient.Prepare(me, me.Method, me.Url, me.Headers, me.Body, variables, null, Requests);
        Assert.Null(call);
        Assert.Equal("refresh", first);
        Assert.Equal("No value for {{refresh.response.body.$.accessToken}}: refresh has not been sent since the folder opened", problem?.English);
        FileRequests sent = Requests with { Sent = new Dictionary<string, SentExchange>(Requests.Sent, StringComparer.Ordinal) { ["refresh"] = Login } };
        (call, problem, first) = EndpointClient.Prepare(me, me.Method, me.Url, me.Headers, me.Body, variables, null, sent);
        Assert.True(call is not null, $"The request was not made ready once its request had been sent: {problem?.English}");
        Assert.Equal("Bearer t0k3n-of-login", Assert.Single(call.Headers).Value);
        Assert.Null(first);
    }

    /// <summary>What masks a secret a request takes reads each value by its reference's words and the header it went in.</summary>
    private void Each_value_taken_is_kept_with_its_reference_and_the_header_it_went_in()
    {
        EndpointRequest send = new("/f/api.http", 3, string.Empty, "GET", "http://localhost:5000/{{login.response.body.$.items[1].name}}",
            [new("X-Api-Key", "{{Get a token.response.body.$.items[0].name}}")], string.Empty, []);
        (EndpointCall? call, Passenger.Core.Words? problem, _) = EndpointClient.Prepare(send, send.Method, send.Url, send.Headers, send.Body,
            new Dictionary<string, string>(), null, Requests);
        Assert.True(call is not null, $"The request was not made ready: {problem?.English}");
        Assert.Equal([("login", "$.items[1].name", "Grace", null), ("Get a token", "$.items[0].name", "Ada", "X-Api-Key")],
            call.Taken.Select(t => (t.Reference.Request, t.Reference.Part, t.Value, t.Header)));
        Assert.Equal("http://localhost:5000/Grace", call.Url);

        EndpointRequest unsendable = send with { Url = "ftp://{{login.response.body.$.accessToken}}" };
        (call, problem, _) = EndpointClient.Prepare(unsendable, unsendable.Method, unsendable.Url, [], string.Empty, new Dictionary<string, string>(), null, Requests);
        Assert.Null(call);
        Assert.Equal("\"ftp://{{login.response.body.$.accessToken}}\" is no http or https URL", problem?.English);
    }

    private static string Filled(string text)
    {
        HttpVariables.Filling filling = new() { Requests = Requests };
        string filled = HttpVariables.Resolve(text, new Dictionary<string, string>(), filling);
        Assert.True(filling.Unread.Count == 0 && filling.Unsent.Count == 0 && filling.Unresolved.Count == 0,
            $"{text} took no value: {string.Join("; ", filling.Unread.Select(u => u.Why.English).Concat(filling.Unsent.Select(u => u.Request)).Concat(filling.Unresolved))}");
        return filled;
    }

    private static IReadOnlyList<string> Unread(string text)
    {
        HttpVariables.Filling filling = new() { Requests = Requests };
        Assert.Equal(text, HttpVariables.Resolve(text, new Dictionary<string, string>(), filling));
        return [.. filling.Unread.Select(u => u.Why.English)];
    }
}
