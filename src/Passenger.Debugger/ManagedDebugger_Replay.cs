using System.Buffers.Binary;
using System.Collections.Immutable;
using System.Reflection.Metadata;
using Passenger.Core;
using Passenger.Debugger.ExpressionEvaluator.Cil;
using Passenger.Debugger.Interop;
using Passenger.Debugger.Models.Response;
using Passenger.Debugger.Recorder;

namespace Passenger.Debugger;

/// <summary>What a recorded call did, line by line: its method's IL followed from its arguments, each value its code read taken from
/// what the recorder kept of it (<see cref="KeptReads"/>), in turn, the rest worked out. A read is taken only by the instruction
/// that made it, and nothing is guessed: where a branch can't be told, an exception came or the recorder left a loop's turns
/// out, the lines are a gap until the next read says where the code was, and a value not surely that moment's isn't known.</summary>
public partial class ManagedDebugger
{
    /// <summary>A line a call came to: its point's offset, how many of the changes of its values came before it, why what ran before it
    /// isn't known (none where it is), and how many collections had begun and the newest record of a call written as the read before it was.</summary>
    private readonly record struct ReplayedLine(int Offset, int Changes, LineGap Gap, uint Collections, ulong After)
    {
        /// <summary>How many calls of the module's own methods it made.</summary>
        public int Calls { get; init; }
    }

    /// <summary>A value put in a local (its number), an argument (minus one less its place) or a state machine's own field (its token).</summary>
    private readonly record struct ReplayedChange(int Slot, Held Value);

    /// <summary>A call's lines in the order it came to them, the values they saw, why what followed them isn't known up to its
    /// end (none where it is), and how many of its
    /// reads no line of its took, which only an error leaves.</summary>
    private sealed record Replayed(IReadOnlyList<ReplayedLine> Lines, IReadOnlyList<ReplayedChange> Changes, LineGap Gap, int Left)
    {
        /// <summary>The state machine the code is of, by its fields; null for any other method.</summary>
        public ObjectLayout? Machine { get; init; }

        /// <summary>The state its state machine's run began in, and ended in; null where not known, or for any other method.</summary>
        public int? Began { get; init; }

        /// <inheritdoc cref="Began"/>
        public int? Ended { get; init; }

        /// <summary>Its values as the line at <paramref name="index"/> began, by their slots.</summary>
        public Dictionary<int, Held> At(int index)
        {
            Dictionary<int, Held> values = [];
            foreach (ReplayedChange change in Changes.Take(Lines[index].Changes))
            {
                values[change.Slot] = change.Value;
            }
            return values;
        }
    }

    /// <summary>An object as the recorder copied it: where it lay until the next collection, and its first bytes, its type's table
    /// first; none for one known by its place alone.</summary>
    private sealed class ObjectCopy(ulong address, byte[] bytes, uint collections)
    {
        public ulong Address { get; } = address;
        public uint Collections { get; } = collections;
        /// <summary>Emptied once code that may set what never changes after (an init setter) ran on it.</summary>
        public byte[] Bytes { get; set; } = bytes;
        public bool Cut => Bytes.Length >= RecordedObjectBytes;
    }

    /// <summary>The bytes the recorder copies of an object read (reads.rs).</summary>
    private const int RecordedObjectBytes = 128;

    /// <summary>A struct's value, or a state machine's own fields: its bytes, and which of them are known.</summary>
    private sealed class Block(ObjectLayout layout, byte[] bytes, bool[] known, uint collections)
    {
        public ObjectLayout Layout { get; } = layout;
        public byte[] Bytes { get; private set; } = bytes;
        public bool[] Known { get; private set; } = known;
        public uint Collections { get; private set; } = collections;
        /// <summary>The objects its references name, by where they lie in it: more than an address says.</summary>
        private readonly Dictionary<int, Held> objects = [];

        public bool Whole(int size) => size <= Known.Length && !Known.AsSpan(0, size).Contains(false);

        public Block Copy()
        {
            Block copy = new(Layout, [.. Bytes], [.. Known], Collections);
            foreach ((int at, Held held) in objects)
            {
                copy.objects[at] = held;
            }
            return copy;
        }

        public Held? ObjectAt(int at) => objects.TryGetValue(at, out Held held) ? held : null;

        /// <summary>Puts bytes, or none known, in <paramref name="size"/> bytes at <paramref name="at"/>.</summary>
        public void Put(int at, int size, byte[]? value, uint collections, Held? held = null)
        {
            if (at + size > Bytes.Length)
            {
                byte[] more = new byte[at + size];
                Bytes.CopyTo(more, 0);
                bool[] known = new bool[at + size];
                Known.CopyTo(known, 0);
                (Bytes, Known) = (more, known);
            }
            for (int i = 0; i < size; i++)
            {
                Known[at + i] = value is not null && i < value.Length;
                Bytes[at + i] = Known[at + i] ? value![i] : (byte)0;
                objects.Remove(at + i);
            }
            Collections = Math.Max(Collections, collections);
            if (held is { } known2)
            {
                objects[at] = known2;
            }
        }

        public void PutKnown(int at, ReadOnlySpan<bool> known) => known.CopyTo(Known.AsSpan(at));
    }

    /// <summary>The object the compiler keeps what a method's lambdas take of it in, its fields the method's own variables: each known
    /// while it is this code's alone, or no other sets the field.</summary>
    private sealed class Closure(ObjectLayout layout, ulong address, uint collections)
    {
        public ObjectLayout Layout { get; } = layout;
        public ulong Address { get; } = address;
        public uint Collections { get; } = collections;
        /// <summary>Whether a lambda, or anything else, was given it.</summary>
        public bool Given { get; set; }
        public Dictionary<int, Held> Fields { get; } = [];
        /// <summary>Each field's slot among the changes of the call's values.</summary>
        public Dictionary<int, int> Slots { get; } = [];
    }

    /// <summary>What an address on the stack points to: a local, an argument or a state machine's own field, by its slot, whole or a
    /// part of it, and the instruction that took it, which what is written there unseen is said to be of.</summary>
    private sealed record Target(int Slot, int Taken, bool Part);

    /// <summary>Where compiled code keeps a local or an argument in its frame: at an offset from a register.</summary>
    private readonly record struct FrameHome(CorDebugRegister Register, int Offset);

    /// <summary>Where a method's compiled code keeps its locals (by their numbers) and arguments (minus one less their places); none
    /// for generic code, compiled apart for its types, which of it a call ran not told.</summary>
    private Dictionary<int, FrameHome> FrameHomesOf(ModuleInfo module, int token)
    {
        Dictionary<int, (FrameHome Home, uint Length)> homes = [];
        try
        {
            if (module.MetadataReader.IsGeneric(token) || module.Module.GetFunctionFromToken(token) is not { } function
                || function.TryGetNativeCode(out ICorDebugCode? compiled) is not Cor.S_OK || compiled is not ICorDebugCode4 code)
            {
                return [];
            }
            foreach (ICorDebugVariableHome home in code.EnumerateVariableHomes())
            {
                int? slot = home.TryGetSlotIndex(out uint local) is Cor.S_OK ? (int)local : home.TryGetArgumentIndex(out uint argument) is Cor.S_OK ? -1 - (int)argument : null;
                if (slot is not int of || home.TryGetLocationType(out VariableLocationType kind) is not Cor.S_OK || kind is not VariableLocationType.VLT_REGISTER_RELATIVE
                    || home.TryGetRegister(out CorDebugRegister register) is not Cor.S_OK || home.TryGetOffset(out int offset) is not Cor.S_OK
                    || home.TryGetLiveRange(out uint start, out uint end) is not Cor.S_OK)
                {
                    continue;
                }
                // An argument's first home may be where its caller put it.
                if (!homes.TryGetValue(of, out (FrameHome Home, uint Length) known) || end - start > known.Length)
                {
                    homes[of] = (new FrameHome(register, offset), end - start);
                }
            }
        }
        catch (Exception error) when (Failures.OfRuntime(error))
        {
            _logger?.Invoke($"No frame's homes read: {error.Message}");
        }
        return homes.ToDictionary(each => each.Key, each => each.Value.Home);
    }

    private sealed class ReplayRun
    {
        /// <summary>The most instructions followed: a second or so of the debugger's time.</summary>
        private const int MostSteps = 4_000_000;
        /// <summary>The most followed since the last read taken, past which a loop is taken to turn for ever.</summary>
        private const int MostUnread = 400_000;
        /// <summary>The most changes of values kept, the oldest lines let go past them.</summary>
        private const int MostChanges = 400_000;

