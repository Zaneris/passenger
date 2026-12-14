using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Json;
using Google.Protobuf;
using Passenger.App.Containers;

namespace Passenger.App.Telemetry;

/// <summary>The field numbers of Metric's data variants in OTLP.</summary>
internal enum OtlpKind
{
    Gauge = 5,
    Sum = 7,
    Histogram = 9,
    ExponentialHistogram = 10,
    Summary = 11,
}

/// <summary>One OTLP stream. A point's attributes belong to its identity, as do its resource and instrumentation scope.</summary>
internal sealed record ExportedSeries(string Resource, string Meter, string Scope, string Instrument, string Unit, string Attributes, OtlpKind Kind)
{
    public TelemetryLink? Reported { get; init; }

    /// <summary>For distributions the value drawn is the reported sample count, never an inferred percentile.</summary>
    public bool Count => Kind is OtlpKind.Histogram or OtlpKind.ExponentialHistogram or OtlpKind.Summary;
}

/// <summary>One measurement sampled by the exporter, independent of the chart's series identity.</summary>
internal sealed record MetricSample(string TraceId, string? SpanId);

/// <summary>The part of OTLP's protobuf ExportMetricsServiceRequest that the charts read. See opentelemetry-proto's
/// metrics/v1/metrics.proto and common/v1/common.proto. A message's fields may arrive in any order. Unknown fields,
/// buckets and the exemplar's values and attributes are skipped. No aggregation across dimensions.</summary>
internal static class OtlpPoints
{
    public static IEnumerable<(ExportedSeries Series, double Value, MetricSample? Sample)> Read(byte[] body, Func<string, string> mask)
    {
        foreach (ByteString resource in Fields(ByteString.CopyFrom(body), 1))
        {
            string origin = Attributes(First(resource, 1), 1, mask);
            foreach (ByteString group in Fields(resource, 2))
            {
                ByteString scope = First(group, 1);
                string meter = Text(scope, 1, mask);
                string version = Text(scope, 2, mask);
                string details = $"{version} {Attributes(scope, 3, mask)}".Trim();
                foreach (ByteString metric in Fields(group, 2))
                {
                    string name = Text(metric, 1, mask);
                    string unit = Text(metric, 3, mask);
                    if (name.Length == 0)
                    {
                        continue;
                    }
                    foreach ((OtlpKind kind, ByteString data) in Data(metric))
                    {
                        int attributes = kind switch { OtlpKind.Histogram => 9, OtlpKind.ExponentialHistogram => 1, _ => 7 };
                        foreach (ByteString point in Fields(data, 1))
                        {
                            if (Value(point, kind, out MetricSample? sample) is not { } value || !double.IsFinite(value))
                            {
                                continue;
                            }
                            string labels = Attributes(point, attributes, mask, out TelemetryLink? location);
                            yield return (new ExportedSeries(origin, meter, details, name, unit, labels, kind) { Reported = location }, value, sample);
                        }
                    }
                }
            }
        }
    }

    /// <summary>Length-delimited fields only: embedded messages and strings.</summary>
    private static IEnumerable<ByteString> Fields(ByteString message, int field)
    {
        using CodedInputStream input = message.CreateCodedInput();
        while (!input.IsAtEnd)
        {
            if (input.ReadTag() == WireFormat.MakeTag(field, WireFormat.WireType.LengthDelimited))
            {
                yield return input.ReadBytes();
            }
            else
            {
                input.SkipLastField();
            }
        }
    }

    private static ByteString First(ByteString message, int field) => Fields(message, field).FirstOrDefault() ?? ByteString.Empty;

    private static string Text(ByteString message, int field, Func<string, string> mask) => mask(Limited(First(message, field).ToStringUtf8()));

    private static IEnumerable<(OtlpKind Kind, ByteString Data)> Data(ByteString metric)
    {
        using CodedInputStream input = metric.CreateCodedInput();
        while (!input.IsAtEnd)
        {
            uint tag = input.ReadTag();
            OtlpKind field = (OtlpKind)WireFormat.GetTagFieldNumber(tag);
            if (Enum.IsDefined(field) && WireFormat.GetTagWireType(tag) == WireFormat.WireType.LengthDelimited)
            {
                yield return (field, input.ReadBytes());
            }
            else
            {
                input.SkipLastField();
            }
        }
    }

