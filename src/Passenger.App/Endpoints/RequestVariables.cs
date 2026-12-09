using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.XPath;
using Passenger.Core;

namespace Passenger.App.Endpoints;

/// <summary>A named request's last exchange, as its request variables read it: the headers and body it went with, its
/// variables filled and a body's file read, and the answer that came.</summary>
public sealed record SentExchange(IReadOnlyList<KeyValuePair<string, string>> Headers, string Body, EndpointResponse Response);

/// <summary>A value a request variable took as a request was filled in, and the header it went in, if any.</summary>
public sealed record RequestValue(RequestVariables.Reference Reference, string Value, string? Header = null);

/// <summary>An .http file's request names (<c># @name</c>, or a <c>###</c> line's) and the last exchange of each the
/// session has had, which the file's request variables read.</summary>
public sealed record FileRequests(IReadOnlyList<string> Named, IReadOnlyDictionary<string, SentExchange> Sent)
{
    public static readonly FileRequests None = new([], new Dictionary<string, SentExchange>(StringComparer.Ordinal));
}

/// <summary>A request variable, as Visual Studio's .http files write one (<c>{{login.response.body.$.token}}</c>): a value
/// taken from the last exchange of the file's request so named, its <c>response</c> or its <c>request</c> as sent, of
/// that its <c>body</c> (<c>*</c> for the whole, a JSONPath as <see cref="Expectation"/> reads one, else an XPath) or a
/// header of its <c>headers</c>, by name in any case.</summary>
public static partial class RequestVariables
{
    /// <summary>A request variable read: the request it names, whether of its answer or of what it sent, of the body or
    /// the headers, and the body's path or the header's name.</summary>
    public sealed record Reference(string Request, bool Response, bool Body, string Part);

    /// <summary>A reference as written between its braces read as a request variable of one of the file's requests, the
    /// longest name it begins with; null where it is none.</summary>
    public static Reference? Read(string written, IReadOnlyList<string> named)
    {
        Reference? read = null;
        foreach (string name in named)
        {
            if (name.Length == 0 || name.Length <= (read?.Request.Length ?? 0) || written.Length <= name.Length || written[name.Length] != '.'
                || !written.StartsWith(name, StringComparison.Ordinal))
            {
                continue;
            }
            Match parts = Parts().Match(written, name.Length + 1);
            if (parts.Success && parts.Groups["part"].Value.Trim() is { Length: > 0 } part)
            {
                read = new Reference(name, parts.Groups["whose"].Value == "response", parts.Groups["what"].Value == "body", part);
            }
        }
        return read;
    }

    /// <summary>The value a request variable takes from its request's last exchange, or why it takes none.</summary>
    public static (string? Value, Words? Why) ValueOf(Reference reference, SentExchange exchange)
    {
        Words request = Words.Code(reference.Request);
        Words part = Words.Code(reference.Part);
        if (!reference.Body)
        {
            string[] values = [.. (reference.Response ? exchange.Response.Headers : exchange.Headers)
                .Where(h => h.Key.Equals(reference.Part, StringComparison.OrdinalIgnoreCase)).Select(h => h.Value)];
            return values.Length > 0 ? (string.Join(", ", values), null)
                : (null, reference.Response ? EndpointWords.AnswerHasNoHeader(request, part) : EndpointWords.SentNoHeader(request, part));
        }
        if (reference.Response && exchange.Response.Cut)
        {
            return (null, EndpointWords.CutNeedsWhole(Sizes.Words(EndpointClient.MostRead)));
        }
        string body = reference.Response ? exchange.Response.Body : exchange.Body;
        if (reference.Part == "*")
        {
            return (body, null);
        }
        Words nothing = reference.Response ? EndpointWords.AnswerHasNothingAt(request, part) : EndpointWords.SentNothingAt(request, part);
        if (!reference.Part.StartsWith('$'))
        {
            return XPathText(body, reference.Part, nothing);
        }
        if (!Expectation.IsPath(reference.Part))
        {
            return (null, EndpointWords.NotAPath(reference.Part));
        }
        return Expectation.JsonText(body, reference.Part) switch
        {
            (false, _) => (null, EndpointWords.NoJson),
            (true, { } found) => (found, null),
            _ => (null, nothing),
        };
    }