        private readonly ManagedDebugger debugger;
        private readonly ModuleInfo module;
        private readonly ModuleMetadataReader reader;
        private readonly int token;
        private readonly IReadOnlyList<KeptRead> reads;
        private readonly IReadOnlyList<CilInstruction> code;
        private readonly Dictionary<int, int> index = [];
        private readonly ImmutableArray<ExceptionRegion> regions;
        private readonly Dictionary<int, ModuleMetadataReader.Point> points = [];
        private readonly IReadOnlyList<ModuleMetadataReader.Point> ordered;
        private readonly IReadOnlyList<RecordedType> localTypes;
        private readonly IReadOnlyList<RecordedType> argumentTypes;
        private readonly Held[] locals;
        private readonly Held[] arguments;
        /// <summary>The fields of the state machine whose MoveNext this is; null in any other method.</summary>
        private Block? own;
        private readonly bool constructs;
        private readonly bool ofStruct;
        private readonly bool unwound;
        /// <summary>Whether an iterator's finally just ran, after which all its variables are said.</summary>
        private bool said;
        /// <summary>The next slot of a closure's field, past every other.</summary>
        private int closureSlot = 1 << 30;
        /// <summary>The fields of closures by those slots.</summary>
        private readonly Dictionary<int, (Closure Of, RecordedField Field)> captured = [];
        /// <summary>The slots written through an address something may hold on to: never known.</summary>
        private readonly HashSet<int> aliased = [];
        /// <summary>What the code sets, or gives by address: locals, arguments and a state machine's own fields.</summary>
        private readonly int[] changing;
        /// <summary>The newest copy of each object read, by where it lay between two collections.</summary>
        private readonly Dictionary<(ulong Address, uint Collections), ObjectCopy> copies = [];
        private IReadOnlyDictionary<int, FrameHome>? homes;
        private readonly List<Held> stack = [];
        private readonly Stack<int> leaving = [];
        private readonly List<ReplayedLine> lines = [];
        private readonly List<ReplayedChange> changes = [];
        private int next;
        /// <summary>The locals this code was followed to store: another of a state machine's runs may have left the rest, which an optimized
        /// build keeps where its frame's end lets them go, so what the frame holds of them isn't theirs.</summary>
        private readonly bool[] stored;
        /// <summary>How many calls were followed since the last read taken.</summary>
        private int unread;
        /// <summary>The read the code was last found again by.</summary>
        private int foundAt = -1;
        private uint collections;
        private ulong after;
        private LineGap gap;

        /// <summary>How many lines there were as the last read was taken, those let go since left out: what follows them goes where the way was another.</summary>
        private int linesThen;

        /// <summary>A call of the method whose code is <paramref name="token"/>'s, from its recorded values (a state machine's run's
        /// its object) and what it read; <paramref name="unwound"/> where an exception ended it, <paramref name="changed"/> where the person changed
        /// something since, all it holds then as good as not known.</summary>
        public ReplayRun(ManagedDebugger debugger, ModuleInfo module, int token, IReadOnlyList<RecordedType> types, IReadOnlyList<RingValue> values, uint collections, CallReads kept, bool resumed, bool unwound, bool changed = false)
        {
            this.debugger = debugger;
            this.module = module;
            this.token = token;
            this.unwound = unwound;
            this.collections = collections;
            reader = module.MetadataReader;
            reads = kept.Reads;
            byte[] il = reader.MethodIL(token, null) ?? [];
            code = CilInstructionDecoder.Decode(il);
            for (int i = 0; i < code.Count; i++)
            {
                index[code[i].Offset] = i;
            }
            regions = reader.Regions(token, null) ?? [];
            ordered = reader.Points(token, null) ?? [];
            foreach (ModuleMetadataReader.Point point in ordered.Where(point => !point.IsHidden))
            {
                points[point.Offset] = point;
            }
            localTypes = RecordedTypes.Locals(reader, token);
            locals = new Held[localTypes.Count];
            stored = new bool[locals.Length];
            argumentTypes = types;
            arguments = new Held[types.Count];
            constructs = reader.IsConstructor(token);
            ofStruct = !resumed && values is [{ Kind: RecorderLayout.ValueKind.ThisValue }, ..];
            for (int i = 0; i < arguments.Length && !resumed; i++)
            {
                arguments[i] = i < values.Count ? Given(values[i], types[i]) : Held.Unknown;
            }
            for (int i = 0; i < locals.Length; i++)
            {
                locals[i] = Zero(localTypes[i]);
            }
            if (resumed && values is [{ Bytes: { Length: >= 8 } bytes }] && debugger.RecordedLayoutOf(bytes) is { } layout)
            {
                own = new Block(layout, bytes, Enumerable.Repeat(true, bytes.Length).ToArray(), collections);
                // The state machine's this is a box of a struct's fields in an optimized build.
                arguments = [new Held(AheadKind.LocalAddress, More: own)];
            }
            gap = changed ? LineGap.Untold : kept.Cut ? LineGap.LetGo : LineGap.None;
            if (changed)
            {
                own?.Put(0, own.Bytes.Length, null, collections);
                Array.Fill(arguments, Held.Unknown, 0, own is null ? arguments.Length : 0);
                Array.Fill(locals, Held.Unknown);
            }
            changing = [.. code.Select(int? (each, at) => each.Code switch
            {
                // Taken to read a field of the struct there alone.
                ILOpCode.Ldloca or ILOpCode.Ldloca_s or ILOpCode.Ldarga or ILOpCode.Ldarga_s or ILOpCode.Ldflda when at + 1 < code.Count && code[at + 1].Code == ILOpCode.Ldfld => null,
                >= ILOpCode.Stloc_0 and <= ILOpCode.Stloc_3 => (int)each.Code - (int)ILOpCode.Stloc_0,
                ILOpCode.Stloc or ILOpCode.Stloc_s or ILOpCode.Ldloca or ILOpCode.Ldloca_s => each.Index,
                ILOpCode.Starg or ILOpCode.Starg_s or ILOpCode.Ldarga or ILOpCode.Ldarga_s => -1 - each.Index,
                ILOpCode.Stfld or ILOpCode.Ldflda when OwnField(each.Token) is { } field => (int)field.Token,
                _ => null,
            }).OfType<int>().Distinct().Where(slot => slot >= 0 ? slot >= OwnToken || slot < locals.Length : own is null && -1 - slot < arguments.Length)];
        }

        /// <summary>A recorded argument as the code finds it.</summary>
        private Held Given(RingValue value, RecordedType type)
        {
            switch (value.Kind)
            {
                case RecorderLayout.ValueKind.Object:
                    // What a constructor's this holds is about to be set.
                    return value.Address is 0 or null ? new Held(AheadKind.Null)
                        : new Held(AheadKind.Reference, Address: value.Address.Value, More: constructs ? new ObjectCopy(value.Address.Value, [], collections) : Copied(new ObjectCopy(value.Address.Value, value.Bytes, collections)));
                case RecorderLayout.ValueKind.ThisValue:
                    return constructs || (value.Flags & RecorderLayout.ValueFlags.Unread) != 0 ? Held.Unknown : OfBytes(type with { Element = CorElementType.VALUETYPE }, value.Bytes, collections);
                case RecorderLayout.ValueKind.Bytes:
                    return OfBytes(type, value.Bytes, collections);
                default:
                    return Held.Unknown;
            }
        }

        /// <summary>A call of code that is one line, of which nothing else is recorded: that line, with what the call was given.</summary>
        public Replayed Alone()
        {
            for (int i = 0; i < arguments.Length; i++)
            {
                changes.Add(new ReplayedChange(-1 - i, arguments[i]));
            }
            if (points.Count > 0)
            {
                Began(points.Keys.Min());
            }
            return new Replayed(lines, changes, LineGap.None, 0);
        }

        public Replayed Read(Func<CilInstruction, IReadOnlyList<Held>, bool>? standsHere = null)
        {
            int at = 0;
            int taken = 0, sinceTaken = 0;
            // The turn, by the reads taken, each instruction was last followed at: one followed whose read still waits was another time.
            int[] passed = new int[code.Count];
            Array.Fill(passed, -1);
            bool lost = gap != LineGap.None;
            bool ended = false;
            int? began = State();
            // What the call began with is what its first line sees.
            for (int i = 0; i < arguments.Length && own is null; i++)
            {
                changes.Add(new ReplayedChange(-1 - i, arguments[i]));
            }
            for (int i = 0; i < locals.Length && gap == LineGap.None; i++)
            {
                changes.Add(new ReplayedChange(i, own is null ? locals[i] : Held.Unknown));
            }
            foreach (RecordedField field in own?.Layout.Fields ?? [])
            {
                changes.Add(new ReplayedChange((int)field.Token, ReadIn(own!, field)));
            }
            for (int steps = 0; steps < MostSteps; steps++)
            {
                if (lost)
                {
                    if (next == reads.Count && standsHere is not null)
                    {
                        break;
                    }
                    if (Found() is not int found)
                    {
                        break;
                    }
                    (at, lost, taken, linesThen, sinceTaken, unread) = (found, false, next, lines.Count, steps, 0);
                }
                CilInstruction instruction = code[at];
                int before = next;
                if (Back(instruction.Offset, passed[at] == taken && unread == 0))
                {
                    lost = true;
                    continue;
                }
                if (points.ContainsKey(instruction.Offset))
                {
                    Began(instruction.Offset);
                }
                if (standsHere is not null && next == reads.Count && standsHere(instruction, locals))
                {
                    ended = true;
                    break;
                }
                passed[at] = taken;
                int? goes = Comes(instruction) ? Step(instruction, at) : null;
                if (next != before)
                {
                    (taken, linesThen, sinceTaken, unread) = (next, lines.Count, steps, 0);
                }
                if (goes == -1)
                {
                    ended = next == reads.Count;
                    if (ended && standsHere is null)
                    {
                        break;
                    }
                    // It is still open, or read more than it was followed to: the way since its last read was another.
                    lines.RemoveRange(linesThen, lines.Count - linesThen);
                    if (ended)
                    {
                        ended = false;
                        break;
                    }
                    goes = null;
                }
                if (goes is int to && steps - sinceTaken < MostUnread && index.TryGetValue(to, out at))
                {
                    continue;
                }
                if (goes is not null || next < reads.Count && index.TryGetValue(reads[next].Offset, out int waits) && passed[waits] == taken && reads[next].Kind != RecorderLayout.ReadKind.Back)
                {
                    lines.RemoveRange(linesThen, lines.Count - linesThen);
                }
                lost = true;
            }
            if (!ended && standsHere is not null)
            {
                // Where it stands was never come to: what follows its last read isn't known.
                lines.RemoveRange(linesThen, lines.Count - linesThen);
            }
            return new Replayed(lines, changes, ended ? gap : gap == LineGap.None ? LineGap.Untold : gap, reads.Count - next) { Machine = own?.Layout, Began = began, Ended = State() };
        }

