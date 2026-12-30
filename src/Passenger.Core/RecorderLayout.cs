namespace Passenger.Core;

/// <summary>The region the in-program recorder and the debugger share, one per program recorded, as both read and write
/// it: little-endian, every offset from the region's start. What starts the program makes it and writes the header's
/// sizes; the debugger writes the control (<see cref="States"/>, the limit) and each module's plan as the module loads; the
/// recorder writes its functions, its threads' open calls and the ring of records. The recorder's own source declares the
/// same numbers, held equal by a test, and refuses a region of another <see cref="Version"/>.</summary>
public static class RecorderLayout
{
    /// <summary>"PREC", read as a little-endian number.</summary>
    public const uint Magic = 0x43455250;

    public const uint Version = 11;

    /// <summary>The header's size, the module table following it.</summary>
    public const int HeaderSize = 4096;

    /// <summary>The header's fields, by their offsets.</summary>
    public static class Header
    {
        public const int Magic = 0;
        public const int Version = 4;
        /// <summary>u64: the region's size in bytes.</summary>
        public const int Size = 8;
        /// <summary>u32: the process the region is for, written before it runs; 0 lets the first process to load the
        /// recorder take it (a program another program starts).</summary>
        public const int ProcessId = 16;
        /// <summary>u32: the <see cref="States"/> both sides set.</summary>
        public const int State = 20;
        /// <summary>u32: the calls a second each method may record; 0 for no limit.</summary>
        public const int Limit = 24;
        /// <summary>u32: how many bytes of an object a value keeps, from its type's pointer.</summary>
        public const int ObjectBytes = 28;
        public const int ModulesOffset = 32;
        public const int ModulesCapacity = 40;
        /// <summary>u32: the modules planned so far, which the debugger counts up once each is whole.</summary>
        public const int ModulesUsed = 44;
        public const int PlansOffset = 48;
        public const int PlansCapacity = 56;
        /// <summary>u64: the bytes of plans written so far.</summary>
        public const int PlansUsed = 64;
        public const int FunctionsOffset = 72;
        public const int FunctionsCapacity = 80;
        /// <summary>u32: the functions the recorder has taken, each one entry.</summary>
        public const int FunctionsUsed = 84;
        public const int ThreadsOffset = 88;
        public const int ThreadsCapacity = 96;
        /// <summary>u32: the thread slots taken so far, a slot let go free again as its thread ends.</summary>
        public const int ThreadsUsed = 100;
        /// <summary>u32: how many open calls a thread's slot holds; deeper ones are not recorded.</summary>
        public const int FramesPerThread = 104;
        public const int RingOffset = 112;
        /// <summary>u64: the ring's size, a whole number of chunks.</summary>
        public const int RingSize = 120;
        /// <summary>u32: the size of a chunk of the ring, no record crossing its end, so a reader starts at any chunk's start.</summary>
        public const int ChunkSize = 128;
        /// <summary>u64: the bytes reserved in the ring since it began, a record's position its count at its reservation.</summary>
        public const int Head = 136;
        /// <summary>u64: the garbage collections begun since the recorder loaded.</summary>
        public const int Collections = 144;
        /// <summary>u64: how many of the records' time ticks make a second.</summary>
        public const int ClockFrequency = 152;
        /// <summary>u64: the clock as the recorder loaded, beside the wall clock then (<see cref="WallAtLoad"/>).</summary>
        public const int ClockAtLoad = 160;
        /// <summary>i64: the wall clock as the recorder loaded, in microseconds since 1970 (UTC).</summary>
        public const int WallAtLoad = 168;
        /// <summary>u32: the major version of the runtime the recorder runs in.</summary>
        public const int RuntimeMajor = 176;
        /// <summary>u32: 1 where the recorder reads each call's frame and return address, 0 where this runtime's frames are not
        /// known to it (a call's caller then has no line).</summary>
        public const int FramesRead = 180;
        /// <summary>u64: the calls left out as deeper than a thread's slot holds.</summary>
        public const int LeftOutDeep = 184;
        /// <summary>u32: how many open the region by its name (the recorder; the debugger too where it attaches to the program
        /// later), the last of whom lets go of the name.</summary>
        public const int Openers = 192;
        /// <summary>u32: how many have opened it by its name so far.</summary>
        public const int Opened = 196;
        /// <summary>u32: the functions the program compiled of its planned methods that the recorder hooked none of, its
        /// function table full, each counted once: their calls are not recorded.</summary>
        public const int Unhooked = 200;
        /// <summary>u64: where the ring of what the methods' code reads begins, 0 where it isn't kept (<see cref="Read"/>).</summary>
        public const int ReadsOffset = 208;
        /// <summary>u64: that ring's size, a power of two.</summary>
        public const int ReadsSize = 216;
        /// <summary>u64: the position its next chunk begins at, counted from the first.</summary>
        public const int ReadsHead = 224;
        /// <summary>u64: where the plan of the method a step over goes through lies, 0 for none: the references its calls return are read
        /// alone, as only the step lists what they point to.</summary>
        public const int Stepped = 232;
        /// <summary>u8: the recorder's: not 0 from an exception's unwind entering a method of the person's until a finally or a handler
        /// of one has said its locals.</summary>
        public const int Thrown = 240;
    }

