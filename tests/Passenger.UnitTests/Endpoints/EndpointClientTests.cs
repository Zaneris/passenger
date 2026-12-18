using Passenger.App.Endpoints;

namespace Passenger.UnitTests.Endpoints;

/// <summary>A request of an .http file made ready to send: a multipart body sent with its framing's lines ended in CRLF, by
/// which a server finds its parts, where the file ends them as the editor does, each part's own lines as written; any other
/// body sent as written. And an answer's body read as text: by the byte order mark it starts with, left out, else in its
/// type's charset, else UTF-8.</summary>
public sealed class EndpointClientTests
{
    /// <summary>An answer's body is read as a browser reads one, its byte order mark never part of its text, so its JSON
    /// reads for an expectation and a request variable.</summary>
    [Fact]
    public void An_answers_body_is_read_by_its_byte_order_mark_then_its_types_charset_then_as_UTF_8() => Cases.Each(
        ((byte[] Bytes, string? Type, string Read, string What)[])[
            ([0xEF, 0xBB, 0xBF, (byte)'{', (byte)'}'], "application/json; charset=utf-8", "{}", "a UTF-8 mark under its own charset"),
            ([0xEF, 0xBB, 0xBF, (byte)'{', (byte)'}'], "application/json", "{}", "a UTF-8 mark with no charset"),
            ([0xFF, 0xFE, (byte)'h', 0, (byte)'i', 0], "text/plain; charset=utf-8", "hi", "a UTF-16 mark over another charset"),
            ([(byte)'c', (byte)'a', (byte)'f', 0xE9], "text/plain; charset=\"iso-8859-1\"", "café", "no mark, its type's charset"),
            ([(byte)'c', (byte)'a', (byte)'f', 0xC3, 0xA9], "text/plain; charset=no-such-charset", "café", "no mark, a charset that is none"),
            ([(byte)'c', (byte)'a', (byte)'f', 0xC3, 0xA9], null, "café", "no mark and no type")],
        row => Assert.Equal(row.Read, EndpointClient.Decode(row.Bytes, row.Type is null ? null : System.Net.Http.Headers.MediaTypeHeaderValue.Parse(row.Type))),
        row => row.What);

    private static EndpointCall Prepared(string contentType, string body)
    {
        KeyValuePair<string, string>[] headers = [new("Content-Type", contentType)];
        EndpointRequest request = new(Path.Combine(Path.GetTempPath(), "requests.http"), 1, string.Empty, "POST", "http://localhost:5123/upload", headers, body, []);
        (EndpointCall? call, Passenger.Core.Words? problem, _) = EndpointClient.Prepare(request, request.Method, request.Url, headers, body, new Dictionary<string, string>(), null);
        Assert.True(call is not null, $"The request was not made ready: {problem?.English}");
        return call;
    }

    /// <summary>A multipart body is framed by its boundary with CRLF line ends, any other body sent as
    /// written.</summary>
    [Fact]
    public void A_multipart_body_is_framed_as_written() => Cases.All(
        (nameof(A_multipart_bodys_framing_is_sent_with_its_lines_ended_in_CRLF_and_any_other_body_as_written),
            A_multipart_bodys_framing_is_sent_with_its_lines_ended_in_CRLF_and_any_other_body_as_written),
        (nameof(A_boundary_is_read_however_its_content_type_writes_it_and_a_body_framed_already_stays_so),
            A_boundary_is_read_however_its_content_type_writes_it_and_a_body_framed_already_stays_so),
        (nameof(A_nested_multipart_part_is_framed_by_its_own_boundary_and_text_outside_the_parts_goes_as_written),
            A_nested_multipart_part_is_framed_by_its_own_boundary_and_text_outside_the_parts_goes_as_written));

    private void A_multipart_bodys_framing_is_sent_with_its_lines_ended_in_CRLF_and_any_other_body_as_written()
    {
        const string Parts = "--passenger\nContent-Disposition: form-data; name=\"note\"\n\nhello\n--passenger--\n";
        Assert.Equal("--passenger\r\nContent-Disposition: form-data; name=\"note\"\r\n\r\nhello\r\n--passenger--\r\n",
            Prepared("multipart/form-data; boundary=passenger", Parts).Body);
        Assert.Equal("{\n  \"a\": 1\n}\n", Prepared("application/json", "{\n  \"a\": 1\n}\n").Body);
    }

    private void A_boundary_is_read_however_its_content_type_writes_it_and_a_body_framed_already_stays_so()
    {
        const string Framed = "--a b\r\nContent-Disposition: form-data; name=\"x\"\r\n\r\none\ntwo\r\n--a b--\r\n";
        Assert.Equal(Framed, Prepared("MULTIPART/form-data; charset=utf-8; BOUNDARY=\"a b\"", Framed).Body);
        Assert.Equal(Framed, Prepared("multipart/form-data; boundary=\"a b\"", Framed.Replace("--a b\r\n", "--a b\n", StringComparison.Ordinal)).Body);
    }

    /// <summary>The text before the first delimiter and after the last, which no reader takes for a part, stays as written,
    /// and a part that is itself multipart is framed by its own boundary, its parts' lines kept as any part's.</summary>
    private void A_nested_multipart_part_is_framed_by_its_own_boundary_and_text_outside_the_parts_goes_as_written()
    {
        const string Parts = "before\nit\n--outer\nContent-Type: multipart/mixed; boundary=inner\n\n--inner\nContent-Type: text/plain\n\na\nb\n--inner--\n--outer--\nafter\nit\n";
        Assert.Equal("before\nit\r\n--outer\r\nContent-Type: multipart/mixed; boundary=inner\r\n\r\n--inner\r\nContent-Type: text/plain\r\n\r\na\nb\r\n--inner--\r\n--outer--\r\nafter\nit\n",
            Prepared("multipart/mixed; boundary=outer", Parts).Body);
    }
}