        /// <summary>Takes what was handed over of an address a call was given whose taking wasn't followed: the call just made is its.</summary>
        private void Addressed()
        {
            while (next < reads.Count && reads[next] is { Kind: not RecorderLayout.ReadKind.Back } read && read.Offset < SaidOf && index.TryGetValue(read.Offset, out int at))
            {
                CilInstruction took = code[at];
                switch (took.Code)
                {
                    case ILOpCode.Ldloca or ILOpCode.Ldloca_s:
                        Written(read, took.Index);
                        break;
                    case ILOpCode.Ldarga or ILOpCode.Ldarga_s:
                        Written(read, -1 - took.Index);
                        break;
                    case ILOpCode.Ldflda:
                        if (OwnField(took.Token) is { } field)
                        {
                            Written(read, (int)field.Token);
                        }
                        break;
                    default:
                        return;
                }
                next++;
                (collections, after) = (read.Collections, read.After);
            }
        }

        /// <summary>Whether the instruction surely ran on: an exception that came next came from the first that can throw.</summary>
        private bool Comes(CilInstruction instruction)
        {
            // One the call ended by comes after all it read.
            if (next < reads.Count ? !reads[next].Thrown : !unwound)
            {
                return true;
            }
            return instruction.OpCode.FlowControl is System.Reflection.Emit.FlowControl.Branch or System.Reflection.Emit.FlowControl.Cond_Branch
                || instruction.Code is ILOpCode.Nop or ILOpCode.Dup or ILOpCode.Pop or ILOpCode.Endfinally or ILOpCode.Ldnull or ILOpCode.Ldstr or ILOpCode.Neg or ILOpCode.Not
                    or (>= ILOpCode.Ldarg_0 and <= ILOpCode.Stloc_s) or (>= ILOpCode.Ldc_i4_m1 and <= ILOpCode.Ldc_r8)
                    or ILOpCode.Ldarg or ILOpCode.Ldarga or ILOpCode.Starg or ILOpCode.Ldloc or ILOpCode.Ldloca or ILOpCode.Stloc
                    or ILOpCode.Add or ILOpCode.Sub or ILOpCode.Mul or ILOpCode.And or ILOpCode.Or or ILOpCode.Xor or ILOpCode.Shl or ILOpCode.Shr or ILOpCode.Shr_un
                    or ILOpCode.Ceq or ILOpCode.Cgt or ILOpCode.Cgt_un or ILOpCode.Clt or ILOpCode.Clt_un or ILOpCode.Initobj or ILOpCode.Constrained
                    or ILOpCode.Conv_i1 or ILOpCode.Conv_i2 or ILOpCode.Conv_i4 or ILOpCode.Conv_i8 or ILOpCode.Conv_u1 or ILOpCode.Conv_u2 or ILOpCode.Conv_u4 or ILOpCode.Conv_u8
                    or ILOpCode.Conv_r4 or ILOpCode.Conv_r8 or ILOpCode.Conv_i or ILOpCode.Conv_u or ILOpCode.Conv_r_un;
        }

        private void Began(int offset)
        {
            lines.Add(new ReplayedLine(offset, changes.Count, gap, collections, after));
            gap = LineGap.None;
            if (changes.Count > MostChanges)
            {
                LetGo();
            }
        }

        /// <summary>Lets the older half of the lines go, what they left their values at kept as the first change of those after.</summary>
        private void LetGo()
        {
            int from = lines.Count / 2;
            int gone = lines[from].Changes;
            Dictionary<int, Held> values = [];
            foreach (ReplayedChange change in changes.Take(gone))
            {
                values[change.Slot] = change.Value;
            }
            changes.RemoveRange(0, gone);
            changes.InsertRange(0, values.Select(value => new ReplayedChange(value.Key, value.Value)));
            lines.RemoveRange(0, from);
            linesThen = Math.Max(0, linesThen - from);
            for (int i = 0; i < lines.Count; i++)
            {
                lines[i] = lines[i] with { Changes = lines[i].Changes - gone + values.Count };
            }
            lines[0] = lines[0] with { Gap = LineGap.LetGo };
        }

        /// <summary>The next read that says where the code was, past what can't be followed: its instruction, the values not known but
        /// those said there; null where none is left.</summary>
        private int? Found()
        {
            stack.Clear();
            leaving.Clear();
            gap = gap == LineGap.None ? LineGap.Untold : gap;
            for (; next < reads.Count; next++)
            {
                KeptRead read = reads[next];
                (collections, after) = (read.Collections, read.After);
                if (read.Thrown || !index.TryGetValue(read.Offset, out int at) || next == foundAt)
                {
                    continue;
                }
                foundAt = next;
                CilInstruction instruction = code[at];
                bool back = read.Kind == RecorderLayout.ReadKind.Back;
                // Said of where an address was taken, a read says a value and no place; a filter's come before its frame's own.
                if (!back && instruction.Code is ILOpCode.Ldloca or ILOpCode.Ldloca_s or ILOpCode.Ldflda
                    || regions.Any(region => region.Kind == ExceptionRegionKind.Filter && read.Offset >= region.FilterOffset && read.Offset < region.HandlerOffset))
                {
                    continue;
                }
                for (int i = 0; i < locals.Length; i++)
                {
                    Set(i, Held.Unknown, found: true);
                }
                foreach (int argument in changing.Where(slot => slot < 0))
                {
                    Set(argument, Held.Unknown);
                }
                ForgetOwn();
                if (back)
                {
                    // At a loop's head it had run in the copy that hands nothing over; in a handler an exception brought it there.
                    gap = regions.Any(region => region.HandlerOffset == read.Offset) ? gap : LineGap.TooOften;
                    List<(int Slot, Held Value)> came = SaidAt(next, false, out int past);
                    foreach ((int slot, Held value) in came)
                    {
                        Set(slot, value, found: true);
                    }
                    next = past;
                }
                // The line it is in the middle of, but for the one just told, which it may be in still.
                if (!points.ContainsKey(instruction.Offset) && ordered.LastOrDefault(point => point.Offset <= instruction.Offset) is { IsHidden: false, Document: not null } around
                    && !(lines.Count > 0 && lines[^1].Offset == around.Offset))
                {
                    Began(around.Offset);
                }
                return at;
            }
            return null;
        }

        /// <summary>What the code may set, as the mark at <paramref name="mark"/> says it: its locals and arguments by where its frame
        /// kept them, a state machine's own fields by its copy (each of them where <paramref name="all"/>), unknown where neither says it;
        /// <paramref name="past"/> is the read after them.</summary>
        private List<(int Slot, Held Value)> SaidAt(int mark, bool all, out int past)
        {
            KeptRead back = reads[mark];
            past = mark + 1;
            byte[] frame = BytesOf(back);
            int by = (int)(back.Words[0] >> 8);
            FrameHome? anchor = back.Words[1] > 1 && HomeOf((by & SaidArgument) != 0 ? -1 - (by & ~SaidArgument) : by) is { } held ? held : null;
            Block? machine = null;
            Dictionary<int, ulong> places = [];
            Dictionary<int, Held> closures = [];
            for (; past < reads.Count && reads[past] is { Offset: >= PlaceOf, Thrown: false } place; past++)
            {
                int variable = place.Offset - PlaceOf;
                if (place.Kind == RecorderLayout.ReadKind.Reference)
                {
                    closures[variable] = Of(place, TypeOf(variable));
                    continue;
                }
                places[(variable & SaidArgument) != 0 ? -1 - (variable & ~SaidArgument) : variable] = place.Words[0] & ((1UL << 48) - 1);
            }
            if (past < reads.Count && reads[past] is { Offset: SaidOf, Thrown: false } copied)
            {
                past++;
                machine = own is null || copied.Words.Length < 2 ? null : new Block(own.Layout, BytesOf(copied)[8..], Enumerable.Repeat(true, (copied.Words.Length - 1) * 8).ToArray(), copied.Collections);
            }
            IEnumerable<int> slots = all && own is not null ? changing.Where(slot => slot < OwnToken).Concat(own.Layout.Fields.Select(field => (int)field.Token)) : changing;
            return [.. slots.Select(slot => (slot, slot >= OwnToken ? machine is null ? Held.Unknown : ReadIn(machine, OwnField(slot)) : InFrame(slot)))];

            Held InFrame(int slot)
            {
                if (closures.TryGetValue(slot, out Held closure))
                {
                    return closure;
                }
                ulong lies;
                if (places.TryGetValue(slot, out ulong its))
                {
                    lies = its;
                }
                else if (anchor is not null && HomeOf(slot) is { } home && home.Register == anchor.Value.Register)
                {
                    lies = unchecked(back.Words[1] + (ulong)(long)(home.Offset - anchor.Value.Offset));
                }
                else
                {
                    return Held.Unknown;
                }
                long at = unchecked((long)(lies - back.Words[2])) + 3 * 8;
                if (at < 3 * 8 || at >= frame.Length)
                {
                    return Held.Unknown;
                }
                return Of(TypeOf(slot), frame[(int)at..], back.Collections);
            }
        }

        /// <summary>Where the frame of the method's compiled code keeps a slot; null where that isn't known.</summary>
        private FrameHome? HomeOf(int slot) => (homes ??= debugger.FrameHomesOf(module, token)).TryGetValue(slot, out FrameHome home) ? home : null;

        /// <summary>The mark of a state machine said whole, past every offset of an instruction's (finds.rs, MACHINE), with
        /// a variable's number that of its address (PLACE), and of an argument among those numbers (il.rs, ARGUMENT).</summary>
        private const int SaidOf = 1 << 29;
        private const int PlaceOf = 1 << 29 | 1 << 16;
        private const int SaidArgument = 0x8000;