    /// <summary>The header's <see cref="Header.State"/> flags.</summary>
    [Flags]
    public enum States : uint
    {
        None = 0,
        /// <summary>The debugger's: calls are recorded.</summary>
        Recording = 1,
        /// <summary>The recorder's: it took the region and hooks the planned methods.</summary>
        Loaded = 2,
        /// <summary>The recorder's: it lays each loop that reads twice, of which a method's <see cref="Plan.Wanted"/> and
        /// <see cref="Plan.Pinned"/> say which runs.</summary>
        LoopsTwice = 4,
    }

    /// <summary>A module's entry in the module table: its image's base address (u64), how many methods its plan covers
    /// (u32: rows of the method table), where in the plans its index is (u32: one u32 for each method by its row, the
    /// offset of its plan in the plans, 0 for a method not recorded), the runtime's id of the module that took it (u64,
    /// the recorder's, 0 before one has), and whether that module unloaded (u32, either side's: nonzero once it has, so
    /// one loaded where it lay never takes its plan).</summary>
    public static class Module
    {
        public const int Size = 32;
        public const int Base = 0;
        public const int Methods = 8;
        public const int Index = 12;
        public const int ModuleId = 16;
        public const int Gone = 24;
    }

    /// <summary>A method's plan: its <see cref="PlanFlags"/> (u8), how many values a call has (u8, its this first), what its
    /// return is (u8, a <see cref="ValueKind"/>, <see cref="ValueKind.Skip"/> for none) and the size the kind reads (u8),
    /// whether the method's loops hand over what they read as the recorder wants them (u8, its own, a <see cref="Told"/> of the
    /// debugger's until it compiles the method) and as the debugger does, whose breakpoint one holds (u8), then each value's kind and size (two u8).</summary>
    public static class Plan
    {
        public const int Flags = 0;
        public const int Count = 1;
        public const int Return = 2;
        public const int ReturnSize = 3;
        public const int Wanted = 4;
        public const int Pinned = 5;
        public const int Values = 6;
    }

    /// <summary>The library's structs none of whose methods but its constructors writes to its this: the recorder hands none over after a call of one.</summary>
    public const string Keeps = "System.Nullable`1 System.ReadOnlySpan`1 System.Span`1 System.ReadOnlyMemory`1 System.Memory`1 System.Collections.Generic.KeyValuePair`2 System.Collections.Immutable.ImmutableArray`1 System.DateTime System.DateTimeOffset System.DateOnly System.TimeOnly System.TimeSpan System.Guid System.Decimal System.Boolean System.Char System.Byte System.SByte System.Int16 System.UInt16 System.Int32 System.UInt32 System.Int64 System.UInt64 System.IntPtr System.UIntPtr System.Single System.Double System.Index System.Range System.Threading.CancellationToken";

