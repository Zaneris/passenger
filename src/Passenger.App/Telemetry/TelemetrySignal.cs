using System.Globalization;
using System.Text;
using System.Text.Json;
using Passenger.App.Aspire;
using Passenger.Core;
using Passenger.Roslyn.Extension;

namespace Passenger.App.Telemetry;

/// <summary>A log, a span or a metric chosen, by what tells the code that writes it: a log's template and level, a span's
/// name and its source's, an instrument's and its meter's. The values a log was written with stay here, never the language
/// server's.</summary>
internal sealed class TelemetrySignal(TelemetryKind kind, string? name, string? scope, string title)
{
    private Dictionary<string, string>? fields;

    public TelemetryKind Kind { get; } = kind;
    public string? Name { get; } = name;
    public string? Scope { get; } = scope;
    public string? Level { get; private init; }
    public string Title { get; } = title;

    /// <summary>The service that wrote it and the resource it ran as, as its record names them; null for a metric's.</summary>
    public (string? Service, string? Resource) From { get; private init; }

    /// <summary>The file and line (from one) its program says it was written at, as its attributes name them.</summary>
    public (string Path, int Line)? Written { get; private init; }

    public Words Label => Words.Verbatim(TextCuts.To(Title.ReplaceLineEndings(" "), 96));

    public static TelemetrySignal Of(AspireStructuredLog log)
    {
        Dictionary<string, string> attributes = Attributes(log.Data);
        string? format = attributes.GetValueOrDefault("{OriginalFormat}") ?? attributes.GetValueOrDefault("OriginalFormat");
        return new TelemetrySignal(TelemetryKind.Log, format, null, log.Message)
        {
            fields = attributes,
            Level = AspireJson.String(log.Data, "severity")?.ToUpperInvariant() switch
            {
                "TRACE" => "Trace",
                "DEBUG" => "Debug",
                "INFO" or "INFORMATION" => "Information",
                "WARN" or "WARNING" => "Warning",
                "ERROR" => "Error",
                "CRITICAL" or "FATAL" => "Critical",
                _ => null,
            },
            Written = Place(log.Data),
            From = (log.ServiceName, log.ResourceName),
        };
    }

    public static TelemetrySignal Of(AspireSpan span) => new(TelemetryKind.Span, span.Name, span.ActivitySource, span.Name ?? string.Empty)
    {
        Written = Place(span.Data),
        From = (span.Service, span.Source),
    };

    private static Dictionary<string, string> Attributes(JsonElement data)
    {
        Dictionary<string, string> attributes = [];
        foreach (JsonProperty field in AspireJson.Properties(data, "attributes"))
        {
            attributes[field.Name] = field.Value.ToString();
        }
        return attributes;
    }

    /// <summary>Where the program's code wrote a record, as its code attributes say it: the file by its path as the program
    /// names it, and the line from one; null where they name none.</summary>
    public static (string Path, int Line)? Place(JsonElement data)
    {
        JsonProperty[] attributes = [.. AspireJson.Properties(data, "attributes")];
        string? path = attributes.Where(item => item.Name is "code.file.path" or "code.filepath" && item.Value.ValueKind == JsonValueKind.String)
            .Select(item => item.Value.GetString()).LastOrDefault();
        JsonElement line = attributes.LastOrDefault(item => item.Name is "code.line.number" or "code.lineno").Value;
        return path is { Length: > 0 } && int.TryParse(line.ValueKind is JsonValueKind.String or JsonValueKind.Number ? line.ToString() : null,
            NumberStyles.Integer, CultureInfo.InvariantCulture, out int number) && number > 0 ? (path, number) : null;
    }

    /// <summary>Some exporters keep a rendered message alone. Accept a template only when its literals and the log's
    /// actual named fields reconstruct the message, never from a substring or an arbitrary wildcard.</summary>
    public bool Matches(string template)
    {
        if (Kind != TelemetryKind.Log || Name is not null)
        {
            return Name == template;
        }
        if (Title == template)
        {
            return true;
        }
        if (fields is null || !template.Contains('{', StringComparison.Ordinal))
        {
            return false;
        }
        StringBuilder rendered = new();
        for (int i = 0; i < template.Length && rendered.Length <= Title.Length; i++)
        {
            char c = template[i];
            if (c is '{' or '}' && i + 1 < template.Length && template[i + 1] == c)
            {
                rendered.Append(c);
                i++;
            }
            else if (c == '{')
            {
                int end = template.IndexOf('}', i + 1);
                if (end < 0 || !fields.TryGetValue(template[(i + 1)..end], out string? value))
                {
                    return false;
                }
                rendered.Append(value);
                i = end;
            }
            else
            {
                rendered.Append(c);
            }
        }
        return rendered.Equals(Title.AsSpan());
    }
}