        /// <summary>The state machine's fields its code sets, not known past what wasn't followed.</summary>
        private void ForgetOwn(bool all = false)
        {
            if (own is null)
            {
                return;
            }
            foreach (int token in all ? [.. own.Layout.Fields.Select(field => (int)field.Token)] : changing.Where(slot => slot >= OwnToken).ToArray())
            {
                SetOwn(token, Held.Unknown);
            }
        }

        // ---- values

        /// <summary>The next read, where the instruction at <paramref name="offset"/> made it.</summary>
        private KeptRead? Take(int offset)
        {
            if (next >= reads.Count || reads[next] is not { Kind: not RecorderLayout.ReadKind.Back } read || read.Offset != offset)
            {
                return null;
            }
            next++;
            (collections, after) = (read.Collections, read.After);
            return read;
        }

        /// <summary>A read's value, of the type declared where it was read.</summary>
        private Held Of(KeptRead read, RecordedType type)
        {
            byte[] bytes = BytesOf(read);
            return read.Kind switch
            {
                RecorderLayout.ReadKind.Reference when bytes.Length == 0 => new Held(AheadKind.Null),
                RecorderLayout.ReadKind.Reference => new Held(AheadKind.Reference, Address: read.Words[0], More: Copied(new ObjectCopy(read.Words[0], bytes[8..], read.Collections))),
                _ => Of(type, bytes, read.Collections),
            };
        }

        /// <summary>A value of a declared type from its bytes; an object by its copy where one was read of it since the last collection.</summary>
        private Held Of(RecordedType type, byte[] bytes, uint at) =>
            OfBytes(type, bytes, at) is { Kind: AheadKind.Reference, More: ObjectCopy { Bytes.Length: 0 } place } held
                ? held with { More = copies.GetValueOrDefault((place.Address, at)) ?? place } : OfBytes(type, bytes, at);

        private ObjectCopy Copied(ObjectCopy copy) => copies[(copy.Address, copy.Collections)] = copy;

        /// <summary>A value of a declared type from its bytes, as the stack holds it.</summary>
        private Held OfBytes(RecordedType type, byte[] bytes, uint at)
        {
            if (type.Element == CorElementType.VALUETYPE)
            {
                return debugger.DeclaredLayout(module, type) is { } layout ? OfLayout(layout, bytes, at) : Held.Unknown;
            }
            return OfKind(type.Element is CorElementType.PTR or CorElementType.FNPTR ? CorElementType.I : type.Element, bytes, at);
        }

        private Held OfLayout(ObjectLayout layout, byte[] bytes, uint at)
        {
            if (layout.Enum is not null || PrimitiveTypes.OfKeyword(layout.Name) is { IsPrimitiveValue: true } && layout.Fields.Count == 1 && layout.Name != "decimal")
            {
                return layout.Fields is [{ } only] ? OfKind(only.Kind == CorElementType.PTR ? CorElementType.I : only.Kind, bytes, at) : Held.Unknown;
            }
            int size = debugger.SizeOf(layout);
            if (size <= 0)
            {
                return Held.Unknown;
            }
            byte[] held = new byte[size];
            bool[] known = new bool[size];
            int copied = Math.Min(size, bytes.Length);
            bytes.AsSpan(0, copied).CopyTo(held);
            known.AsSpan(0, copied).Fill(true);
            return new Held(AheadKind.Struct, More: new Block(layout, held, known, at));
        }

        private static Held OfKind(CorElementType kind, byte[] bytes, uint at)
        {
            if (IsReference(kind))
            {
                return bytes.Length < 8 ? Held.Unknown : BinaryPrimitives.ReadUInt64LittleEndian(bytes) is var address and not 0
                    ? new Held(AheadKind.Reference, Address: address, More: new ObjectCopy(address, [], at)) : new Held(AheadKind.Null);
            }
            if (PrimitiveSize(kind) is not int size || size > bytes.Length)
            {
                return Held.Unknown;
            }
            return kind switch
            {
                CorElementType.BOOLEAN or CorElementType.U1 => new Held(AheadKind.Integer, bytes[0]),
                CorElementType.I1 => new Held(AheadKind.Integer, (sbyte)bytes[0]),
                CorElementType.CHAR or CorElementType.U2 => new Held(AheadKind.Integer, BinaryPrimitives.ReadUInt16LittleEndian(bytes)),
                CorElementType.I2 => new Held(AheadKind.Integer, BinaryPrimitives.ReadInt16LittleEndian(bytes)),
                CorElementType.I4 or CorElementType.U4 => new Held(AheadKind.Integer, BinaryPrimitives.ReadInt32LittleEndian(bytes)),
                CorElementType.R4 => new Held(AheadKind.Single, Real: BinaryPrimitives.ReadSingleLittleEndian(bytes)),
                CorElementType.R8 => new Held(AheadKind.Real, Real: BinaryPrimitives.ReadDoubleLittleEndian(bytes)),
                _ => new Held(AheadKind.Long, BinaryPrimitives.ReadInt64LittleEndian(bytes)),
            };
        }

        private Held Zero(RecordedType type) => OfBytes(type, new byte[Math.Max(8, type.Element == CorElementType.VALUETYPE ? 4096 : 0)], collections);

        /// <summary>A value as a place of the type keeps it, a small number's higher bits gone; not known where it isn't its kind's.</summary>
        private Held Kept(Held value, RecordedType type)
        {
            CorElementType kind = type.Element;
            if (kind == CorElementType.VALUETYPE && value.Kind is AheadKind.Integer or AheadKind.Long)
            {
                kind = debugger.DeclaredLayout(module, type)?.Fields is [{ } only] ? only.Kind : CorElementType.END;
            }
            return KeptAs(value, kind);
        }

        private static Held KeptAs(Held value, CorElementType kind) => value.Kind switch
        {
            AheadKind.Integer or AheadKind.Long => kind switch
            {
                CorElementType.BOOLEAN or CorElementType.U1 => new Held(AheadKind.Integer, unchecked((byte)value.Integer)),
                CorElementType.I1 => new Held(AheadKind.Integer, unchecked((sbyte)value.Integer)),
                CorElementType.CHAR or CorElementType.U2 => new Held(AheadKind.Integer, unchecked((ushort)value.Integer)),
                CorElementType.I2 => new Held(AheadKind.Integer, unchecked((short)value.Integer)),
                CorElementType.I4 or CorElementType.U4 => new Held(AheadKind.Integer, unchecked((int)value.Integer)),
                CorElementType.I8 or CorElementType.U8 or CorElementType.I or CorElementType.U or CorElementType.PTR or CorElementType.FNPTR => new Held(AheadKind.Long, value.Integer),
                _ => Held.Unknown,
            },
            AheadKind.Real or AheadKind.Single => kind switch
            {
                CorElementType.R4 => new Held(AheadKind.Single, Real: (float)value.Real),
                CorElementType.R8 => new Held(AheadKind.Real, Real: value.Real),
                _ => Held.Unknown,
            },
            AheadKind.Struct => new Held(AheadKind.Struct, More: ((Block)value.More!).Copy()),
            AheadKind.LocalAddress => Held.Unknown,
            _ => value,
        };

        private RecordedType TypeOf(int slot) => slot switch
        {
            >= 0 when slot < localTypes.Count => localTypes[slot],
            < 0 when -1 - slot < argumentTypes.Count => argumentTypes[-1 - slot],
            _ => RecordedType.None,
        };

        private Held Get(int slot) => captured.TryGetValue(slot, out (Closure Of, RecordedField Field) its) ? its.Of.Fields.GetValueOrDefault((int)its.Field.Token) : slot >= OwnToken ? ReadIn(own!, OwnField(slot)) : aliased.Contains(slot) ? Held.Unknown : slot >= 0 ? locals[slot] : arguments[-1 - slot];

        /// <summary>Whether the instruction asks whether a lambda the compiler keeps in a static field was made (finds.rs, cached).</summary>
        private bool IsCached(int at) => at > 1 && (code[at - 2].Code, code[at - 1].Code) is (ILOpCode.Ldsfld, ILOpCode.Dup)
            && reader.FieldName(code[at - 2].Token) is ['<', ..] name && name.Contains("__", StringComparison.Ordinal);

        private static readonly HashSet<string> KeepsThis = [.. RecorderLayout.Keeps.Split(' ')];

        /// <summary>The least slot that is a field's token.</summary>
        private const int OwnToken = 0x0400_0000;

        private void Set(int slot, Held value, bool found = false)
        {
            if (captured.TryGetValue(slot, out (Closure Of, RecordedField Field) its))
            {
                SetIn(its.Of, (int)its.Field.Token, its.Of.Given && !reader.SetsAlone(token, (int)its.Field.Token) ? Held.Unknown : KeptIn(value, its.Field));
                return;
            }
            if (slot >= OwnToken)
            {
                SetOwn(slot, value);
                return;
            }
            // A state machine's or a struct's this is no local.
            if (slot >= 0 ? slot >= locals.Length : -1 - slot >= arguments.Length || own is not null)
            {
                return;
            }
            value = aliased.Contains(slot) ? Held.Unknown : Kept(value, TypeOf(slot));
            if (value.More is ObjectCopy && slot >= 0 && reader.IsClosure(TypeOf(slot).Type))
            {
                value = ClosureOf(value);
            }
            (slot >= 0 ? ref locals[slot] : ref arguments[-1 - slot]) = value;
            if (slot >= 0 && !found)
            {
                stored[slot] = true;
            }
            changes.Add(new ReplayedChange(slot, own is null || slot < 0 || stored[slot] ? value : Held.Unknown));
        }

        private RecordedField? OwnField(int token) => own is { } block ? FieldOf(block.Layout, token) : null;