    /// <summary>What a method's symbols say its lines need of what its code reads: all of it; nothing where the code has but one way,
    /// none of its locals having a name; nothing at all, its code one line besides.</summary>
    public enum Told : byte
    {
        All = 0,
        Ways = 1,
        Nothing = 2,
    }

    [Flags]
    public enum PlanFlags : byte
    {
        None = 0,
        Recorded = 1,
        /// <summary>Nothing says which lines its calls came to: the debugger's, as an update gives a method other code, which the
        /// recorder then leaves as it is; and the recorder's, of a method whose code it can't move.</summary>
        Untold = 2,
        HasThis = 4,
        /// <summary>A runtime-async method's, whose values the recorder copies as bytes alone: a resumption enters it with
        /// its arguments' places holding what they last held, and it returns its task or its value.</summary>
        RuntimeAsync = 8,
        /// <summary>An async method's state machine's MoveNext (a class's): each run of it a <see cref="RecordKind.Resumed"/>
        /// and a <see cref="RecordKind.Suspended"/> record, no call; its plan's values followed by its builder field's token
        /// (u32, 0 for none), whose task the recorder copies as a run leaves.</summary>
        StateMachine = 16,
        /// <summary>A library's method marking a turn of a program's main loop, its call recorded only where the person's own
        /// code made it: one any other code made is neither recorded nor counted against its limit.</summary>
        Turn = 32,
        /// <summary>The recorder's, set as it compiles a method of which it lays a loop twice, before any of that code runs.</summary>
        LoopsTwice = 64,
        /// <summary>The recorder's, set as it compiles a method whose IL it moved: what one of its instructions reads is handed over
        /// between it and the next.</summary>
        Moved = 128,
    }

    /// <summary>The ring of reads (#3794), in chunks each one thread's: a chunk's position (u64), its thread (u32) and how many of
    /// its bytes are written (u32), then its records. A record says what was read (u32: its place in the method's IL shifted by
    /// two, with a <see cref="ReadKind"/>), of how many words (u32), then the words; one of <see cref="OfCall"/> says whose the
    /// next are instead: the position of a call's record, how many collections had begun, and the position of the newest record of a
    /// call the thread had written.</summary>
    public static class Read
    {
        public const int Chunk = 4096;
        public const int Position = 0;
        public const int Thread = 8;
        public const int Used = 12;
        public const int ChunkHeader = 16;
        public const int What = 0;
        public const int Words = 4;
        public const int Header = 8;
        public const int Mark = 32;
        public const uint OfCall = uint.MaxValue;
        /// <summary>A record of no words: an exception came to the call, whose code goes on elsewhere, if at all.</summary>
        public const uint Thrown = uint.MaxValue - 4;
    }

    /// <summary>How a value read was copied.</summary>
    public enum ReadKind : byte
    {
        /// <summary>A number, a bool, a char or an enum, in one word.</summary>
        Whole = 0,
        /// <summary>An object's first bytes, its type's pointer first; no words for null.</summary>
        Reference = 1,
        /// <summary>The bytes of a struct or a fraction, or of what a call returned a reference to, and what lies past them; no words for
        /// a reference to nothing.</summary>
        Bytes = 2,
        /// <summary>The code back in the copy of a loop that hands its reads over, at the loop's head: how many of its locals follow,
        /// each a record whose place is the local's number.</summary>
        Back = 3,
    }

    /// <summary>The variable of a debugged program by which a test says what of its code's reads is recorded (reads.rs): nothing where
    /// it is <see cref="ReadsNone"/>, as of a .NET before 9, and all where it is <see cref="ReadsPlain"/>, but its loops begin in
    /// their plain copies.</summary>
    [IdentifierHome]
    public const string ReadsVariable = "PASSENGER_READS";