    /// <summary>The value a request variable written between braces takes in a request being filled in, its request's last
    /// exchange read; null where it takes none, which the filling keeps with why (<see cref="HttpVariables.Filling.Unsent"/>,
    /// <see cref="HttpVariables.Filling.Unread"/>).</summary>
    internal static string? Fill(string written, Reference reference, HttpVariables.Filling filling)
    {
        if (!filling.Requests.Sent.TryGetValue(reference.Request, out SentExchange? exchange))
        {
            filling.Unsent.Add((written, reference.Request));
            return null;
        }
        (string? value, Words? why) = ValueOf(reference, exchange);
        if (value is null)
        {
            filling.Unread.Add((written, why!));
            return null;
        }
        filling.Taken.Add(new RequestValue(reference, value));
        return value;
    }

    /// <summary>The paths of a JSON body's top members as a request variable writes them (<c>$.token</c>, <c>$["a.b"]</c>);
    /// none for a body that is no JSON object.</summary>
    public static IReadOnlyList<string> TopPaths(string body)
    {
        try
        {
            using JsonDocument document = JsonDocument.Parse(body);
            return document.RootElement.ValueKind != JsonValueKind.Object ? []
                : [.. document.RootElement.EnumerateObject().Select(m => PathTo(m.Name)).OfType<string>().Distinct(StringComparer.Ordinal)];
        }
        catch (JsonException)
        {
            return [];
        }
    }

    /// <summary>A top member's path as <see cref="Expectation"/> reads one, or null for a name no step of it can write.</summary>
    private static string? PathTo(string member) =>
        member.Length > 0 && member.IndexOfAny(['.', '[', ']']) < 0 ? "$." + member
        : !member.Contains('"', StringComparison.Ordinal) ? $"$[\"{member}\"]"
        : !member.Contains('\'', StringComparison.Ordinal) ? $"$['{member}']"
        : null;

    /// <summary>What an XPath finds in an XML body as text: the first node's value, or a number's, truth's or string's; where
    /// it finds nothing, <paramref name="nothing"/>. A DTD is refused, and nothing outside the body is read.</summary>
    private static (string? Value, Words? Why) XPathText(string body, string path, Words nothing)
    {
        XPathExpression expression;
        try
        {
            expression = XPathExpression.Compile(path);
        }
        catch (XPathException)
        {
            return (null, EndpointWords.NotAnXPath(path));
        }
        XPathNavigator root;
        try
        {
            using XmlReader reader = XmlReader.Create(new StringReader(body), new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null });
            root = new XPathDocument(reader).CreateNavigator();
        }
        catch (XmlException)
        {
            return (null, EndpointWords.NoXml);
        }
        object found;
        try
        {
            found = root.Evaluate(expression);
        }
        catch (XPathException)
        {
            return (null, EndpointWords.NotAnXPath(path));
        }
        return found switch
        {
            XPathNodeIterator nodes when nodes.MoveNext() && nodes.Current is { } first => (first.Value, null),
            double number => (number.ToString(CultureInfo.InvariantCulture), null),
            bool truth => (truth ? "true" : "false", null),
            string text => (text, null),
            _ => (null, nothing),
        };
    }

    /// <summary>A request variable's parts after its request's name and dot: <c>response</c> or <c>request</c>, <c>body</c>
    /// or <c>headers</c>, then the path or header name.</summary>
    [GeneratedRegex(@"\G(?<whose>response|request)\.(?<what>body|headers)\.(?<part>.+)$", RegexOptions.Singleline)]
    private static partial Regex Parts();
}