        private int? State() => own is { } machine && FieldNamed(machine.Layout, ModuleMetadataReader.StateFields) is { } state && ReadIn(machine, state) is { Kind: AheadKind.Integer } held ? (int)held.Integer : null;

        private RecordedField? FieldOf(ObjectLayout layout, int token) =>
            reader.FieldName(token) is { } name ? layout.Fields.LastOrDefault(field => (field.Declared ?? field.Name) == name && (token >> 24 != 0x04 || field.Token == (uint)token)) : null;

        private void SetOwn(int token, Held value)
        {
            if (own is { } block && OwnField(token) is { } field)
            {
                value = aliased.Contains(token) ? Held.Unknown : value;
                WriteIn(block, field, value);
                changes.Add(new ReplayedChange((int)field.Token, ReadIn(block, field)));
            }
        }

        private Held ReadIn(Block block, RecordedField? field)
        {
            if (field is null)
            {
                return Held.Unknown;
            }
            int at = (int)field.Offset;
            if (block.ObjectAt(at) is { } held)
            {
                return held;
            }
            if (debugger.SizeOf(field) is not int size || at + size > block.Known.Length)
            {
                return Held.Unknown;
            }
            if (field.Kind == CorElementType.VALUETYPE && debugger.LayoutOf(field.Type.token1) is { } layout)
            {
                Held part = OfLayout(layout, block.Bytes[at..(at + size)], block.Collections);
                if (part.More is Block inner)
                {
                    inner.PutKnown(0, block.Known.AsSpan(at, size));
                    return part;
                }
                return block.Known.AsSpan(at, size).Contains(false) ? Held.Unknown : part;
            }
            return block.Known.AsSpan(at, size).Contains(false) ? Held.Unknown : OfKind(field.Kind == CorElementType.PTR ? CorElementType.I : field.Kind, block.Bytes[at..(at + size)], block.Collections);
        }

        private void WriteIn(Block block, RecordedField field, Held value)
        {
            int at = (int)field.Offset;
            if (debugger.SizeOf(field) is not int size)
            {
                return;
            }
            if (value.More is Block inner)
            {
                block.Put(at, size, inner.Bytes.Length >= size ? inner.Bytes[..size] : inner.Bytes, inner.Collections);
                block.PutKnown(at, inner.Known.AsSpan(0, Math.Min(size, inner.Known.Length)));
                return;
            }
            byte[]? bytes = value.Kind switch
            {
                AheadKind.Integer or AheadKind.Long => BitConverter.GetBytes(value.Integer),
                AheadKind.Real or AheadKind.Single when size == 4 => BitConverter.GetBytes((float)value.Real),
                AheadKind.Real or AheadKind.Single => BitConverter.GetBytes(value.Real),
                AheadKind.Null => new byte[8],
                AheadKind.Reference when value.More is ObjectCopy copy => BitConverter.GetBytes(copy.Address),
                _ => null,
            };
            block.Put(at, size, bytes?.Length > size ? bytes[..size] : bytes, collections, value.Kind is AheadKind.Reference or AheadKind.Text ? value : null);
        }

        // ---- the walk

        private Held Pop()
        {
            if (stack.Count == 0)
            {
                // What lay there as the code was found again isn't known.
                return Held.Unknown;
            }
            Held top = stack[^1];
            stack.RemoveAt(stack.Count - 1);
            return top;
        }

        /// <summary>Takes a value off the stack where the path follows no address: what it points to may be written unseen from then on.</summary>
        private Held Use()
        {
            Held value = Pop();
            if (value.More is Target place)
            {
                Alias(place.Slot);
            }
            GivenAway(value);
            return value;
        }

        /// <summary>An object of a lambda's gone where the path follows it no more: what other code sets of it isn't known from then on.</summary>
        private void GivenAway(Held value)
        {
            if (value.More is not Closure { Given: false } closure)
            {
                return;
            }
            closure.Given = true;
            foreach (RecordedField field in closure.Layout.Fields)
            {
                if (!reader.SetsAlone(token, (int)field.Token))
                {
                    SetIn(closure, (int)field.Token, Held.Unknown);
                }
            }
        }

        private int SlotOf(Closure closure, int field)
        {
            if (!closure.Slots.TryGetValue(field, out int slot))
            {
                closure.Slots[field] = slot = closureSlot++;
                captured[slot] = (closure, closure.Layout.Fields.First(each => each.Token == (uint)field));
            }
            return slot;
        }

        private void SetIn(Closure closure, int field, Held value)
        {
            int slot = SlotOf(closure, field);
            value = aliased.Contains(slot) ? Held.Unknown : value;
            closure.Fields[field] = value;
            changes.Add(new ReplayedChange(slot, value));
        }

        /// <summary>A lambda's object as it was copied, its fields its own from there.</summary>
        private Held ClosureOf(Held copied)
        {
            if (copied.More is not ObjectCopy { Bytes.Length: >= 8 } copy || debugger.RecordedLayoutOf(copy.Bytes) is not { } layout)
            {
                return copied;
            }
            Closure closure = new(layout, copy.Address, copy.Collections);
            Block held = new(layout, copy.Bytes, Enumerable.Repeat(true, copy.Bytes.Length).ToArray(), copy.Collections);
            foreach (RecordedField field in layout.Fields)
            {
                SetIn(closure, (int)field.Token, ReadIn(held, field));
            }
            // One found again may be a lambda's already; one just made is none's yet.
            Held value = new(AheadKind.Reference, Address: copy.Address, More: closure);
            if (Array.Exists(copy.Bytes[8..], each => each != 0))
            {
                GivenAway(value);
            }
            return value;
        }

        private void Alias(int slot)
        {
            aliased.Add(slot);
            Set(slot, Held.Unknown);
        }

        private void Push(Held value) => stack.Add(value.Kind == AheadKind.Struct ? new Held(AheadKind.Struct, More: ((Block)value.More!).Copy()) : value);

        /// <summary>What an instruction gives where it was handed over, else <paramref name="known"/>.</summary>
        private void PushRead(int offset, RecordedType type, Held known = default) => Push(Take(offset) is { } read ? Of(read, type) : known);