    /// <inheritdoc cref="ReadsVariable"/>
    public const string ReadsNone = "none";

    /// <inheritdoc cref="ReadsVariable"/>
    public const string ReadsPlain = "plain";

    /// <summary>The default size of the ring of reads.</summary>
    public const long DefaultReadsSize = 16L << 20;

    /// <summary>How the recorder copies one of a call's values.</summary>
    public enum ValueKind : byte
    {
        /// <summary>Not copied.</summary>
        Skip = 0,
        /// <summary>The bytes the runtime gives (a primitive, a struct passed by value, a type parameter's).</summary>
        Bytes = 1,
        /// <summary>A reference: the object's address and its first bytes from its type's pointer.</summary>
        Object = 2,
        /// <summary>A managed pointer: its address and the plan's size of bytes where it points (none for 0).</summary>
        Pointee = 3,
        /// <summary>A struct's this: its address and the struct's size of bytes, which the recorder reads from the runtime.</summary>
        ThisValue = 4,
    }

    /// <summary>A function the recorder hooked, an entry of 48 bytes, one for each the runtime compiles (a generic method's
    /// for each instantiation over a value type, a method compiled again by a Hot Reload update keeping its own): the
    /// runtime's id for it (u64), its module's entry (u32), its token (u32), its plan's offset (u32), a struct's size (u32),
    /// the limit's window and count (u32 each), its <see cref="PlanFlags"/> (u32), and the calls the limit left out (u64 at 40).</summary>
    public static class Function
    {
        public const int Size = 48;
        public const int FunctionId = 0;
        public const int Module = 8;
        public const int Token = 12;
        public const int Plan = 16;
        public const int ValueSize = 20;
        public const int Window = 24;
        public const int InWindow = 28;
        public const int Flags = 32;
        public const int LeftOut = 40;
    }

    /// <summary>A thread's slot: its OS thread id (u32), whether it is taken (u32), how many open calls it holds (u32), how
    /// many calls deeper than it holds are open (u32), the runtime's id of the thread (u64 at 16), the frame's address of
    /// the first of those deeper calls (u64, the recorder's alone: a call made no lower ends them) and the position of the
    /// newest record of a call it wrote (u64, the recorder's alone too); then its open calls,
    /// the outermost first, each <see cref="Frame.Size"/>.</summary>
    public static class Thread
    {
        public const int HeaderSize = 40;
        public const int OsThread = 0;
        public const int Taken = 4;
        public const int Depth = 8;
        public const int Deeper = 12;
        public const int ThreadId = 16;
        public const int DeeperFrame = 24;
        public const int Last = 32;
    }

    /// <summary>An open call in a thread's slot: its call record's position (u64; <see cref="NoPosition"/> for one not
    /// recorded), its frame's address (u64), its function (u32), the recorded calls it runs inside (u16), whether it was
    /// recorded (u8), and for a state machine's MoveNext what it holds to find its object again as the run ends (u8, a
    /// <see cref="Holding"/>), its object as the run began (u64) and what it holds (u64).</summary>
    public static class Frame
    {
        public const int Size = 40;
        public const int Position = 0;
        public const int Address = 8;
        public const int Function = 16;
        public const int Depth = 20;
        public const int Recorded = 22;
        public const int Holds = 23;
        public const int This = 24;
        public const int Held = 32;
    }

    /// <summary>What a state machine's open run holds to find its object as the run ends, a collection meanwhile having
    /// moved it: a weak handle the runtime gave, else the collections begun as the run began, read again to know none began.</summary>
    public enum Holding : byte
    {
        Nothing = 0,
        Handle = 1,
        Collections = 2,
    }

    /// <summary>A position no record has.</summary>
    public const ulong NoPosition = ulong.MaxValue;

