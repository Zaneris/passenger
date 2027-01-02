//! The region the recorder shares with the debugger, as src/Passenger.Core/RecorderLayout.cs declares it:
//! the same numbers, held equal by a test of the debugger's. Every offset is from the region's start, little-endian.

pub const MAGIC: u32 = 0x4345_5250;
pub const VERSION: u32 = 11;

pub mod header {
    pub const MAGIC: usize = 0;
    pub const VERSION: usize = 4;
    pub const SIZE: usize = 8;
    pub const PROCESS_ID: usize = 16;
    pub const STATE: usize = 20;
    pub const LIMIT: usize = 24;
    pub const OBJECT_BYTES: usize = 28;
    pub const MODULES_OFFSET: usize = 32;
    pub const MODULES_CAPACITY: usize = 40;
    pub const MODULES_USED: usize = 44;
    pub const PLANS_OFFSET: usize = 48;
    pub const PLANS_CAPACITY: usize = 56;
    pub const FUNCTIONS_OFFSET: usize = 72;
    pub const FUNCTIONS_CAPACITY: usize = 80;
    pub const FUNCTIONS_USED: usize = 84;
    pub const THREADS_OFFSET: usize = 88;
    pub const THREADS_CAPACITY: usize = 96;
    pub const THREADS_USED: usize = 100;
    pub const FRAMES_PER_THREAD: usize = 104;
    pub const RING_OFFSET: usize = 112;
    pub const RING_SIZE: usize = 120;
    pub const CHUNK_SIZE: usize = 128;
    pub const HEAD: usize = 136;
    pub const COLLECTIONS: usize = 144;
    pub const CLOCK_FREQUENCY: usize = 152;
    pub const CLOCK_AT_LOAD: usize = 160;
    pub const WALL_AT_LOAD: usize = 168;
    pub const RUNTIME_MAJOR: usize = 176;
    pub const FRAMES_READ: usize = 180;
    pub const LEFT_OUT_DEEP: usize = 184;
    pub const OPENERS: usize = 192;
    pub const OPENED: usize = 196;
    pub const UNHOOKED: usize = 200;
    pub const READS_OFFSET: usize = 208;
    pub const READS_SIZE: usize = 216;
    pub const READS_HEAD: usize = 224;
    pub const STEPPED: usize = 232;
    pub const THROWN: usize = 240;
}

pub mod state {
    pub const RECORDING: u32 = 1;
    pub const LOADED: u32 = 2;
    pub const LOOPS_TWICE: u32 = 4;
}

pub mod module {
    pub const SIZE: usize = 32;
    pub const BASE: usize = 0;
    pub const METHODS: usize = 8;
    pub const INDEX: usize = 12;
    pub const MODULE_ID: usize = 16;
    pub const GONE: usize = 24;
}

pub mod plan {
    pub const FLAGS: usize = 0;
    pub const COUNT: usize = 1;
    pub const RETURN: usize = 2;
    pub const RETURN_SIZE: usize = 3;
    pub const WANTED: usize = 4;
    pub const PINNED: usize = 5;
    pub const VALUES: usize = 6;
}

/// The library's structs none of whose methods but its constructors writes to its this, which a call of one is then not said to have done.
pub const KEEPS: &str = "System.Nullable`1 System.ReadOnlySpan`1 System.Span`1 System.ReadOnlyMemory`1 System.Memory`1 System.Collections.Generic.KeyValuePair`2 System.Collections.Immutable.ImmutableArray`1 System.DateTime System.DateTimeOffset System.DateOnly System.TimeOnly System.TimeSpan System.Guid System.Decimal System.Boolean System.Char System.Byte System.SByte System.Int16 System.UInt16 System.Int32 System.UInt32 System.Int64 System.UInt64 System.IntPtr System.UIntPtr System.Single System.Double System.Index System.Range System.Threading.CancellationToken";

/// What the debugger says of a method in its plan's WANTED until it is compiled.
pub mod told {
    pub const WAYS: u8 = 1;
    pub const NOTHING: u8 = 2;
}

