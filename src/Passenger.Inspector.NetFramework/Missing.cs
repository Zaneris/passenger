using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text;

// What .NET has and .NET Framework lacks of the framework's own, as far as the inspectors' shared sources call it, by the same
// names, so those sources read the same on both.

namespace System
{
    internal readonly struct Index(int value, bool fromEnd = false)
    {
        public int GetOffset(int length) => fromEnd ? length - value : value;

        public static implicit operator Index(int value) => new(value);
    }

    internal readonly struct Range(Index start, Index end)
    {
        public Index Start { get; } = start;

        public Index End { get; } = end;

        public static Range StartAt(Index start) => new(start, new Index(0, fromEnd: true));

        public static Range EndAt(Index end) => new(new Index(0), end);

        public (int Offset, int Length) GetOffsetAndLength(int length) => (Start.GetOffset(length), End.GetOffset(length) - Start.GetOffset(length));
    }

    /// <summary>A hash of a few values, for a record's own.</summary>
    internal static class HashCode
    {
        public static int Combine(object? one, object? other) => ((one?.GetHashCode() ?? 0) * 397) ^ (other?.GetHashCode() ?? 0);
    }
}

namespace System.Collections.Generic
{
    /// <summary>Objects told apart by which they are, whatever they say of being equal.</summary>
    internal sealed class ReferenceEqualityComparer : IEqualityComparer<object>
    {
        public static ReferenceEqualityComparer Instance { get; } = new();

        bool IEqualityComparer<object>.Equals(object? one, object? other) => ReferenceEquals(one, other);

        int IEqualityComparer<object>.GetHashCode(object of) => Runtime.CompilerServices.RuntimeHelpers.GetHashCode(of);
    }
}

namespace System.Net.Sockets
{
    /// <summary>A Unix socket's address, which Windows' sockets take and .NET Framework has no name for: its family, then its path and a
    /// NUL.</summary>
    internal sealed class UnixDomainSocketEndPoint(string path) : EndPoint
    {
        public override AddressFamily AddressFamily => AddressFamily.Unix;

        public override SocketAddress Serialize()
        {
            byte[] bytes = Encoding.UTF8.GetBytes(path);
            SocketAddress address = new(AddressFamily.Unix, 2 + 108);
            for (int i = 0; i < bytes.Length; i++)
            {
                address[2 + i] = bytes[i];
            }
            return address;
        }

        public override EndPoint Create(SocketAddress socketAddress) => this;
    }
}

namespace Passenger
{
    internal static class Missing
    {
        extension(OperatingSystem)
        {
            public static bool IsWindows() => true;

            public static bool IsMacOS() => false;

            public static bool IsIOS() => false;

            public static bool IsTvOS() => false;

            public static bool IsAndroid() => false;
        }

        extension(Stopwatch)
        {
            public static TimeSpan GetElapsedTime(long from) => GetElapsedTime(from, Stopwatch.GetTimestamp());

            public static TimeSpan GetElapsedTime(long from, long to) => TimeSpan.FromSeconds((to - from) / (double)Stopwatch.Frequency);
        }

        extension(Environment)
        {
            public static int ProcessId => Process.GetCurrentProcess().Id;
        }

        extension(Math)
        {
            public static double Clamp(double value, double least, double most) => Math.Max(least, Math.Min(most, value));

            public static int Clamp(int value, int least, int most) => Math.Max(least, Math.Min(most, value));
        }

        extension(double)
        {
            public static bool IsFinite(double value) => !double.IsNaN(value) && !double.IsInfinity(value);
        }

        extension(Convert)
        {
            public static string ToHexString(byte[] bytes) => BitConverter.ToString(bytes).Replace("-", string.Empty);
        }

        extension(StringSplitOptions)
        {
            public static StringSplitOptions TrimEntries => (StringSplitOptions)2;
        }

        extension(string)
        {
            public static string Create(IFormatProvider provider, FormattableString text) => text.ToString(provider);

            public static string Join(char apart, IEnumerable<string?> parts) => string.Join(apart.ToString(), parts);
        }

        extension(string text)
        {
            public bool Contains(string part, StringComparison comparison) => text.IndexOf(part, comparison) >= 0;

            public bool Contains(char part, StringComparison comparison = StringComparison.Ordinal) => text.IndexOf(part.ToString(), comparison) >= 0;

            public bool StartsWith(char first) => text.Length > 0 && text[0] == first;

            public bool EndsWith(char last) => text.Length > 0 && text[text.Length - 1] == last;

            public int IndexOf(char part, StringComparison comparison) => text.IndexOf(part.ToString(), comparison);

            public string Replace(string part, string with, StringComparison comparison)
            {
                StringBuilder made = new();
                int from = 0;
                for (int at; (at = text.IndexOf(part, from, comparison)) >= 0; from = at + part.Length)
                {
                    made.Append(text, from, at - from).Append(with);
                }
                return made.Append(text, from, text.Length - from).ToString();
            }