        /// <summary>Follows one instruction: the offset it goes on at, -1 where the method returns, null where that isn't known.</summary>
        private int? Step(CilInstruction instruction, int at)
        {
            int offset = instruction.Offset;
            int onward = at + 1 < code.Count ? code[at + 1].Offset : -2;
            switch (instruction.Code)
            {
                case ILOpCode.Nop or ILOpCode.Constrained or ILOpCode.Readonly or ILOpCode.Volatile or ILOpCode.Tail or ILOpCode.Unaligned:
                    return onward;
                case ILOpCode.Ldarg_0 or ILOpCode.Ldarg_1 or ILOpCode.Ldarg_2 or ILOpCode.Ldarg_3:
                    return Argument((int)instruction.Code - (int)ILOpCode.Ldarg_0);
                case ILOpCode.Ldarg_s or ILOpCode.Ldarg:
                    return Argument(instruction.Index);
                case ILOpCode.Ldarga_s or ILOpCode.Ldarga:
                    stack.Add(new Held(AheadKind.LocalAddress, More: new Target(-1 - instruction.Index, offset, false)));
                    return onward;
                case ILOpCode.Starg_s or ILOpCode.Starg:
                    return Stored(-1 - instruction.Index);
                case ILOpCode.Ldloc_0 or ILOpCode.Ldloc_1 or ILOpCode.Ldloc_2 or ILOpCode.Ldloc_3:
                    Push(Get((int)instruction.Code - (int)ILOpCode.Ldloc_0));
                    return onward;
                case ILOpCode.Ldloc_s or ILOpCode.Ldloc:
                    Push(Get(instruction.Index));
                    return onward;
                case ILOpCode.Ldloca_s or ILOpCode.Ldloca:
                    stack.Add(new Held(AheadKind.LocalAddress, More: new Target(instruction.Index, offset, false)));
                    return onward;
                case ILOpCode.Stloc_0 or ILOpCode.Stloc_1 or ILOpCode.Stloc_2 or ILOpCode.Stloc_3:
                    return Stored((int)instruction.Code - (int)ILOpCode.Stloc_0);
                case ILOpCode.Stloc_s or ILOpCode.Stloc:
                    return Stored(instruction.Index);
                case ILOpCode.Ldnull:
                    stack.Add(new Held(AheadKind.Null));
                    return onward;
                case >= ILOpCode.Ldc_i4_m1 and <= ILOpCode.Ldc_i4_8 or ILOpCode.Ldc_i4_s or ILOpCode.Ldc_i4:
                    stack.Add(new Held(AheadKind.Integer, instruction.Int32Constant!.Value));
                    return onward;
                case ILOpCode.Ldc_i8:
                    stack.Add(new Held(AheadKind.Long, (long)instruction.Operand!));
                    return onward;
                case ILOpCode.Ldc_r4:
                    stack.Add(new Held(AheadKind.Single, Real: (float)instruction.Operand!));
                    return onward;
                case ILOpCode.Ldc_r8:
                    stack.Add(new Held(AheadKind.Real, Real: (double)instruction.Operand!));
                    return onward;
                case ILOpCode.Ldstr:
                    stack.Add(new Held(AheadKind.Text, Text: reader.UserString(instruction.Token)));
                    return onward;
                case ILOpCode.Dup:
                {
                    Held top = Pop();
                    Push(top);
                    Push(top);
                    return onward;
                }
                case ILOpCode.Pop:
                    // A handler's exception it takes no notice of.
                    Take(offset);
                    Pop();
                    return onward;
                case ILOpCode.Br_s or ILOpCode.Br:
                    return instruction.Target;
                case ILOpCode.Leave_s or ILOpCode.Leave:
                    return Leave(offset, instruction.Target);
                case ILOpCode.Endfinally:
                    stack.Clear();
                    return leaving.TryPop(out int left) ? left : null;
                case ILOpCode.Brtrue_s or ILOpCode.Brtrue or ILOpCode.Brfalse_s or ILOpCode.Brfalse:
                {
                    // Past the making of a lambda the compiler keeps once made, a part of the line either way.
                    bool? truth = Seen(AheadRun.Truth(Use())) ?? (IsCached(at) ? true : null);
                    return truth is bool holds ? holds == instruction.Code is ILOpCode.Brtrue_s or ILOpCode.Brtrue ? instruction.Target : onward : null;
                }
                case ILOpCode.Beq_s or ILOpCode.Beq or ILOpCode.Bne_un_s or ILOpCode.Bne_un or ILOpCode.Bge_s or ILOpCode.Bge or ILOpCode.Bge_un_s or ILOpCode.Bge_un
                    or ILOpCode.Bgt_s or ILOpCode.Bgt or ILOpCode.Bgt_un_s or ILOpCode.Bgt_un or ILOpCode.Ble_s or ILOpCode.Ble or ILOpCode.Ble_un_s or ILOpCode.Ble_un
                    or ILOpCode.Blt_s or ILOpCode.Blt or ILOpCode.Blt_un_s or ILOpCode.Blt_un:
                {
                    Held right = Use();
                    Held left2 = Use();
                    return Branch(Compared(instruction.Code, left2, right));
                }
                case ILOpCode.Switch:
                {
                    int[] targets = (int[])instruction.Operand!;
                    Held chosen = Take(offset) is { } read ? new Held(AheadKind.Integer, unchecked((int)read.Words[0])) : Use();
                    return chosen.Kind != AheadKind.Integer ? null : chosen.Integer >= 0 && chosen.Integer < targets.Length ? targets[chosen.Integer] : onward;
                }
                case ILOpCode.Ceq or ILOpCode.Cgt or ILOpCode.Cgt_un or ILOpCode.Clt or ILOpCode.Clt_un:
                {
                    Held right = Use();
                    Held left2 = Use();
                    ILOpCode asked = instruction.Code switch
                    {
                        ILOpCode.Ceq => ILOpCode.Beq,
                        ILOpCode.Cgt => ILOpCode.Bgt,
                        ILOpCode.Cgt_un => ILOpCode.Bgt_un,
                        ILOpCode.Clt => ILOpCode.Blt,
                        _ => ILOpCode.Blt_un,
                    };
                    // An object more than null, which is how C# asks whether one is there.
                    bool? holds = instruction.Code == ILOpCode.Cgt_un && right.Kind == AheadKind.Null ? AheadRun.Truth(left2) : Compared(asked, left2, right);
                    PushRead(offset, Whole32, holds is bool known ? Held.Of(known) : default);
                    return onward;
                }
                case ILOpCode.Add or ILOpCode.Sub or ILOpCode.Mul or ILOpCode.And or ILOpCode.Or or ILOpCode.Xor or ILOpCode.Shl or ILOpCode.Shr or ILOpCode.Shr_un
                    or ILOpCode.Div or ILOpCode.Div_un or ILOpCode.Rem or ILOpCode.Rem_un
                    or ILOpCode.Add_ovf or ILOpCode.Add_ovf_un or ILOpCode.Sub_ovf or ILOpCode.Sub_ovf_un or ILOpCode.Mul_ovf or ILOpCode.Mul_ovf_un:
                {
                    Held right = Use();
                    Held left2 = Use();
                    Held result = AheadRun.Arithmetic(instruction.Code, left2, right);
                    stack.Add(result);
                    // Dividing by zero or overflowing throws.
                    return result.Known || !IsNumber(left2) || !IsNumber(right) ? onward : null;
                }
                case ILOpCode.Neg or ILOpCode.Not:
                    stack.Add(AheadRun.Turned(instruction.Code, Use()));
                    return onward;
                case >= ILOpCode.Conv_i1 and <= ILOpCode.Conv_u8 or ILOpCode.Conv_r_un or ILOpCode.Conv_u2 or ILOpCode.Conv_u1 or ILOpCode.Conv_i or ILOpCode.Conv_u:
                {
                    Held value = Use();
                    Held converted = AheadRun.Converted(instruction.Code, value);
                    if (instruction.Code == ILOpCode.Conv_r_un && value.Kind == AheadKind.Long && at + 1 < code.Count && code[at + 1].Code == ILOpCode.Conv_r4
                        && (float)(ulong)value.Integer != (float)(double)(ulong)value.Integer)
                    {
                        // One conversion or two, as the runtime's compiler has it, differ in the last digit.
                        converted = Held.Unknown;
                    }
                    PushRead(offset, instruction.Code is ILOpCode.Conv_i8 or ILOpCode.Conv_u8 or ILOpCode.Conv_i or ILOpCode.Conv_u ? Whole64 : Whole32, converted);
                    return onward;
                }
                case >= ILOpCode.Conv_ovf_i1_un and <= ILOpCode.Conv_ovf_u_un or >= ILOpCode.Conv_ovf_i1 and <= ILOpCode.Conv_ovf_u8 or ILOpCode.Conv_ovf_i or ILOpCode.Conv_ovf_u:
                {
                    Held value = Use();
                    bool wide = instruction.Code is ILOpCode.Conv_ovf_i8 or ILOpCode.Conv_ovf_u8 or ILOpCode.Conv_ovf_i or ILOpCode.Conv_ovf_u or ILOpCode.Conv_ovf_i8_un or ILOpCode.Conv_ovf_u8_un
                        or ILOpCode.Conv_ovf_i_un or ILOpCode.Conv_ovf_u_un;
                    PushRead(offset, wide ? Whole64 : Whole32, Checked(instruction.Code, value) ?? default);
                    return onward;
                }
                case ILOpCode.Ldfld:
                {
                    Held owner = Pop();
                    return Fields(owner, instruction.Token);
                }
                case ILOpCode.Ldflda:
                {
                    Held owner = Pop();
                    stack.Add(owner.More switch
                    {
                        Block block when block == own => new Held(AheadKind.LocalAddress, More: new Target((int)(OwnField(instruction.Token)?.Token ?? 0), offset, false)),
                        Closure closure when closure.Layout.Fields.Any(each => each.Token == (uint)instruction.Token) =>
                            new Held(AheadKind.LocalAddress, More: new Target(SlotOf(closure, instruction.Token), offset, false)),
                        Target place => new Held(AheadKind.LocalAddress, More: place with { Part = true }),
                        _ => Held.Unknown,
                    });
                    return onward;
                }
                case ILOpCode.Stfld:
                {
                    Held value = Use();
                    Held owner = Pop();
                    // Found again in the middle of a line, the code may set its own field with nothing known on the stack.
                    if (owner.More is Block block && block == own || !owner.Known && next < reads.Count && reads[next].Offset == offset && OwnField(instruction.Token) is not null)
                    {
                        SetOwn(instruction.Token, value);
                        Written(offset, (int)(OwnField(instruction.Token)?.Token ?? 0));
                    }
                    else if (owner.More is Closure closure)
                    {
                        if (closure.Layout.Fields.FirstOrDefault(each => each.Token == (uint)instruction.Token) is { } its)
                        {
                            Held set = Take(offset) is { } read ? OfField(its, read) : KeptIn(value, its);
                            SetIn(closure, instruction.Token, closure.Given && !reader.SetsAlone(token, instruction.Token) ? Held.Unknown : set);
                        }
                    }
                    else if (owner.More is Target place)
                    {
                        Write(place, instruction.Token, value);
                        Written(place.Taken, place.Slot);
                    }
                    return onward;
                }
                case ILOpCode.Ldsfld:
                    PushRead(offset, RecordedTypes.FieldType(reader, instruction.Token));
                    return onward;
                case ILOpCode.Stsfld:
                    Use();
                    return onward;
                case ILOpCode.Ldsflda:
                    stack.Add(Held.Unknown);
                    return onward;
                case ILOpCode.Ldlen:
                {
                    Held array = Pop();
                    stack.Add(array.More is ObjectCopy { Bytes: { Length: >= 12 } bytes } ? new Held(AheadKind.Long, BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(8))) : Held.Unknown);
                    return onward;
                }
                case ILOpCode.Ldelem_i1 or ILOpCode.Ldelem_u1 or ILOpCode.Ldelem_i2 or ILOpCode.Ldelem_u2 or ILOpCode.Ldelem_i4 or ILOpCode.Ldelem_u4:
                    return Element(Whole32);
                case ILOpCode.Ldelem_i8 or ILOpCode.Ldelem_i:
                    return Element(Whole64);
                case ILOpCode.Ldelem_ref or ILOpCode.Ldelem_r4 or ILOpCode.Ldelem_r8:
                    return Element(RecordedType.None);
                case ILOpCode.Ldelem:
                    return Element(RecordedTypes.TypeOf(reader, instruction.Token));
                case ILOpCode.Ldelema:
                    Use();
                    Use();
                    stack.Add(Held.Unknown);
                    return onward;
                case ILOpCode.Stelem or ILOpCode.Stelem_i or ILOpCode.Stelem_i1 or ILOpCode.Stelem_i2 or ILOpCode.Stelem_i4 or ILOpCode.Stelem_i8 or ILOpCode.Stelem_r4 or ILOpCode.Stelem_r8
                    or ILOpCode.Stelem_ref or ILOpCode.Initblk or ILOpCode.Cpblk:
                    Use();
                    Use();
                    Use();
                    return onward;
                case ILOpCode.Ldind_i1 or ILOpCode.Ldind_u1 or ILOpCode.Ldind_i2 or ILOpCode.Ldind_u2 or ILOpCode.Ldind_i4 or ILOpCode.Ldind_u4:
                    Pop();
                    PushRead(offset, Whole32);
                    return onward;
                case ILOpCode.Ldind_i8 or ILOpCode.Ldind_i:
                    Pop();
                    PushRead(offset, Whole64);
                    return onward;
                case ILOpCode.Ldind_ref or ILOpCode.Ldind_r4 or ILOpCode.Ldind_r8:
                    Pop();
                    PushRead(offset, RecordedType.None);
                    return onward;
                case ILOpCode.Ldobj:
                {
                    Held from = Pop();
                    PushRead(offset, RecordedTypes.TypeOf(reader, instruction.Token), from.More is Target { Part: false } place ? Get(place.Slot) : default);
                    return onward;
                }
                case ILOpCode.Stind_i or ILOpCode.Stind_i1 or ILOpCode.Stind_i2 or ILOpCode.Stind_i4 or ILOpCode.Stind_i8 or ILOpCode.Stind_r4 or ILOpCode.Stind_r8 or ILOpCode.Stind_ref
                    or ILOpCode.Stobj:
                {
                    Held value = Use();
                    if (Pop().More is Target place)
                    {
                        Set(place.Slot, place.Part ? Held.Unknown : value);
                        Written(place.Taken, place.Slot);
                    }
                    return onward;
                }
                case ILOpCode.Cpobj:
                    Use();
                    Use();
                    return onward;
                case ILOpCode.Initobj:
                    if (Pop().More is Target cleared)
                    {
                        Set(cleared.Slot, cleared.Part ? Held.Unknown : cleared.Slot >= OwnToken && (captured.TryGetValue(cleared.Slot, out (Closure Of, RecordedField Field) its) ? its.Field : OwnField(cleared.Slot)) is { } field ? ZeroField(field) : Zero(TypeOf(cleared.Slot)));
                        Written(cleared.Taken, cleared.Slot);
                    }
                    return onward;
                case ILOpCode.Call or ILOpCode.Callvirt or ILOpCode.Newobj:
                    return Call(instruction) ? onward : null;
                case ILOpCode.Isinst:
                    Use();
                    PushRead(offset, RecordedType.None);
                    return onward;
                case ILOpCode.Castclass:
                    return onward;
                case ILOpCode.Box:
                {
                    // An object that is there, but for a nullable's of none.
                    Held boxed = Use();
                    stack.Add(boxed.Kind is AheadKind.Unknown || boxed.More is Block { Layout: var layout } && NullableOf(layout) is not null ? Held.Unknown : new Held(AheadKind.Reference));
                    return onward;
                }
                case ILOpCode.Newarr:
                    Use();
                    stack.Add(new Held(AheadKind.Reference));
                    return onward;
                case ILOpCode.Unbox_any or ILOpCode.Unbox or ILOpCode.Localloc or ILOpCode.Ldvirtftn or ILOpCode.Mkrefany or ILOpCode.Refanyval or ILOpCode.Refanytype:
                    Use();
                    stack.Add(Held.Unknown);
                    return onward;
                case ILOpCode.Ldftn or ILOpCode.Ldtoken or ILOpCode.Sizeof or ILOpCode.Arglist:
                    stack.Add(Held.Unknown);
                    return onward;
                case ILOpCode.Ret:
                    return -1;
                default:
                    // A throw, a filter's end, a call through a pointer: where it goes only the next read says.
                    return null;
            }