pub mod plan_flags {
    pub const RECORDED: u8 = 1;
    pub const UNTOLD: u8 = 2;
    pub const HAS_THIS: u8 = 4;
    pub const RUNTIME_ASYNC: u8 = 8;
    pub const STATE_MACHINE: u8 = 16;
    pub const TURN: u8 = 32;
    pub const LOOPS_TWICE: u8 = 64;
    pub const MOVED: u8 = 128;
}

pub mod value_kind {
    pub const SKIP: u8 = 0;
    pub const BYTES: u8 = 1;
    pub const OBJECT: u8 = 2;
    pub const POINTEE: u8 = 3;
    pub const THIS_VALUE: u8 = 4;
}

pub mod function {
    pub const SIZE: usize = 48;
    pub const FUNCTION_ID: usize = 0;
    pub const MODULE: usize = 8;
    pub const TOKEN: usize = 12;
    pub const PLAN: usize = 16;
    pub const VALUE_SIZE: usize = 20;
    pub const WINDOW: usize = 24;
    pub const IN_WINDOW: usize = 28;
    pub const FLAGS: usize = 32;
    pub const LEFT_OUT: usize = 40;
}

pub mod thread {
    pub const HEADER_SIZE: usize = 40;
    pub const OS_THREAD: usize = 0;
    pub const TAKEN: usize = 4;
    pub const DEPTH: usize = 8;
    pub const DEEPER: usize = 12;
    pub const THREAD_ID: usize = 16;
    pub const DEEPER_FRAME: usize = 24;
    pub const LAST: usize = 32;
}

pub mod frame {
    pub const SIZE: usize = 40;
    pub const POSITION: usize = 0;
    pub const ADDRESS: usize = 8;
    pub const FUNCTION: usize = 16;
    pub const DEPTH: usize = 20;
    pub const RECORDED: usize = 22;
    pub const HOLDS: usize = 23;
    pub const THIS: usize = 24;
    pub const HELD: usize = 32;
}

pub mod holding {
    pub const NOTHING: u8 = 0;
    pub const HANDLE: u8 = 1;
    pub const COLLECTIONS: u8 = 2;
}

pub const NO_POSITION: u64 = u64::MAX;

pub mod record {
    pub const HEADER_SIZE: usize = 48;
    pub const SIZE: usize = 0;
    pub const KIND: usize = 4;
    pub const VALUES: usize = 5;
    pub const DEPTH: usize = 6;
    pub const FUNCTION: usize = 8;
    pub const THREAD: usize = 12;
    pub const TIME: usize = 16;
    pub const LINK: usize = 24;
    pub const FRAME: usize = 32;
    pub const COLLECTIONS: usize = 40;
    pub const FLAGS: usize = 44;
}

pub mod record_flags {
    pub const HIDDEN: u32 = 1;
    pub const VARIANT: u32 = 2;
}

pub mod record_kind {
    pub const FILLER: u8 = 0;
    pub const CALL: u8 = 1;
    pub const RETURN: u8 = 2;
    pub const UNWOUND: u8 = 3;
    pub const RESUMED: u8 = 4;
    pub const SUSPENDED: u8 = 5;
}

pub mod value {
    pub const HEADER_SIZE: usize = 4;
    pub const KIND: usize = 0;
    pub const FLAGS: usize = 1;
    pub const LENGTH: usize = 2;
    pub const ADDRESS_SIZE: usize = 8;
}

pub mod value_flags {
    pub const CUT: u8 = 1;
    pub const UNREAD: u8 = 2;
}

pub mod read {
    pub const CHUNK: usize = 4096;
    pub const POSITION: usize = 0;
    pub const THREAD: usize = 8;
    pub const USED: usize = 12;
    pub const CHUNK_HEADER: usize = 16;
    pub const WHAT: usize = 0;
    pub const WORDS: usize = 4;
    pub const HEADER: usize = 8;
    pub const MARK: usize = 32;
    pub const OF_CALL: u32 = u32::MAX;
    pub const THROWN: u32 = u32::MAX - 4;
}

/// Rounds up to a multiple of 8.
pub const fn aligned(size: usize) -> usize {
    (size + 7) & !7
}