            public string[] Split(char apart, StringSplitOptions options)
            {
                IEnumerable<string> parts = text.Split([apart], StringSplitOptions.None);
                parts = (options & StringSplitOptions.TrimEntries) != 0 ? parts.Select(p => p.Trim()) : parts;
                return [.. (options & StringSplitOptions.RemoveEmptyEntries) != 0 ? parts.Where(p => p.Length > 0) : parts];
            }
        }

        extension<T>(IEnumerable<T> list)
        {
            public IEnumerable<T> Append(T last) => list.Concat([last]);
        }

        extension<T>(Queue<T> queue)
        {
            public bool TryDequeue([NotNullWhen(true)] out T? next)
            {
                next = queue.Count > 0 ? queue.Dequeue() : default;
                return next is not null;
            }
        }

        extension<TKey, TValue>(Dictionary<TKey, TValue> entries)
        {
            public bool Remove(TKey key, [NotNullWhen(true)] out TValue? held) => entries.TryGetValue(key, out held) && entries.Remove(key);
        }

        extension<TKey, TValue>(IReadOnlyDictionary<TKey, TValue> entries)
        {
            public TValue? GetValueOrDefault(TKey key) => entries.TryGetValue(key, out TValue? held) ? held : default;
        }

        extension<TKey, TValue>(KeyValuePair<TKey, TValue> pair)
        {
            public void Deconstruct(out TKey key, out TValue value) => (key, value) = (pair.Key, pair.Value);
        }

        extension<TKey, TValue>(ConditionalWeakTable<TKey, TValue> table) where TKey : class where TValue : class
        {
            public void AddOrUpdate(TKey key, TValue value)
            {
                table.Remove(key);
                table.Add(key, value);
            }
        }

        extension<T>(Stack<T> stack)
        {
            public bool TryPop([NotNullWhen(true)] out T? popped)
            {
                bool any = stack.Count > 0;
                popped = any ? stack.Pop() : default;
                return any;
            }
        }

        extension(Task task)
        {
            public bool IsCompletedSuccessfully => task.Status == TaskStatus.RanToCompletion;
        }

        extension(Thread thread)
        {
            public void UnsafeStart() => thread.Start();
        }

        extension(Stream stream)
        {
            public void Write(byte[] bytes) => stream.Write(bytes, 0, bytes.Length);
        }

        extension(Socket socket)
        {
            public bool Poll(TimeSpan wait, SelectMode mode) => socket.Poll((int)(wait.TotalMilliseconds * 1000), mode);
        }

        extension(Type type)
        {
            public MethodInfo? GetMethod(string name, BindingFlags flags, Type[] parameters) => type.GetMethod(name, flags, null, parameters, null);
        }
    }
}

namespace Passenger.Core
{
    /// <summary>Paths as the rest of Passenger compares them (src/Passenger.Core/PathNames.cs), for Windows alone: a path in full, as the
    /// disk names it.</summary>
    internal static class PathNames
    {
        public static bool Same(string one, string other) => string.Equals(Path.GetFullPath(one), Path.GetFullPath(other), StringComparison.OrdinalIgnoreCase);

        public static string Canonical(string path)
        {
            string full = Path.GetFullPath(path);
            string cased = Path.GetPathRoot(full).ToUpperInvariant();
            foreach (string name in full.Substring(cased.Length).Split([Path.DirectorySeparatorChar], StringSplitOptions.RemoveEmptyEntries))
            {
                cased = Directory.EnumerateFileSystemEntries(cased, name).FirstOrDefault() ?? Path.Combine(cased, name);
            }
            return cased;
        }
    }

    /// <summary>A variable of the process's own environment, which Windows keeps one of for every caller.</summary>
    internal static class OwnEnvironment
    {
        public static void Set(string name, string? value) => Environment.SetEnvironmentVariable(name, value);
    }

    internal static class CommandKey
    {
        public static bool IsCmd => false;
    }

    internal static class TextCuts
    {
        public static string To(string text, int longest, string mark = "…")
        {
            if (text.Length <= longest)
            {
                return text;
            }
            int[] starts = StringInfo.ParseCombiningCharacters(text);
            int room = Math.Max(0, longest - mark.Length);
            return text.Substring(0, starts.LastOrDefault(s => s <= room)) + mark;
        }
    }

    [AttributeUsage(AttributeTargets.All)]
    internal sealed class IdentifierHomeAttribute : Attribute;

    [AttributeUsage(AttributeTargets.All)]
    internal sealed class IdentifierOfAttribute(params Type[] homes) : Attribute
    {
        public Type[] Homes { get; } = homes;
    }

    [AttributeUsage(AttributeTargets.All)]
    internal sealed class VerbatimWordsAttribute(string why) : Attribute
    {
        public string Why { get; } = why;
    }
}