            int Argument(int number)
            {
                Push(number >= arguments.Length ? Held.Unknown : own is not null ? arguments[number]
                    : ofStruct && number == 0 ? new Held(AheadKind.LocalAddress, More: new Target(-1, offset, false)) : Get(-1 - number));
                return onward;
            }

            int Stored(int slot)
            {
                Held value = stack.Count > 0 && stack[^1].More is Closure ? Pop() : Use();
                Set(slot, Take(offset) is { } read ? Of(read, TypeOf(slot)) : value);
                return onward;
            }

            int Element(RecordedType type)
            {
                Use();
                Use();
                PushRead(offset, type);
                return onward;
            }

            int Fields(Held owner, int token)
            {
                Held known = owner.More switch
                {
                    Block block when block == own => ReadIn(own, OwnField(token)),
                    Closure closure => closure.Fields.GetValueOrDefault(token),
                    Block block when reader.IsFixed(token) => ReadIn(block, FieldOf(block.Layout, token)),
                    ObjectCopy { Bytes.Length: > 8 } copy when reader.IsFixed(token) && debugger.RecordedLayoutOf(copy.Bytes) is { } layout =>
                        ReadIn(new Block(layout, copy.Bytes, Enumerable.Repeat(true, copy.Bytes.Length).ToArray(), copy.Collections), FieldOf(layout, token)),
                    Target { Part: false } place when reader.IsFixed(token) && Get(place.Slot).More is Block block => ReadIn(block, FieldOf(block.Layout, token)),
                    _ => Held.Unknown,
                };
                bool kept = next < reads.Count && reads[next].Offset == offset;
                PushRead(offset, RecordedTypes.FieldType(reader, token), known);
                if (kept && owner.More is Closure read && known.More is not Closure && (!read.Given || reader.SetsAlone(this.token, token)))
                {
                    SetIn(read, token, stack[^1]);
                }
                return onward;
            }

            int? Branch(bool? taken) => Seen(taken) is not bool way ? null : way ? instruction.Target : onward;

            // What was worked out may not be what the code saw: nothing is told from it then.
            bool? Seen(bool? worked) => Take(offset) is not { } read ? worked : (read.Words[0] != 0) is var saw && worked is bool other && other != saw ? null : saw;
        }

        /// <summary>At a loop's head, where the code came back there from the loop's plain copy: its locals the same as those followed
        /// to here, it came back in this turn, and what its frame says of those not followed is taken. True where turns may have
        /// run that nothing tells: the same locals are the same turn only where whole turns were followed from what is known alone
        /// (<paramref name="followed"/>), as those that come to the same again would never end.</summary>
        private bool Back(int offset, bool followed)
        {
            if (next >= reads.Count || reads[next] is not { Kind: RecorderLayout.ReadKind.Back, Thrown: false } back || back.Offset != offset)
            {
                return false;
            }
            // What an iterator's finally left is said as it ends, whatever was followed to there.
            (bool said, this.said) = (this.said, false);
            bool atOnce = (back.Words[0] & 1) != 0;
            List<(int Slot, Held Value)> came = SaidAt(next, said, out int past);
            // An object a collection moved, or a value that isn't followed, tells nothing either way.
            if (!said && came.Any(each => Get(each.Slot) is var followed && !Same(each.Value, followed)
                && !(atOnce && (!each.Value.Known || !followed.Known || followed.More is ObjectCopy held && held.Collections != back.Collections))))
            {
                return false;
            }
            if (!said && !atOnce && !followed && !regions.Any(region => region.HandlerOffset == offset))
            {
                return true;
            }
            next = past;
            (collections, after) = (back.Collections, back.After);
            foreach ((int slot, Held value) in came)
            {
                // One followed to here is known better, an object by its copy.
                if (said || !Get(slot).Known)
                {
                    Set(slot, value, found: true);
                }
            }
            return false;
        }

        /// <summary>Whether a lambdas' object holds what it was followed to hold, as far as that is known.</summary>
        private bool Holds(Closure followed, ObjectCopy its)
        {
            Block now = new(followed.Layout, its.Bytes, Enumerable.Repeat(true, its.Bytes.Length).ToArray(), its.Collections);
            return followed.Layout.Fields.All(field => !followed.Fields.TryGetValue((int)field.Token, out Held held) || !held.Known || Same(ReadIn(now, field), held));
        }

        private bool Same(Held said, Held followed) => (said.Kind, followed.Kind) switch
        {
            (AheadKind.Integer or AheadKind.Long, AheadKind.Integer or AheadKind.Long) => said.Integer == followed.Integer,
            (AheadKind.Real or AheadKind.Single, AheadKind.Real or AheadKind.Single) => said.Real.Equals(followed.Real),
            (AheadKind.Null, AheadKind.Null) => true,
            (AheadKind.Reference, AheadKind.Reference) when followed.More is Closure closure => said.More is ObjectCopy { Bytes.Length: >= 8 } its && its.Address == closure.Address
                && its.Collections == closure.Collections && Holds(closure, its),
            (AheadKind.Reference, AheadKind.Reference) => said.More is ObjectCopy a && followed.More is ObjectCopy b && a.Address == b.Address && a.Collections == b.Collections,
            (AheadKind.Struct, AheadKind.Struct) => said.More is Block x && followed.More is Block y && x.Whole(x.Bytes.Length) && y.Whole(x.Bytes.Length) && x.Bytes.AsSpan().SequenceEqual(y.Bytes),
            _ => false,
        };

        /// <summary>A leave: each finally between runs first, the innermost first.</summary>
        private int? Leave(int from, int target)
        {
            stack.Clear();
            // Within a finally, what it goes on to waits beneath.
            leaving.Push(target);
            foreach (ExceptionRegion region in regions.Where(region => region.Kind == ExceptionRegionKind.Finally && AheadRun.Inside(region.TryOffset, region.TryLength, from)
                && !AheadRun.Inside(region.TryOffset, region.TryLength, target)).Reverse())
            {
                leaving.Push(region.HandlerOffset);
            }
            return leaving.Pop();
        }

        /// <summary>Takes what was handed over of a place written unseen, said to be of the instruction that took its address.</summary>
        private bool Written(int taken, int slot)
        {
            if (Take(taken) is not { } read)
            {
                return false;
            }
            Written(read, slot);
            return true;
        }

