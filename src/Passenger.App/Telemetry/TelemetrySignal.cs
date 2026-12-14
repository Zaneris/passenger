using System.Globalization;
using System.Text;
using System.Text.Json;
using Passenger.App.Aspire;
using Passenger.App.ToolWindows;
using Passenger.Core;
using Passenger.Roslyn.Extension;

namespace Passenger.App.Telemetry;

/// <summary>A location reported by an application. Its path has to be matched to a workspace file before it can be used.</summary>
internal sealed record TelemetryLink(string Path, int Line, int Column) : LinkTarget;

/// <summary>The identity to look up in the selected project, independent of the words shown in the chart or log.
/// Formatted log values stay here, outside the language server.</summary>
internal sealed class TelemetrySignal(TelemetryKind kind, string? name, string? scope, string title)
{
    private Dictionary<string, string>? fields;
    private Words? reading;

    public TelemetryKind Kind { get; } = kind;
    public string? Name { get; } = name;
    public string? Scope { get; } = scope;
    public string? Level { get; private init; }
    public string Title { get; } = title;
    public TelemetryLink? Reported { get; init; }
    public MetricSample? Sample { get; private set; }
    public event EventHandler? Changed;

    public Words Label => Words.Verbatim(TextCuts.To(Title.ReplaceLineEndings(" "), 96));

    public Words Annotation => reading is { } value ? TelemetryWords.SeriesReading(Label, value) : Label;

    public void Read(Words value, MetricSample? sample)
    {
        Sample = sample;
        if (reading != value)
        {
            reading = value;
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }

    public static TelemetrySignal From(AspireStructuredLog log)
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
            Reported = Location(attributes),
        };
    }

    public static TelemetrySignal From(AspireSpan span) => new(TelemetryKind.Span, span.Name, span.ActivitySource, span.Name ?? string.Empty)
    {
        Reported = Location(Attributes(span.Data)),
        reading = AspireJson.DurationMs(span.Data) is double took ? TelemetryWords.TookMilliseconds(took) : null,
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

    internal static TelemetryLink? Location(Dictionary<string, string> attributes)
    {
        string? path = attributes.GetValueOrDefault("code.file.path") ?? attributes.GetValueOrDefault("code.filepath");
        int line = Number("code.line.number", "code.lineno");
        return path is { Length: > 0 and <= 4096 } && !path.Any(char.IsControl) && line > 0
            ? new TelemetryLink(path, line - 1, Math.Max(0, Number("code.column.number", "code.column") - 1)) : null;

        int Number(string current, string before) =>
            int.TryParse(attributes.GetValueOrDefault(current) ?? attributes.GetValueOrDefault(before), NumberStyles.None, CultureInfo.InvariantCulture, out int result)
                ? result : 0;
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
