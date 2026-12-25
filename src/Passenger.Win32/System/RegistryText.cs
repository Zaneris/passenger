using System.Buffers.Binary;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;

namespace Passenger.Win32;

/// <summary>A key and all below it as text a person can read and mend: as Microsoft documents its .reg files ("Using a Registration Entries (.reg) File"), in
/// UTF-8. What is no such text is refused whole, so nothing of it is passed over unsaid.</summary>
internal static class RegistryText
{
    private const string First = "Windows Registry Editor Version 5.00", NumberMark = "dword:", BytesMark = "hex";

    /// <summary>Whether a name can stand in such a text: control characters and halves of a character can't.</summary>
    public static bool Holds(string name)
    {
        for (int i = 0; i < name.Length; i++)
        {
            if (char.IsControl(name[i]) || (char.IsSurrogate(name[i]) && !char.IsSurrogatePair(name, i++)))
            {
                return false;
            }
        }
        return true;
    }

    public static string Written(string path, RegistryNode key)
    {
        StringBuilder text = new(First + "\n");
        Write(text, path, key);
        return text.ToString();
    }

    private static void Write(StringBuilder text, string path, RegistryNode key)
    {
        text.Append(CultureInfo.InvariantCulture, $"\n[{path}]\n");
        foreach (RegistryValue value in key.Values)
        {
            text.Append(value.Name.Length == 0 ? "@" : Quoted(value.Name)).Append('=').Append(Shown(value)).Append('\n');
        }
        foreach (RegistryNode below in key.Below.Values.Where(below => !below.IsPassing))
        {
            Write(text, $@"{path}\{below.Name}", below);
        }
    }

    private static string Quoted(string text) => $"\"{text.Replace(@"\", @"\\", StringComparison.Ordinal).Replace("\"", "\\\"", StringComparison.Ordinal)}\"";

    private static string Shown(RegistryValue value)
    {
        if (value.Kind == RegistryValue.Number && value.Bytes.Length == sizeof(uint))
        {
            return NumberMark + BinaryPrimitives.ReadUInt32LittleEndian(value.Bytes).ToString("x8", CultureInfo.InvariantCulture);
        }
        if (value.Kind == RegistryValue.Text && value.Bytes.Length % sizeof(char) == 0 && new string(MemoryMarshal.Cast<byte, char>(value.Bytes)) is [.. string words, '\0'] && Holds(words))
        {
            return Quoted(words);
        }
        string kind = value.Kind == RegistryValue.Binary ? string.Empty : string.Create(CultureInfo.InvariantCulture, $"({value.Kind:x})");
        return $"{BytesMark}{kind}:{string.Join(',', value.Bytes.Select(each => each.ToString("x2", CultureInfo.InvariantCulture)))}";
    }

    /// <summary>The key such a text is of, whose path ends in its name; every other in it is below that one.</summary>
    /// <exception cref="FormatException">It is no such text; the message names the line.</exception>
    public static RegistryNode Read(string text, string above)
    {
        using StringReader lines = new(text);
        int number = 1;
        if (lines.ReadLine()?.TrimStart('\uFEFF').TrimEnd() != First)
        {
            throw Wrong();
        }
        (RegistryNode? top, RegistryNode? key) = (null, null);
        while (lines.ReadLine() is { } line)
        {
            number++;
            line = line.Trim();
            while (line.EndsWith(@",\", StringComparison.Ordinal) && lines.ReadLine() is { } more)
            {
                number++;
                line = line[..^1] + more.Trim();
            }
            if (line.Length == 0 || line[0] == ';')
            {
                continue;
            }
            if (line is ['[', .. string path, ']'])
            {
                key = KeyAt(path);
            }
            else
            {
                (key ?? throw Wrong()).Put(ValueOf(line));
            }
        }
        return top ?? throw Wrong();

        FormatException Wrong() => new(string.Create(CultureInfo.InvariantCulture, $"line {number} is none of a registry file's"));

        RegistryNode KeyAt(string path)
        {
            if (!path.StartsWith(above, StringComparison.OrdinalIgnoreCase))
            {
                throw Wrong();
            }
            string[] names = path[above.Length..].Split('\\');
            top ??= new RegistryNode(names[0]);
            if (names.Any(name => name.Length == 0) || !string.Equals(names[0], top.Name, StringComparison.OrdinalIgnoreCase))
            {
                throw Wrong();
            }
            RegistryNode at = top;
            foreach (string name in names.Skip(1))
            {
                if (!at.Below.TryGetValue(name, out RegistryNode? next))
                {
                    at.Below[name] = next = new RegistryNode(name);
                }
                at = next;
            }
            return at;
        }

        RegistryValue ValueOf(string line)
        {
            int at = 1;
            string name = line[0] == '@' ? string.Empty : Unquoted(line, ref at);
            if (at >= line.Length || line[at] != '=')
            {
                throw Wrong();
            }
            string value = line[(at + 1)..];
            if (value.StartsWith('"'))
            {
                int ends = 1;
                string words = Unquoted(value, ref ends);
                return ends == value.Length ? RegistryValue.Of(name, words) : throw Wrong();
            }
            if (value.StartsWith(NumberMark, StringComparison.OrdinalIgnoreCase))
            {
                return uint.TryParse(value.AsSpan(NumberMark.Length), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out uint held) ? RegistryValue.Of(name, (int)held) : throw Wrong();
            }
            int bytes = value.IndexOf(':', StringComparison.Ordinal), kind = RegistryValue.Binary;
            if (bytes < 0 || !value.StartsWith(BytesMark, StringComparison.OrdinalIgnoreCase)
                || (value[BytesMark.Length..bytes] is not "" and var told && (told is not ['(', .. string which, ')'] || !int.TryParse(which, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out kind))))
            {
                throw Wrong();
            }
            string[] pairs = value[(bytes + 1)..].Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            byte[] read = new byte[pairs.Length];
            for (int i = 0; i < pairs.Length; i++)
            {
                if (!byte.TryParse(pairs[i], NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out read[i]))
                {
                    throw Wrong();
                }
            }
            return new RegistryValue(name, kind, read);
        }

        // A text in quotes that begins right before the place, which goes on behind it.
        string Unquoted(string line, ref int at)
        {
            StringBuilder words = new();
            for (; line[0] == '"' && at < line.Length; at++)
            {
                if (line[at] == '"')
                {
                    at++;
                    return words.ToString();
                }
                if (line[at] == '\\' && ++at == line.Length)
                {
                    break;
                }
                words.Append(line[at]);
            }
            throw Wrong();
        }
    }
}
