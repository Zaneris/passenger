// What the wire's files call of System.Text.Json, answered by our own reader and writer (Json).

namespace System.Text.Json
{
    internal static class JsonSerializer
    {
        public static string Serialize<T>(T value, Serialization.Metadata.JsonTypeInfo<T> type) => Passenger.Inspector.NetFramework.Json.Write(value);

        public static byte[] SerializeToUtf8Bytes<T>(T value, Serialization.Metadata.JsonTypeInfo<T> type) => Encoding.UTF8.GetBytes(Serialize(value, type));

        public static T? Deserialize<T>(string text, Serialization.Metadata.JsonTypeInfo<T> type) where T : class => (T?)Passenger.Inspector.NetFramework.Json.Read(text, typeof(T));
    }

    internal sealed class JsonException(string message) : Exception(message);

    /// <summary>A value to be written within another as it is.</summary>
    public readonly struct JsonElement(object? held)
    {
        internal object? Held { get; } = held;
    }
}

namespace System.Text.Json.Serialization
{
    internal abstract class JsonSerializerContext;
}

namespace System.Text.Json.Serialization.Metadata
{
    public abstract class JsonTypeInfo;

    /// <summary>A type of the wire's, which our own reader and writer read by reflection as they come to it.</summary>
    public sealed class JsonTypeInfo<T> : JsonTypeInfo;
}

namespace Passenger.Inspector
{
    using System.Text.Json.Serialization.Metadata;

    internal sealed partial class WireJson
    {
        public static WireJson Default { get; } = new();

        public JsonTypeInfo<Request> Request { get; } = new();

        public JsonTypeInfo<Reply> Reply { get; } = new();

        public JsonTypeInfo<BindingFailure> BindingFailure { get; } = new();

        public JsonTypeInfo<InspectorSaid> InspectorSaid { get; } = new();

        public JsonTypeInfo<SourcePlace> SourcePlace { get; } = new();
    }
}

namespace Passenger.Core
{
    using System.Text.Json;
    using System.Text.Json.Serialization.Metadata;

    /// <summary>A peer's messages read as the rest of Passenger's (src/Passenger.Core/JsonLines.cs): one a line, one that does not read
    /// passed over.</summary>
    internal static class JsonLines
    {
        public static T? Read<T>(TextReader reader, JsonTypeInfo<T> type, Action<string, JsonException> unread) where T : class
        {
            while (reader.ReadLine() is { } line)
            {
                try
                {
                    if (JsonSerializer.Deserialize(line, type) is { } read)
                    {
                        return read;
                    }
                }
                catch (JsonException error)
                {
                    unread(line, error);
                }
            }
            return null;
        }
    }
}
