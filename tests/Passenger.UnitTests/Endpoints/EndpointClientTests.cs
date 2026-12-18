using Passenger.App.Endpoints;

namespace Passenger.UnitTests.Endpoints;

/// <summary>A request of an .http file made ready to send: a multipart body sent with its framing's lines ended in CRLF, by
/// which a server finds its parts, where the file ends them as the editor does, each part's own lines as written; any other
/// body sent as written. And an answer's body read as text: by the byte order mark it starts with, left out, else in its
/// type's charset, else UTF-8; shown as its type and size where it is binary, and offered to be saved under a name.</summary>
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

    /// <summary>An answer's body is offered to be saved under the name its Content-Disposition gives (its folders left out),
    /// else its address's last part, else "response", with the extension its type has where the name has none.</summary>
    [Fact]
    public void An_answers_body_is_offered_under_its_content_dispositions_name_else_its_routes_with_its_types_extension() => Cases.Each(
        ((string Url, string? Type, string? Disposition, string Name, string What)[])[
            ("http://localhost/api/invoices/42", "application/pdf", "attachment; filename=\"invoice-42.pdf\"", "invoice-42.pdf", "a quoted file name"),
            ("http://localhost/cv", "application/pdf", "attachment; filename*=UTF-8''r%C3%A9sum%C3%A9.pdf; filename=\"resume.pdf\"", "résumé.pdf", "an encoded name before the plain one"),
            ("http://localhost/x", "text/plain", "attachment; filename=\"..\\..\\secrets/notes.txt\"", "notes.txt", "a name with folders"),
            ("http://localhost/report", "application/pdf", "attachment; filename=report", "report.pdf", "a name with no extension"),
            ("http://localhost/api/reports/42", "application/pdf", null, "42.pdf", "the route's last part and its type's extension"),
            ("http://localhost/files/report.csv?v=2", "application/octet-stream", null, "report.csv", "the route's own extension"),
            ("http://localhost/items", "application/problem+json; charset=utf-8", null, "items.json", "a JSON kind's suffix"),
            ("http://localhost/my%20notes", "text/markdown", null, "my notes.txt", "an escaped route, text of no known extension"),
            ("http://localhost/", "application/json", null, "response.json", "no route"),
            ("http://localhost/blob", "application/x-unknown", null, "blob.bin", "a type of no known extension")],
        row => Assert.Equal(row.Name, new EndpointResponse
        {
            Url = row.Url,
            Headers = [.. row.Type is null ? [] : new[] { new KeyValuePair<string, string>("Content-Type", row.Type) },
                .. row.Disposition is null ? [] : new[] { new KeyValuePair<string, string>("Content-Disposition", row.Disposition) }],
        }.FileName),
        row => row.What);

    /// <summary>A binary body (a NUL in its first bytes, as the editor tells one) shows as its type and size, never as
    /// its bytes read as text; a text body shows as it came.</summary>
    [Fact]
    public void A_binary_body_shows_its_type_and_size_and_a_text_one_itself()
    {
        byte[] pdf = [.. "%PDF-1.7\n"u8, 0x00, 0xFF, 0x10, .. "%%EOF"u8];
        EndpointResponse binary = new() { Bytes = pdf, Size = pdf.Length, Body = EndpointClient.Decode(pdf, null), Headers = [new("Content-Type", "application/pdf")] };
        Assert.Equal($"A binary body (application/pdf, {Passenger.Core.Sizes.Words(pdf.Length).English}). Save Body writes it to a file as it came.", binary.Pretty);
        byte[] text = "plain words"u8.ToArray();
        Assert.Equal("plain words", new EndpointResponse { Bytes = text, Size = text.Length, Body = "plain words" }.Pretty);
    }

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