        private void Written(KeptRead read, int slot)
        {
            if (slot < OwnToken)
            {
                Set(slot, Of(read, TypeOf(slot)));
            }
            else if (own is { } block && OwnField(slot) is { } field && debugger.SizeOf(field) is int size && !aliased.Contains(slot))
            {
                if (read.Kind == RecorderLayout.ReadKind.Reference)
                {
                    SetOwn(slot, Of(read, RecordedType.None));
                    return;
                }
                byte[] bytes = BytesOf(read);
                block.Put((int)field.Offset, size, bytes.Length > size ? bytes[..size] : bytes, read.Collections);
                changes.Add(new ReplayedChange(slot, ReadIn(block, field)));
            }
        }

        private Held OfField(RecordedField field, KeptRead read) => read.Kind == RecorderLayout.ReadKind.Reference ? Of(read, RecordedType.None) : field.Kind == CorElementType.VALUETYPE
            ? debugger.LayoutOf(field.Type.token1) is { } layout ? OfLayout(layout, BytesOf(read), read.Collections) : Held.Unknown
            : OfKind(field.Kind == CorElementType.PTR ? CorElementType.I : field.Kind, BytesOf(read), read.Collections);

        private static byte[] BytesOf(KeptRead read)
        {
            byte[] bytes = new byte[read.Words.Length * 8];
            for (int i = 0; i < read.Words.Length; i++)
            {
                BinaryPrimitives.WriteUInt64LittleEndian(bytes.AsSpan(i * 8), read.Words[i]);
            }
            return bytes;
        }

        /// <summary>A value as a field keeps it.</summary>
        private Held KeptIn(Held value, RecordedField field) => field.Kind == CorElementType.VALUETYPE ? value.Kind == AheadKind.Struct ? value : Held.Unknown
            : KeptAs(value, field.Kind == CorElementType.PTR ? CorElementType.I : field.Kind);

        private Held ZeroField(RecordedField field)
        {
            int size = Math.Max(8, debugger.SizeOf(field) ?? 0);
            return field.Kind == CorElementType.VALUETYPE ? debugger.LayoutOf(field.Type.token1) is { } layout ? OfLayout(layout, new byte[size], collections) : Held.Unknown : OfKind(field.Kind, new byte[size], collections);
        }

        /// <summary>Sets a field of a struct a place holds.</summary>
        private void Write(Target place, int token, Held value)
        {
            Held held = Get(place.Slot);
            if (place.Part || held.More is not Block block || FieldOf(block.Layout, token) is not { } field)
            {
                Set(place.Slot, Held.Unknown);
                return;
            }
            Block written = block.Copy();
            WriteIn(written, field, value);
            Set(place.Slot, new Held(AheadKind.Struct, More: written));
        }

        /// <summary>A call: what it gave and what it wrote into what it was given by address, as they were handed over.</summary>
        private bool Call(CilInstruction instruction)
        {
            if (reader.ShapeOf(instruction.Token) is not { } shape)
            {
                return false;
            }
            bool makes = instruction.Code == ILOpCode.Newobj;
            unread++;
            if (lines.Count > 0 && reader.IsOwnMethod(instruction.Token))
            {
                lines[^1] = lines[^1] with { Calls = lines[^1].Calls + 1 };
            }
            if (shape.Name.StartsWith("<>m__Finally", StringComparison.Ordinal))
            {
                // An iterator's finally, lines of the person's the compiler made a method of its own, which sets its variables too.
                gap = LineGap.Untold;
                ForgetOwn(all: true);
                said = true;
            }
            int count = shape.Parameters + (shape.HasThis && !makes ? 1 : 0);
            Held[] given = new Held[count];
            bool followed = stack.Count >= count;
            for (int i = count - 1; i >= 0; i--)
            {
                given[i] = Pop();
            }
            RecordedType returned = RecordedTypes.Returned(reader, instruction.Token);
            bool holds = returned.Element == CorElementType.BYREF || debugger.IsRefStruct(module, returned)
                || makes && given.Any(value => value.More is Target)
                || given.Any(value => value.More is Target { Slot: < OwnToken } place && debugger.IsRefStruct(module, TypeOf(place.Slot))) && given.Count(value => value.More is Target) > 1;
            bool keeps = shape.HasThis && !makes && shape.Name != ".ctor" && shape.DeclaringType is { } owner && KeepsThis.Contains(owner);
            foreach ((int at, Held value) in given.Index())
            {
                GivenAway(value);
                if (value.More is Target place && !(at == 0 && keeps))
                {
                    if (holds)
                    {
                        aliased.Add(place.Slot);
                    }
                    if (!Written(place.Taken, place.Slot))
                    {
                        Set(place.Slot, Held.Unknown);
                    }
                }
            }
            if (!followed)
            {
                Addressed();
            }
            // An init setter sets what never changes once its object is made.
            if (shape.HasThis && !makes && shape.Name.StartsWith("set_", StringComparison.Ordinal) && given[0].More is ObjectCopy copy)
            {
                copy.Bytes = [];
            }
            // A struct's method's this may be another's once other code ran.
            if (arguments.Length > 0 && own is null && arguments[0].More is Block)
            {
                Set(-1, Held.Unknown);
            }
            if (makes)
            {
                stack.Add(Held.Unknown);
            }
            else if (returned.Element == CorElementType.BYREF)
            {
                // What it refers to, read for a step to list: the reference itself isn't followed.
                Take(instruction.Offset);
                stack.Add(Held.Unknown);
            }
            else if (shape.ReturnsValue)
            {
                PushRead(instruction.Offset, returned);
            }
            return true;
        }

        private static bool? Compared(ILOpCode asked, Held left, Held right)
        {
            if (left.More is ObjectCopy a && right.More is ObjectCopy b && a != b && a.Collections != b.Collections)
            {
                // A collection between may have moved either.
                return null;
            }
            return AheadRun.Branches(asked, left, right);
        }

        private static bool IsNumber(Held value) => value.Kind is AheadKind.Integer or AheadKind.Long or AheadKind.Real or AheadKind.Single;

        /// <summary>A whole number converted with a check, as the runtime does where it fits; null where it doesn't, or for a fraction.</summary>
        private static Held? Checked(ILOpCode asked, Held value)
        {
            if (value.Kind is not (AheadKind.Integer or AheadKind.Long))
            {
                return null;
            }
            bool unsigned = asked is >= ILOpCode.Conv_ovf_i1_un and <= ILOpCode.Conv_ovf_u_un;
            Int128 number = !unsigned ? value.Integer : value.Kind == AheadKind.Integer ? (uint)(int)value.Integer : (ulong)value.Integer;
            (Int128 least, Int128 most) = asked switch
            {
                ILOpCode.Conv_ovf_i1 or ILOpCode.Conv_ovf_i1_un => ((Int128)sbyte.MinValue, (Int128)sbyte.MaxValue),
                ILOpCode.Conv_ovf_u1 or ILOpCode.Conv_ovf_u1_un => (0, byte.MaxValue),
                ILOpCode.Conv_ovf_i2 or ILOpCode.Conv_ovf_i2_un => (short.MinValue, short.MaxValue),
                ILOpCode.Conv_ovf_u2 or ILOpCode.Conv_ovf_u2_un => (0, ushort.MaxValue),
                ILOpCode.Conv_ovf_i4 or ILOpCode.Conv_ovf_i4_un => (int.MinValue, int.MaxValue),
                ILOpCode.Conv_ovf_u4 or ILOpCode.Conv_ovf_u4_un => (0, uint.MaxValue),
                ILOpCode.Conv_ovf_u8 or ILOpCode.Conv_ovf_u8_un or ILOpCode.Conv_ovf_u or ILOpCode.Conv_ovf_u_un => (0, ulong.MaxValue),
                _ => (long.MinValue, long.MaxValue),
            };
            if (number < least || number > most)
            {
                return null;
            }
            return least < long.MinValue + 1 || most > uint.MaxValue ? new Held(AheadKind.Long, unchecked((long)number)) : new Held(AheadKind.Integer, unchecked((int)number));
        }

        private static readonly RecordedType Whole32 = new("int", CorElementType.I4);
        private static readonly RecordedType Whole64 = new("long", CorElementType.I8);
    }

    /// <summary>The bytes a struct takes, without what pads its end; 0 where a field's size isn't known.</summary>
    private int SizeOf(ObjectLayout layout)
    {
        int end = 0;
        foreach (RecordedField field in layout.Fields)
        {
            if (SizeOf(field) is not int size)
            {
                return 0;
            }
            end = Math.Max(end, (int)field.Offset + size);
        }
        return end;
    }

    /// <summary>Whether a value type a module names may hold an address of a local: a ref struct, or one whose definition isn't found.</summary>
    private bool IsRefStruct(ModuleInfo module, RecordedType type)
    {
        if (type.Element != CorElementType.VALUETYPE)
        {
            return false;
        }
        (ModuleInfo, EntityHandle) key = (module, type.Type);
        if (!_refStructs.TryGetValue(key, out bool known))
        {
            (ModuleInfo, int)? defined = null;
            if (type.Type.Kind == HandleKind.TypeDefinition)
            {
                defined = (module, System.Reflection.Metadata.Ecma335.MetadataTokens.GetToken(type.Type));
            }
            else if (type.Type.Kind == HandleKind.TypeReference && Defining(module, (TypeReferenceHandle)type.Type) is var (found, token))
            {
                defined = (found, (int)token.Value);
            }
            _refStructs[key] = known = defined is not var (home, definition) || home.MetadataReader.IsRefStruct(definition);
        }
        return known;
    }

    private readonly Dictionary<(ModuleInfo Module, EntityHandle Type), bool> _refStructs = [];
}
