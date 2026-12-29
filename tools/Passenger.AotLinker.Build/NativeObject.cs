using System.Buffers.Binary;
using System.Text;

namespace Passenger.AotLinker.Build;

/// <summary>A compiled C or C++ file as Windows' compilers write it (COFF, documented in Microsoft's PE format), read for what
/// LLVM's linker leaves to whoever starts it.</summary>
internal sealed class NativeObject
{
    private const int HeaderLength = 20, SectionLength = 40, SymbolLength = 18;

    /// <summary>The bit of @feat.00 by which a compiler says it lists where handlers go on (/guard:ehcont).</summary>
    private const uint ListsHandlers = 0x4000;

    /// <summary>The bit by which it says that calls through a pointer are checked, and lists what may be called so (/guard:cf).</summary>
    private const uint ChecksCalls = 0x800;

    private const ushort X64 = 0x8664, Arm64 = 0xAA64;

    private readonly byte[] bytes;
    private readonly int sections, symbols, count, headersEnd, names;

    private NativeObject(byte[] bytes)
    {
        this.bytes = bytes;
        sections = Short(2);
        symbols = Int(8);
        count = Int(12);
        headersEnd = HeaderLength + Short(16) + (SectionLength * sections);
        names = symbols + (SymbolLength * count);
    }

    /// <summary>One symbol: its name, where it stands in the table, its value, its section (0 for one it asks others for) and its class.</summary>
    private readonly record struct Symbol(int Index, string Name, uint Value, short Section, byte Class);

    /// <summary>The object in a file's bytes; null for what is none of the plain kind for a processor .NET compiles for here.</summary>
    public static NativeObject? Read(byte[] bytes)
    {
        if (bytes.Length < HeaderLength || BinaryPrimitives.ReadUInt16LittleEndian(bytes) is not (X64 or Arm64))
        {
            return null;
        }
        NativeObject read = new(bytes);
        return read.symbols > 0 && read.names + 4 <= bytes.Length && read.headersEnd <= bytes.Length ? read : null;
    }

    private bool IsX64 => Short(0) == X64;

    /// <summary>The names it asks others for.</summary>
    public IEnumerable<string> Asked => Symbols().Where(s => s is { Section: 0, Class: 2, Value: 0 }).Select(s => s.Name);

    /// <summary>Whether it was compiled to be checked by control flow guard.</summary>
    public bool IsGuarded => Symbols().FirstOrDefault(s => s.Name == "@feat.00") is { Name: not null } mark && (mark.Value & ChecksCalls) != 0;

    /// <summary>The names it gives others: its own, those it has another name stand in for, and those its options to the linker do so for.</summary>
    public IEnumerable<string> Given => Symbols().Where(s => s is { Section: not 0, Class: 2 } or { Section: 0, Class: 2, Value: not 0 } or { Class: 105 }).Select(s => s.Name)
        .Concat(Options().Where(o => o.StartsWith("/alternatename:", StringComparison.OrdinalIgnoreCase)).Select(o => o["/alternatename:".Length..o.IndexOf('=', StringComparison.Ordinal)]));

    /// <summary>What it has the linker do: the words of its .drectve sections.</summary>
    private IEnumerable<string> Options()
    {
        for (int s = 0; s < sections; s++)
        {
            int header = headersEnd - (SectionLength * (sections - s));
            if (bytes.AsSpan(header, 8).SequenceEqual(".drectve"u8))
            {
                foreach (string word in Encoding.UTF8.GetString(bytes, Int(header + 20), Int(header + 16)).Split(' ', StringSplitOptions.RemoveEmptyEntries))
                {
                    yield return word;
                }
            }
        }
    }

    /// <summary>The object once more, listing where its handlers go on; null where nothing is missing. Microsoft's linker takes them from the
    /// scope tables of an object made without /guard:ehcont, LLVM's leaves them out of the program's table, by which Windows ends the
    /// program at the first exception such code catches.</summary>
    public byte[]? WithHandlersListed()
    {
        Symbol[] all = [.. Symbols()];
        if (!IsX64 || all.FirstOrDefault(s => s.Name == "@feat.00") is not { Name: not null } mark || (mark.Value & ListsHandlers) != 0)
        {
            return null;
        }
        HashSet<int> handlers = [.. all.Where(s => s.Name is "__C_specific_handler" or "__GSHandlerCheck_SEH").Select(s => s.Index)];
        (short Section, uint At)[] targets = [.. handlers.Count == 0 ? [] : Targets(handlers, all.ToDictionary(s => s.Index))];
        return targets.Length == 0 ? null : Listing(targets, mark.Index);
    }