    /// <summary>NumberDataPoint's double or signed integer, or a distribution's count (zero may be omitted). Skip
    /// points flagged NO_RECORDED_VALUE, even when the flag follows the value.</summary>
    private static double? Value(ByteString point, OtlpKind kind, out MetricSample? sample)
    {
        sample = null;
        bool number = kind is OtlpKind.Gauge or OtlpKind.Sum;
        double? value = number ? null : 0;
        using CodedInputStream input = point.CreateCodedInput();
        while (!input.IsAtEnd)
        {
            switch (input.ReadTag())
            {
                case 33:
                    value = number ? input.ReadDouble() : input.ReadFixed64();
                    break;
                case 49 when number:
                    value = input.ReadSFixed64();
                    break;
                case 42 when number:
                case 66 when kind == OtlpKind.Histogram:
                case 90 when kind == OtlpKind.ExponentialHistogram:
                    ByteString exemplar = input.ReadBytes();
                    if (Identity(exemplar, 5, 16) is { } trace)
                    {
                        sample = new MetricSample(trace, Identity(exemplar, 4, 8));
                    }
                    break;
                case 64 when kind is OtlpKind.Gauge or OtlpKind.Sum or OtlpKind.Summary:
                case 80 when kind is OtlpKind.Histogram or OtlpKind.ExponentialHistogram:
                    if ((input.ReadUInt32() & 1) != 0)
                    {
                        return null;
                    }
                    break;
                default:
                    input.SkipLastField();
                    break;
            }
        }
        return value;
    }

    private static string? Identity(ByteString exemplar, int field, int length)
    {
        ReadOnlySpan<byte> id = First(exemplar, field).Span;
        return id.Length == length && id.ContainsAnyExcept((byte)0) ? Convert.ToHexStringLower(id) : null;
    }

    private static string Attributes(ByteString message, int field, Func<string, string> mask, int depth = 0) =>
        Attributes(message, field, mask, out _, depth);

    private static string Attributes(ByteString message, int field, Func<string, string> mask, out TelemetryLink? location, int depth = 0)
    {
        List<string> pairs = [];
        Dictionary<string, string>? code = null;
        foreach (ByteString entry in Fields(message, field))
        {
            string key = Text(entry, 1, mask);
            string value = ContainerSecrets.Secret(key) ? ContainerSecrets.Masked : Attribute(First(entry, 2), mask, depth);
            if (depth == 0 && key.StartsWith("code.", StringComparison.Ordinal))
            {
                code ??= [];
                code[key] = value is ['"', ..] ? JsonSerializer.Deserialize<string>(value)! : value;
            }
            if (pairs.Count >= 128)
            {
                throw new InvalidDataException();
            }
            string label = key.All(c => char.IsLetterOrDigit(c) || c is '.' or '_' or '-') ? key : Quoted(key);
            pairs.Add($"{label}={value}");
        }
        pairs.Sort(StringComparer.Ordinal);
        location = code is null ? null : TelemetrySignal.Location(code);
        return Limited(string.Join(", ", pairs));
    }

    /// <summary>AnyValue, with quoted strings so that e.g. "1" and the integer 1 stay apart. Bound nesting as well as
    /// the size of an individual label retained beyond the request.</summary>
    private static string Attribute(ByteString message, Func<string, string> mask, int depth)
    {
        if (depth >= 8)
        {
            throw new InvalidDataException();
        }
        using CodedInputStream input = message.CreateCodedInput();
        return input.ReadTag() switch
        {
            10 => Quoted(mask(Limited(input.ReadString()))),
            16 => input.ReadBool() ? "true" : "false",
            24 => input.ReadInt64().ToString(CultureInfo.InvariantCulture),
            33 => Floating(input.ReadDouble()),
            42 => "[" + Limited(string.Join(", ", Fields(input.ReadBytes(), 1).Select(item => Attribute(item, mask, depth + 1)))) + "]",
            50 => "{" + Attributes(input.ReadBytes(), 1, mask, depth + 1) + "}",
            58 => $"base64({Limited(input.ReadBytes().ToBase64())})",
            _ => string.Empty,
        };
    }

    private static string Quoted(string value) => "\"" + JsonEncodedText.Encode(value, JavaScriptEncoder.UnsafeRelaxedJsonEscaping).Value + "\"";

    private static string Floating(double number)
    {
        string value = number.ToString("R", CultureInfo.InvariantCulture);
        return double.IsFinite(number) && !value.AsSpan().ContainsAny('.', 'E') ? value + ".0" : value;
    }

    private static string Limited(string value) => value.Length <= 4096 ? value : throw new InvalidDataException();
}