    /// <summary>A record in the ring, 8-byte aligned, within one chunk: its size (u32), <see cref="RecordKind"/> (u8), how
    /// many values follow (u8), the recorded calls it runs inside (u16), its function (u32), its OS thread (u32), its time
    /// (u64 ticks), its link (u64: a call's return address, a return's or unwind's call position), its frame's address
    /// (u64), the collections begun before it (u32, the low half), its <see cref="RecordFlags"/> (u32); then its values.</summary>
    public static class Record
    {
        public const int HeaderSize = 48;
        public const int Size = 0;
        public const int Kind = 4;
        public const int Values = 5;
        public const int Depth = 6;
        public const int Function = 8;
        public const int Thread = 12;
        public const int Time = 16;
        public const int Link = 24;
        public const int Frame = 32;
        public const int Collections = 40;
        /// <summary>u32: the record's <see cref="RecordFlags"/>.</summary>
        public const int Flags = 44;
    }

    /// <summary>What a record says of itself beside its kind.</summary>
    [Flags]
    public enum RecordFlags : uint
    {
        None = 0,
        /// <summary>A runtime-async call's: its last values are the argument the runtime passes before the person's (a
        /// resumption's continuation, null on a call), as its bytes, then where it is surely one, a copy of it.</summary>
        Hidden = 1,
        /// <summary>The call's own arguments were seen to begin past the hidden one, so it is the method's async variant.</summary>
        Variant = 2,
    }

    public enum RecordKind : byte
    {
        /// <summary>Space no record took: a chunk's end, or a record the writer gave up.</summary>
        Filler = 0,
        Call = 1,
        Return = 2,
        /// <summary>A call an exception left, unwinding its frame.</summary>
        Unwound = 3,
        /// <summary>A state machine's run begun: its object (the link) and a copy of it.</summary>
        Resumed = 4,
        /// <summary>A state machine's run ended, at an await or done: its object as the run began, a copy of it where it lies
        /// now (its address that copy's) and of its builder's task; no copy where that is not known.</summary>
        Suspended = 5,
    }

    /// <summary>A record's value, 8-byte aligned: its <see cref="ValueKind"/> (u8), its <see cref="ValueFlags"/> (u8), how
    /// many bytes it keeps (u16), the address (u64) for an object or a pointee, then the bytes.</summary>
    public static class Value
    {
        public const int HeaderSize = 4;
        public const int Kind = 0;
        public const int Flags = 1;
        public const int Length = 2;
        public const int AddressSize = 8;
    }

    /// <summary>What a record's value says of its bytes.</summary>
    [Flags]
    public enum ValueFlags : byte
    {
        None = 0,
        /// <summary>The object or the bytes were longer than kept.</summary>
        Cut = 1,
        /// <summary>A managed pointer's: where it pointed could not be read (past a buffer's end, say), so its bytes are none.</summary>
        Unread = 2,
    }

    /// <summary>The region's parts' default sizes: a 64 MB ring of 64 KB chunks, 262,144 functions (a solution's own code of
    /// 150,000 methods with its generics' instantiations), 256 threads of 512 open calls each, 1,024 modules, 8 MB of plans.</summary>
    public const long DefaultRingSize = 64L * 1024 * 1024;
    public const int DefaultChunkSize = 64 * 1024;
    public const int DefaultFunctions = 262_144;
    public const int DefaultThreads = 256;
    public const int DefaultFramesPerThread = 512;
    public const int DefaultModules = 1_024;
    public const long DefaultPlansSize = 8L * 1024 * 1024;

    /// <summary>How many bytes of an object a value keeps by default: its type's pointer and 120 bytes of fields, a string's
    /// length and 58 of its characters.</summary>
    public const int DefaultObjectBytes = 128;

    /// <summary>The calls a second each method records by default, its calls past them left out until the next second.</summary>
    public const uint DefaultLimit = 10_000;

    /// <summary>A thread slot's size for <paramref name="frames"/> open calls.</summary>
    public static int ThreadSize(int frames) => Thread.HeaderSize + frames * Frame.Size;

    /// <summary>Rounds up to a multiple of 8.</summary>
    public static int Aligned(int size) => (size + 7) & ~7;
}