    /// <summary>Where each scope with a handler of its own goes on: a handler's data are a count and, for each scope, its begin, its end, its
    /// filter and that place, zero for a __finally.</summary>
    private IEnumerable<(short Section, uint At)> Targets(HashSet<int> handlers, Dictionary<int, Symbol> all)
    {
        for (int s = 0; s < sections; s++)
        {
            int header = headersEnd - (SectionLength * (sections - s));
            if (!Encoding.ASCII.GetString(bytes, header, 6).Equals(".xdata", StringComparison.Ordinal))
            {
                continue;
            }
            int raw = Int(header + 20), relocations = Int(header + 24);
            Dictionary<int, int> at = [];
            for (int r = 0; r < Short(header + 32); r++)
            {
                at[Int(relocations + (10 * r))] = Int(relocations + (10 * r) + 4);
            }
            foreach (int place in at.Where(r => handlers.Contains(r.Value)).Select(r => r.Key))
            {
                for (int i = 0; i < Int(raw + place + 4); i++)
                {
                    int target = place + 8 + (16 * i) + 12;
                    if (at.TryGetValue(target, out int symbol))
                    {
                        yield return (all[symbol].Section, all[symbol].Value + (uint)Int(raw + target));
                    }
                }
            }
        }
    }

    /// <summary>The same file with a section and its header more, the list, and a symbol for each place in it: all after the headers moves by the
    /// new one's length.</summary>
    private byte[] Listing((short Section, uint At)[] targets, int mark)
    {
        byte[] head = bytes[..headersEnd], table = bytes[symbols..names], strings = bytes[names..];
        for (int s = 0; s < sections; s++)
        {
            foreach (int field in (int[])[20, 24, 28])
            {
                int at = headersEnd - (SectionLength * (sections - s)) + field;
                if (Int(at) != 0)
                {
                    BinaryPrimitives.WriteInt32LittleEndian(head.AsSpan(at), Int(at) + SectionLength);
                }
            }
        }
        int list = symbols + SectionLength, length = 4 * targets.Length, stringsLength = Int(names);
        BinaryPrimitives.WriteUInt16LittleEndian(head.AsSpan(2), (ushort)(sections + 1));
        BinaryPrimitives.WriteInt32LittleEndian(head.AsSpan(8), list + length);
        BinaryPrimitives.WriteInt32LittleEndian(head.AsSpan(12), count + targets.Length);
        BinaryPrimitives.WriteUInt32LittleEndian(table.AsSpan((SymbolLength * mark) + 8), BinaryPrimitives.ReadUInt32LittleEndian(table.AsSpan((SymbolLength * mark) + 8)) | ListsHandlers);
        byte[] name = ".gehcont$y\0"u8.ToArray();
        BinaryPrimitives.WriteInt32LittleEndian(strings, stringsLength + name.Length);

        byte[] header = new byte[SectionLength];
        // A name longer than eight letters stands with the strings, by its place there.
        Encoding.ASCII.GetBytes($"/{stringsLength}").CopyTo(header, 0);
        BinaryPrimitives.WriteInt32LittleEndian(header.AsSpan(16), length);
        BinaryPrimitives.WriteInt32LittleEndian(header.AsSpan(20), list);
        // Read only, initialized data, in fours.
        BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(36), 0x40300040);

        using MemoryStream written = new();
        written.Write(head);
        written.Write(header);
        written.Write(bytes.AsSpan(headersEnd, symbols - headersEnd));
        Span<byte> number = stackalloc byte[4];
        for (int i = 0; i < targets.Length; i++)
        {
            BinaryPrimitives.WriteInt32LittleEndian(number, count + i);
            written.Write(number);
        }
        written.Write(table);
        for (int i = 0; i < targets.Length; i++)
        {
            byte[] symbol = new byte[SymbolLength];
            Encoding.ASCII.GetBytes($"$ehc{i:x}").CopyTo(symbol, 0);
            BinaryPrimitives.WriteUInt32LittleEndian(symbol.AsSpan(8), targets[i].At);
            BinaryPrimitives.WriteInt16LittleEndian(symbol.AsSpan(12), targets[i].Section);
            // A label.
            symbol[16] = 6;
            written.Write(symbol);
        }
        written.Write(strings.AsSpan(0, stringsLength));
        written.Write(name);
        return written.ToArray();
    }

    private IEnumerable<Symbol> Symbols()
    {
        for (int i = 0; i < count; i += 1 + bytes[symbols + (SymbolLength * i) + 17])
        {
            int at = symbols + (SymbolLength * i);
            yield return new Symbol(i, NameAt(at), (uint)Int(at + 8), (short)Short(at + 12), bytes[at + 16]);
        }
    }

    private string NameAt(int at)
    {
        int from = Int(at) == 0 ? names + Int(at + 4) : at, end = Int(at) == 0 ? bytes.Length : at + 8;
        int length = Array.IndexOf(bytes, (byte)0, from, end - from) is >= 0 and int zero ? zero - from : end - from;
        return Encoding.UTF8.GetString(bytes, from, length);
    }

    private int Int(int at) => BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(at));

    private ushort Short(int at) => BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(at));
}
