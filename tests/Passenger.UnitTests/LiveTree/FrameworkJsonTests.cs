using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using Passenger.Inspector;
using Json = Passenger.Inspector.NetFramework.Json;

namespace Passenger.UnitTests.LiveTree;

/// <summary>The inspectors' own reader and writer of the wire's JSON, for an app on .NET Framework, held to System.Text.Json over
/// seeded random messages of every kind the wire carries: what either writes the other reads as the same message, strings
/// with quotes, control characters and halves of a character among them, and every number at its ends.</summary>
public sealed class FrameworkJsonTests
{
    private static readonly string[] Pieces =
    [
        "a", "Zz", "é", "日本", "👩‍💻", "\"", "\\", "/", "\b", "\f", "\n", "\r", "\t", "\0", "\u001f", "\u007f", "\u2028", "\u2029", "\ud83d", "\ude00", "\ufffd", "<", "&", "'", "{", "}", ":", ",", " ",
    ];

    [Fact]
    public void Each_reads_what_the_other_writes()
    {
        Random random = new(3772);
        for (int round = 0; round < 400; round++)
        {
            Held(WireJson.Default.Request);
            Held(WireJson.Default.Reply);
            Held(WireJson.Default.BindingFailure);
            Held(WireJson.Default.XamlRead);
            Held(WireJson.Default.XamlValues);
            Held(WireJson.Default.InspectorSaid);
            Held(WireJson.Default.SourcePlace);

            void Held<T>(JsonTypeInfo<T> type) where T : class
            {
                T message = (T)Made(typeof(T), random, 0)!;
                string theirs = JsonSerializer.Serialize(message, type);
                string ours = Json.Write(message);
                Assert.True(Again(ours) == theirs, $"Round {round}: System.Text.Json reads another {typeof(T).Name} than was written:\n{ours}\n{theirs}");
                Assert.True(JsonSerializer.Serialize((T)Json.Read(theirs, typeof(T))!, type) == theirs, $"Round {round}: ours reads another {typeof(T).Name} than was written:\n{theirs}");

                string Again(string written) => JsonSerializer.Serialize(JsonSerializer.Deserialize(written, type)!, type);
            }
        }
    }

    [Fact]
    public void What_does_not_read_is_a_JsonException() => Assert.All(
        (string[])["", "{", "[1", "{\"id\"}", "{\"id\":}", "{\"id\":1,}", "{\"id\":1}x", "\"a", "{\"method\":\"\\u12\"}", "{\"id\":1,\"method\":3}", new string('[', 10_000)],
        text => Assert.Throws<JsonException>(() => Json.Read(text, typeof(Request))));

    /// <summary>A value of a type of the wire's, each part at random: what may be null null at times.</summary>
    private static object? Made(Type type, Random random, int depth)
    {
        if (Nullable.GetUnderlyingType(type) is { } held)
        {
            return random.Next(3) == 0 ? null : Made(held, random, depth);
        }
        if (type == typeof(string))
        {
            StringBuilder text = new();
            for (int i = random.Next(6); i > 0; i--)
            {
                text.Append(Pieces[random.Next(Pieces.Length)]);
            }
            return text.ToString();
        }
        if (type == typeof(bool))
        {
            return random.Next(2) == 0;
        }
        if (type == typeof(int))
        {
            return random.Next(4) switch { 0 => int.MinValue, 1 => int.MaxValue, 2 => 0, _ => random.Next() - (int.MaxValue / 2) };
        }
        if (type == typeof(long))
        {
            return random.Next(4) switch { 0 => long.MinValue, 1 => long.MaxValue, 2 => 0L, _ => random.NextInt64(long.MinValue, long.MaxValue) };
        }
        if (type == typeof(double))
        {
            double any = BitConverter.Int64BitsToDouble(random.NextInt64(long.MinValue, long.MaxValue));
            return random.Next(6) switch { 0 => double.MaxValue, 1 => double.Epsilon, 2 => 0.1, 3 => -12.25, 4 => 1e21, _ => double.IsFinite(any) ? any : -0.0 };
        }
        if (type.IsEnum)
        {
            Array named = type.GetEnumValues();
            return named.GetValue(random.Next(named.Length));
        }
        if (type == typeof(byte[]))
        {
            byte[] bytes = new byte[random.Next(20)];
            random.NextBytes(bytes);
            return bytes;
        }
        if (type.IsGenericType && type.GetGenericTypeDefinition() == typeof(IReadOnlyList<>))
        {
            Type of = type.GetGenericArguments()[0];
            Array list = Array.CreateInstance(of, depth > 4 ? 0 : random.Next(4));
            for (int i = 0; i < list.Length; i++)
            {
                list.SetValue(Made(of, random, depth + 1), i);
            }
            return list;
        }
        if (type.IsGenericType && type.GetGenericTypeDefinition() == typeof(IReadOnlyDictionary<,>))
        {
            Type[] kinds = type.GetGenericArguments();
            System.Collections.IDictionary entries = (System.Collections.IDictionary)Activator.CreateInstance(typeof(Dictionary<,>).MakeGenericType(kinds))!;
            for (int i = random.Next(3); i > 0; i--)
            {
                // Told apart by a number of their own, as half characters read back alike.
                entries[kinds[0] == typeof(long) ? (long)i : $"{Made(typeof(string), random, depth)}{i}"] = Made(kinds[1], random, depth + 1);
            }
            return entries;
        }
        NullabilityInfoContext nullability = new();
        ConstructorInfo constructor = type.GetConstructors().OrderByDescending(c => c.GetParameters().Length).First();
        object made = constructor.Invoke([.. constructor.GetParameters().Select(p => MayBeNull(nullability.Create(p)) ? null : Made(p.ParameterType, random, depth + 1))]);
        foreach (PropertyInfo property in type.GetProperties().Where(p => p.CanWrite && !constructor.GetParameters().Any(g => g.Name == p.Name)))
        {
            property.SetValue(made, MayBeNull(nullability.Create(property)) ? null : Made(property.PropertyType, random, depth + 1));
        }
        return made;

        // What refers to its own kind ends within a few.
        bool MayBeNull(NullabilityInfo of) => of.WriteState == NullabilityState.Nullable && (depth > 4 || random.Next(3) == 0);
    }
}
