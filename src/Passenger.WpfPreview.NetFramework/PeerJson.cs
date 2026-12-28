using System.Text.Json;
using System.Text.Json.Serialization.Metadata;

namespace System.Text.Json
{
    /// <summary>What the previewer calls of System.Text.Json beyond the inspectors, answered by their own writer.</summary>
    internal static class JsonElements
    {
        extension(JsonSerializer)
        {
            public static JsonElement SerializeToElement<T>(T value, object? options) => new(value);
        }
    }
}

namespace Passenger.Core
{
    /// <summary>What Passenger's previewers write and read their messages with (src/Passenger.Core/JsonLines.cs), which the
    /// inspectors' own reader and writer does with no options.</summary>
    internal static class PeerJson
    {
        public static object? Options => null;

        public static JsonTypeInfo<T> Of<T>() => new();
    }
}
