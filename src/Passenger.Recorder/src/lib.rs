//! Passenger's recorder: a profiler the runtime of a program Passenger debugs loads, as the program starts, where Record
//! Calls is on. It hooks the methods the debugger planned (the person's own code, as Just My Code takes it, and the library
//! methods marking a loop's turn, kept only where the person's code calls them) and copies each call's values and its
//! return into the region the debugger shares (layout.rs), stopping nothing; the debugger reads it at a stop. Its own
//! variables leave the program's environment as it loads, so a program the program starts never loads it, and a region
//! made for another process is refused.

mod calls;
mod finds;
mod il;
mod kept;
mod layout;
mod plans;
mod platform;
mod reads;
mod region;
mod ring;
mod threads;
mod types;

use calls::{Calls, Heap, Moment, Range, Values};
use core::cell::Cell;
use core::ffi::c_void;
use core::sync::atomic::{AtomicPtr, AtomicU32, Ordering};
use layout::{header, state};
use region::Region;
use std::sync::OnceLock;
use threads::Slot;

type Hresult = i32;
const S_OK: Hresult = 0;
const E_FAIL: Hresult = 0x8000_4005u32 as i32;
const E_NOINTERFACE: Hresult = 0x8000_4002u32 as i32;
const CLASS_E_CLASSNOTAVAILABLE: Hresult = 0x8004_0111u32 as i32;

#[repr(C)]
#[derive(PartialEq, Eq, Clone, Copy)]
pub struct Guid(u32, u16, u16, [u8; 8]);

/// The class id the runtime loads the recorder as, which Passenger gives as DOTNET_PROFILER.
const CLASS: Guid = Guid(0x3C2B_6F0A, 0x7E21, 0x4D5B, [0x9F, 0x4E, 0x2A, 0x6C, 0x8D, 0x1B, 0x5E, 0x70]);
const IUNKNOWN: Guid = Guid(0, 0, 0, [0xC0, 0, 0, 0, 0, 0, 0, 0x46]);
const ICLASSFACTORY: Guid = Guid(1, 0, 0, [0xC0, 0, 0, 0, 0, 0, 0, 0x46]);
/// Its callbacks' first four versions, the last of which hears of an update's code.
const CALLBACKS: [Guid; 4] = [
    Guid(0x176F_BED1, 0xA55C, 0x4796, [0x98, 0xCA, 0xA9, 0xDA, 0x0E, 0xF8, 0x83, 0xE7]),
    Guid(0x8A8C_C829, 0xCCF2, 0x49FE, [0xBB, 0xAE, 0x0F, 0x02, 0x22, 0x28, 0x07, 0x1A]),
    Guid(0x4FD2_ED52, 0x7731, 0x4B8D, [0x94, 0x69, 0x03, 0xD2, 0xCC, 0x30, 0x86, 0xC5]),
    Guid(0x7B63_B2E3, 0x107D, 0x4D48, [0xB2, 0xF6, 0xF6, 0x1E, 0x22, 0x94, 0x70, 0xD2]),
];
const ICORPROFILERINFO5: Guid = Guid(0x0760_2928, 0xCE38, 0x4B83, [0x81, 0xE7, 0x74, 0xAD, 0xAF, 0x78, 0x12, 0x14]);
const ICORPROFILERINFO13: Guid = Guid(0x6E6C_7EE2, 0x0701, 0x4EC2, [0x9D, 0x29, 0x2E, 0x87, 0x33, 0xB6, 0x69, 0x34]);

/// The variables that load the recorder, which leave the program's environment as it loads.
const VARIABLES: [&str; 7] = [
    "PASSENGER_RECORDER",
    "DOTNET_ENABLE_PROFILING",
    "DOTNET_PROFILER",
    "DOTNET_PROFILER_PATH",
    "CORECLR_ENABLE_PROFILING",
    "CORECLR_PROFILER",
    "CORECLR_PROFILER_PATH",
];

/// The slots of ICorProfilerInfo5 the recorder calls.
mod info {
    pub const GET_FUNCTION_FROM_IP: usize = 7;
    pub const GET_THREAD_INFO: usize = 12;
    pub const GET_CURRENT_THREAD_ID: usize = 13;
    pub const GET_FUNCTION_INFO: usize = 15;
    pub const GET_MODULE_INFO: usize = 20;
    pub const GET_MODULE_METADATA: usize = 21;
    pub const GET_IL: usize = 22;
    pub const GET_IL_ALLOCATOR: usize = 23;
    pub const SET_IL: usize = 24;
    pub const SET_IL_MAP: usize = 29;
    pub const GET_CLASS_LAYOUT: usize = 40;
    pub const SET_FUNCTION_ID_MAPPER2: usize = 59;
    pub const SET_ENTER_LEAVE_HOOKS3_WITH_INFO: usize = 62;
    pub const GET_FUNCTION_ENTER3_INFO: usize = 63;
    pub const GET_FUNCTION_LEAVE3_INFO: usize = 64;
    pub const GET_RUNTIME_INFORMATION: usize = 67;
    pub const GET_OBJECT_SIZE2: usize = 80;
    pub const SET_EVENT_MASK2: usize = 82;
    pub const CREATE_HANDLE: usize = 108;
    pub const DESTROY_HANDLE: usize = 109;
    pub const GET_OBJECT_ID_FROM_HANDLE: usize = 110;
}

/// COR_PRF_HANDLE_TYPE_WEAK: a handle that follows its object wherever a collection moves it, keeping it alive no longer.
const WEAK_HANDLE: u32 = 1;

const MONITOR_MODULE_LOADS: u32 = 0x0000_0004;
const MONITOR_JIT_COMPILATION: u32 = 0x0000_0020;
/// By which .NET 11 tells of an update's code as it compiles it.
const ENABLE_REJIT: u32 = 0x4_0000;
const MONITOR_EXCEPTIONS: u32 = 0x0000_0040;
const MONITOR_THREADS: u32 = 0x0000_0200;
const MONITOR_ENTERLEAVE: u32 = 0x0000_1000;
const ENABLE_FUNCTION_ARGS: u32 = 0x0200_0000;
const ENABLE_FUNCTION_RETVAL: u32 = 0x0400_0000;
const HIGH_BASIC_GC: u32 = 0x0000_0010;

static INFO: AtomicPtr<c_void> = AtomicPtr::new(core::ptr::null_mut());
/// ICorProfilerInfo13, where the runtime gives it (.NET 7 and later): its handles.
static INFO13: AtomicPtr<c_void> = AtomicPtr::new(core::ptr::null_mut());
static CALLS: OnceLock<Calls> = OnceLock::new();
/// 1 where each call's frame (and on Arm its return address) is read from what the runtime hands its hooks.
static FRAMES: AtomicU32 = AtomicU32::new(0);

/// The most unwinds followed at once on a thread, one inside another's finally; the outermost are let go past them.
const MOST_UNWINDS: usize = 8;

thread_local! {
    /// The thread's slot's offset; 0 before it takes one, 1 where none was free.
    pub static SLOT: Cell<usize> = const { Cell::new(0) };
    /// The functions whose frames the unwinds on the thread have entered and not left, an exception thrown in a finally's own
    /// after that finally's: each is left, unless it catches there.
    static UNWINDING: Cell<[usize; MOST_UNWINDS]> = const { Cell::new([0; MOST_UNWINDS]) };
    /// The code a loop's turn last returned to on the thread and whether it is the person's, so a loop asks the runtime once.
    static LAST_CALLER: Cell<(u64, bool)> = const { Cell::new((0, false)) };
}

/// The method at `slot` of a COM object's table.
unsafe fn method<F: Copy>(object: *mut c_void, slot: usize) -> F {
    unsafe {
        let table = *(object as *const *const usize);
        core::mem::transmute_copy::<usize, F>(&*table.add(slot))
    }
}

fn info_object() -> *mut c_void {
    INFO.load(Ordering::Relaxed)
}

/// The calling thread's slot, taken as it first calls a hooked method; None where every slot is taken.
fn slot_of(calls: &Calls) -> Option<Slot> {
    let held = SLOT.with(Cell::get);
    if held > 1 {
        return Some(Slot(held));
    }
    if held == 1 {
        return None;
    }
    let info = info_object();
    let mut thread_id = 0usize;
    let mut os_thread = 0u32;
    unsafe {
        let current: unsafe extern "system" fn(*mut c_void, *mut usize) -> Hresult = method(info, info::GET_CURRENT_THREAD_ID);
        if current(info, &mut thread_id) == S_OK {
            let threaded: unsafe extern "system" fn(*mut c_void, usize, *mut u32) -> Hresult = method(info, info::GET_THREAD_INFO);
            threaded(info, thread_id, &mut os_thread);
        }
    }
    let taken = calls.threads.take(os_thread, thread_id as u64);
    SLOT.with(|cell| cell.set(taken.map_or(1, |slot| slot.0)));
    taken
}

/// What the runtime hands a hook of the call's frame: its address and its caller's return address, where known.
fn frame_of(elt: usize) -> (u64, u64) {
    if FRAMES.load(Ordering::Relaxed) == 0 || elt == 0 {
        return (0, 0);
    }
    unsafe {
        let data = *(elt as *const usize);
        if data == 0 {
            return (0, 0);
        }
        #[cfg(target_arch = "aarch64")]
        {
            // The hooked method's frame record: its caller's frame pointer, then the address it returns to.
            let frame = *(data as *const usize);
            if frame == 0 || frame % 8 != 0 {
                return (0, 0);
            }
            (frame as u64, *((frame + 8) as *const usize) as u64)
        }
        #[cfg(target_arch = "x86_64")]
        {
            // The stack just past the address the hooked method returns to, where its caller left its arguments.
            let stack = *((data + 0x20) as *const usize);
            if stack < 8 || stack % 8 != 0 {
                return (0, 0);
            }
            (stack as u64, *((stack - 8) as *const usize) as u64)
        }
        #[cfg(not(any(target_arch = "aarch64", target_arch = "x86_64")))]
        {
            (0, 0)
        }
    }
}

/// The program's objects as the runtime gives them to the hooks, which run where no collection begins.
struct RuntimeHeap;

impl Heap for RuntimeHeap {
    fn size_of(&self, address: u64) -> u64 {
        let info = info_object();
        let mut size = 0usize;
        unsafe {
            let sized: unsafe extern "system" fn(*mut c_void, usize, *mut usize) -> Hresult = method(info, info::GET_OBJECT_SIZE2);
            if sized(info, address as usize, &mut size) != S_OK {
                return 0;
            }
        }
        size as u64
    }

    fn hold(&self, address: u64) -> u64 {
        let info = INFO13.load(Ordering::Relaxed);
        let mut handle = 0usize;
        if info.is_null() {
            return 0;
        }
        unsafe {
            let create: unsafe extern "system" fn(*mut c_void, usize, u32, *mut usize) -> Hresult = method(info, info::CREATE_HANDLE);
            if create(info, address as usize, WEAK_HANDLE, &mut handle) != S_OK {
                return 0;
            }
        }
        handle as u64
    }

    fn held(&self, handle: u64) -> u64 {
        let info = INFO13.load(Ordering::Relaxed);
        let mut object = 0usize;
        if info.is_null() || handle == 0 {
            return 0;
        }
        unsafe {
            let read: unsafe extern "system" fn(*mut c_void, usize, *mut usize) -> Hresult = method(info, info::GET_OBJECT_ID_FROM_HANDLE);
            if read(info, handle as usize, &mut object) != S_OK {
                return 0;
            }
        }
        object as u64
    }

    fn let_go(&self, handle: u64) {
        let info = INFO13.load(Ordering::Relaxed);
        if info.is_null() || handle == 0 {
            return;
        }
        unsafe {
            let destroy: unsafe extern "system" fn(*mut c_void, usize) -> Hresult = method(info, info::DESTROY_HANDLE);
            destroy(info, handle as usize);
        }
    }
}

/// A field's place in an object as the runtime lays it, from the object's start.
#[repr(C)]
#[derive(Clone, Copy)]
struct FieldOffset {
    field: u32,
    offset: u32,
}

#[repr(C)]
#[derive(Clone, Copy)]
struct ArgumentRange {
    start: usize,
    length: u32,
}

/// The most frame records `returned_into` reads up from a call to the open call it runs inside, on arm64 alone.
#[cfg(target_arch = "aarch64")]
const MOST_FRAMES_UP: usize = 64;

/// Where a call returns to in the code of the open call it runs inside (whose frame is `open`): its own return address
/// where that code called it, else, called by code no hook follows (a library's), the address that code returns to there,
/// read up the chain of frame records; its own where the chain leads elsewhere, or where frames are not chained (x64).
fn returned_into(frame: u64, return_address: u64, open: u64) -> u64 {
    #[cfg(target_arch = "aarch64")]
    {
        if frame == 0 || open <= frame {
            return return_address;
        }
        let mut record = frame;
        for _ in 0..MOST_FRAMES_UP {
            // A frame record holds its caller's frame pointer, then the address it returns to in its caller.
            let caller = unsafe { *(record as *const u64) };
            if caller == open {
                return unsafe { *((record + 8) as *const u64) };
            }
            if caller <= record || caller > open || caller % 8 != 0 {
                break;
            }
            record = caller;
        }
        return_address
    }
    #[cfg(not(target_arch = "aarch64"))]
    {
        let _ = (frame, open);
        return_address
    }
}

/// COR_PRF_FUNCTION_ARGUMENT_INFO with room for the ranges a record keeps: their count, their total size, then the ranges.
#[repr(C)]
struct ArgumentInfo {
    count: u32,
    total: u32,
    ranges: [ArgumentRange; calls::MOST_VALUES],
}

/// HRESULT_FROM_WIN32(ERROR_INSUFFICIENT_BUFFER): the room given for a call's ranges is too small, the room needed written.
const INSUFFICIENT_BUFFER: Hresult = 0x8007_007Au32 as i32;

unsafe extern "system" fn enter(client: usize, elt: usize) {
    let Some(calls) = CALLS.get() else { return };
    let Some(slot) = slot_of(calls) else { return };
    let index = client.wrapping_sub(1) as u32;
    let (frame, return_address) = frame_of(elt);
    // Asked once the thread's open calls are settled, so the newest is the call this one runs inside.
    let moment = || Moment { time: platform::ticks(), frame, return_address: returned_into(frame, return_address, calls.threads.open_frame(slot)), thread: os_thread_of(calls, slot) };
    let by_person = || made_by_person(calls, return_address);
    calls.enter(slot, index, platform::coarse_ticks(), frame, moment, |ranges| values_of(calls, index, elt, ranges), by_person, &RuntimeHeap);
}

/// Whether the code a call returns to is the person's own, a method the recorder hooks by its plan that marks no loop's
/// turn; false where the address is not known.
fn made_by_person(calls: &Calls, return_address: u64) -> bool {
    if return_address == 0 {
        return false;
    }
    let (last, persons) = LAST_CALLER.with(Cell::get);
    if last == return_address {
        return persons;
    }
    let info = info_object();
    let mut function_id = 0usize;
    let found = unsafe {
        let found: unsafe extern "system" fn(*mut c_void, *const u8, *mut usize) -> Hresult = method(info, info::GET_FUNCTION_FROM_IP);
        found(info, return_address as *const u8, &mut function_id) == S_OK && function_id != 0
    };
    let persons = found && calls.functions.persons(calls.region, function_id as u64);
    LAST_CALLER.with(|cell| cell.set((return_address, persons)));
    persons
}

/// A recorded call's values as the runtime hands them, their ranges put into `ranges`.
fn values_of(calls: &Calls, index: u32, elt: usize, ranges: &mut [Range; calls::MOST_VALUES]) -> Values {
    let entry = plans::entry(calls.region, index);
    let function_id = calls.region.u64(entry + layout::function::FUNCTION_ID) as usize;
    let info = info_object();
    let count = first_ranges(ranges, |size, arguments| unsafe {
        let read: unsafe extern "system" fn(*mut c_void, usize, usize, *mut usize, *mut u32, *mut u8) -> Hresult = method(info, info::GET_FUNCTION_ENTER3_INFO);
        let mut frame_info = 0usize;
        read(info, function_id, elt, &mut frame_info, size, arguments)
    });
    let hidden = if calls.is_runtime_async(entry) { hidden_of(elt, &ranges[..count], calls.has_this(entry)) } else { None };
    Values { count, hidden }
}

/// A call's first ranges, as many as `ranges` holds, as `ask` reads them of the runtime into the room it is given (its
/// size in, the size needed out): asked with room for those, then, for a call of more values, as the runtime hands none
/// until it has room for every one, with the room it says it needs. How many it put, none where the runtime gave none.
fn first_ranges(ranges: &mut [Range; calls::MOST_VALUES], mut ask: impl FnMut(*mut u32, *mut u8) -> Hresult) -> usize {
    let mut room = ArgumentInfo { count: 0, total: 0, ranges: [ArgumentRange { start: 0, length: 0 }; calls::MOST_VALUES] };
    let given = core::mem::size_of::<ArgumentInfo>() as u32;
    let mut size = given;
    match ask(&mut size, (&raw mut room).cast()) {
        S_OK => return taken(ranges, (&raw const room).cast(), given),
        INSUFFICIENT_BUFFER if size > given => {}
        _ => return 0,
    }
    // Only a recorded call of more values than a record keeps allocates, so the hooks' common path takes no memory.
    let mut more: Vec<u64> = Vec::new();
    if more.try_reserve_exact((size as usize).div_ceil(8)).is_err() {
        return 0;
    }
    more.resize((size as usize).div_ceil(8), 0);
    let given = (more.len() * 8) as u32;
    let mut size = given;
    if ask(&mut size, more.as_mut_ptr().cast()) != S_OK {
        return 0;
    }
    taken(ranges, more.as_ptr().cast(), given)
}

/// Puts the first ranges of the COR_PRF_FUNCTION_ARGUMENT_INFO at `info`, `size` bytes, into `ranges`: how many.
fn taken(ranges: &mut [Range; calls::MOST_VALUES], info: *const u8, size: u32) -> usize {
    let at = core::mem::offset_of!(ArgumentInfo, ranges);
    let room = (size as usize).saturating_sub(at) / core::mem::size_of::<ArgumentRange>();
    let count = (unsafe { (info as *const u32).read_unaligned() } as usize).min(calls::MOST_VALUES).min(room);
    for (i, range) in ranges.iter_mut().take(count).enumerate() {
        let read = unsafe { (info.add(at + i * core::mem::size_of::<ArgumentRange>()) as *const ArgumentRange).read_unaligned() };
        *range = Range { start: read.start as *const u8, length: read.length };
    }
    count
}

/// Where what the runtime hands a hook (its frame's platform data at `data`) holds the call's argument registers: the
/// first's place and how many, and the place of the generic context the runtime reads as it places the call's arguments.
#[cfg(target_arch = "aarch64")]
fn argument_registers(data: usize) -> Option<(usize, usize, usize)> {
    Some((data + 24, 8, data + 240))
}

#[cfg(all(target_arch = "x86_64", unix))]
fn argument_registers(data: usize) -> Option<(usize, usize, usize)> {
    Some((data + 0x78, 6, data + 0x30))
}

#[cfg(all(target_arch = "x86_64", windows))]
fn argument_registers(data: usize) -> Option<(usize, usize, usize)> {
    // The registers' homes, at the stack the hooked method's caller left.
    Some((unsafe { *((data + 0x20) as *const usize) }, 4, data + 0x30))
}

#[cfg(not(any(target_arch = "aarch64", target_arch = "x86_64")))]
fn argument_registers(_data: usize) -> Option<(usize, usize, usize)> {
    None
}

/// The argument the runtime passes a runtime-async method's async variant before its own (a resumption's continuation,
/// null on a call), read where `continuation_at` finds it among the call's registers, and whether that is sure.
fn hidden_of(elt: usize, ranges: &[Range], has_this: bool) -> Option<(u64, bool)> {
    if FRAMES.load(Ordering::Relaxed) == 0 || elt == 0 {
        return None;
    }
    let data = unsafe { *(elt as *const usize) };
    if data == 0 {
        return None;
    }
    let (first, count, context) = argument_registers(data)?;
    let mut registers = [0u64; 8];
    for (i, register) in registers.iter_mut().take(count).enumerate() {
        *register = unsafe { ((first + 8 * i) as *const u64).read_unaligned() };
    }
    // The method's own first argument, after its this, where the runtime placed it in a register.
    let own = ranges.get(has_this as usize).and_then(|range| {
        let at = (range.start as usize).wrapping_sub(first);
        (at % 8 == 0 && at / 8 < count).then_some(at / 8)
    });
    let context = unsafe { (context as *const u64).read_unaligned() };
    let (at, sure) = continuation_at(&registers[..count], own, has_this, context, platform::on_stack)?;
    Some((registers[at], sure))
}

/// Which of a call's argument `registers` holds a runtime-async variant's continuation, and whether that is sure. The
/// runtime passes its hidden arguments before the method's own, in turn: its this, a return buffer (on the thread's
/// stack, where no object lies), the generic context it names (`context`, 0 for none), then the continuation alone.
/// So it is the one register those leave before the method's own first argument (`own`, where seen); None where they
/// leave none, as a thunk's do, and unsure where the method's own argument is not seen in a register.
fn continuation_at(registers: &[u64], own: Option<usize>, has_this: bool, context: u64, on_stack: impl Fn(u64) -> bool) -> Option<(usize, bool)> {
    let end = own.unwrap_or(registers.len()).min(registers.len());
    let mut at = has_this as usize;
    if at < end && on_stack(registers[at]) {
        at += 1;
    }
    if at < end && context != 0 && registers[at] == context {
        at += 1;
    }
    match own {
        Some(own) if at < own => Some((own - 1, at + 1 == own)),
        Some(_) => None,
        None => (at < end).then_some((at, false)),
    }
}

unsafe extern "system" fn leave(client: usize, elt: usize) {
    let Some(calls) = CALLS.get() else { return };
    let Some(slot) = slot_of(calls) else { return };
    let index = client.wrapping_sub(1) as u32;
    let moment = || Moment { time: platform::ticks(), frame: frame_of(elt).0, return_address: 0, thread: os_thread_of(calls, slot) };
    calls.leave(slot, index, moment, || returned_of(calls, index, elt), &RuntimeHeap);
}

/// Where a recorded call's returned value lies, as the runtime hands it; None where it gives none.
fn returned_of(calls: &Calls, index: u32, elt: usize) -> Option<Range> {
    let entry = plans::entry(calls.region, index);
    let function_id = calls.region.u64(entry + layout::function::FUNCTION_ID) as usize;
    let info = info_object();
    let mut range = ArgumentRange { start: 0, length: 0 };
    let mut frame_info = 0usize;
    let returned = unsafe {
        let read: unsafe extern "system" fn(*mut c_void, usize, usize, *mut usize, *mut ArgumentRange) -> Hresult =
            method(info, info::GET_FUNCTION_LEAVE3_INFO);
        read(info, function_id, elt, &mut frame_info, &mut range) == S_OK && range.start != 0
    };
    returned.then_some(Range { start: range.start as *const u8, length: range.length })
}

unsafe extern "system" fn tailcall(client: usize, elt: usize) {
    let Some(calls) = CALLS.get() else { return };
    let Some(slot) = slot_of(calls) else { return };
    let moment = || Moment { time: platform::ticks(), frame: frame_of(elt).0, return_address: 0, thread: os_thread_of(calls, slot) };
    calls.leave(slot, client.wrapping_sub(1) as u32, moment, || None, &RuntimeHeap);
}

fn os_thread_of(calls: &Calls, slot: Slot) -> u32 {
    calls.region.u32(slot.0 + layout::thread::OS_THREAD)
}

/// The runtime asks, as it compiles a method, whether to hook it: only one the debugger planned, its entry the client id.
unsafe extern "system" fn map(function_id: usize, _data: *mut c_void, hook: *mut i32) -> usize {
    unsafe { *hook = 0 };
    let Some(calls) = CALLS.get() else { return function_id };
    let info = info_object();
    let (mut class_id, mut module_id, mut token) = (0usize, 0usize, 0u32);
    let mut base = 0usize;
    let mut name = [0u16; 260];
    let mut name_length = 0u32;
    let mut assembly = 0usize;
    unsafe {
        let described: unsafe extern "system" fn(*mut c_void, usize, *mut usize, *mut usize, *mut u32) -> Hresult = method(info, info::GET_FUNCTION_INFO);
        if described(info, function_id, &mut class_id, &mut module_id, &mut token) != S_OK {
            return function_id;
        }
        let module: unsafe extern "system" fn(*mut c_void, usize, *mut usize, u32, *mut u32, *mut u16, *mut usize) -> Hresult = method(info, info::GET_MODULE_INFO);
        if module(info, module_id, &mut base, name.len() as u32, &mut name_length, name.as_mut_ptr(), &mut assembly) != S_OK {
            return function_id;
        }
    }
    let region = calls.region;
    let Some(planned) = plans::plan_of(region, module_id as u64, base as u64, token) else { return function_id };
    let mut value_size = 0u32;
    let laid: unsafe extern "system" fn(*mut c_void, usize, *mut FieldOffset, u32, *mut u32, *mut u32) -> Hresult = unsafe { method(info, info::GET_CLASS_LAYOUT) };
    if plans::takes_this_value(region, planned.plan) && class_id != 0 {
        let mut fields = 0u32;
        unsafe { laid(info, class_id, core::ptr::null_mut(), 0, &mut fields, &mut value_size) };
    }
    // A state machine's: where its builder lies in it, which its plan names by its field.
    let builder = plans::builder_token(region, planned.plan);
    if builder != 0 && class_id != 0 {
        let mut offsets = [FieldOffset { field: 0, offset: 0 }; 64];
        let (mut count, mut size) = (0u32, 0u32);
        if unsafe { laid(info, class_id, offsets.as_mut_ptr(), offsets.len() as u32, &mut count, &mut size) } == S_OK {
            value_size = offsets.iter().take(count as usize).find(|at| at.field == builder).map_or(0, |at| at.offset);
        }
    }
    let Some(index) = calls.functions.take(region, function_id as u64, token, planned, value_size) else {
        // Its reads would be taken for those of another the method's code is compiled as, whose call lies below it.
        plans::untold(region, planned.plan);
        return function_id;
    };
    unsafe { *hook = 1 };
    index as usize + 1
}

/// The ICorProfilerCallback methods the recorder answers, beside those that do nothing.
mod callback {
    pub const INITIALIZE: usize = 3;
    pub const MODULE_UNLOAD_STARTED: usize = 15;
    pub const JIT_COMPILATION_STARTED: usize = 23;
    pub const THREAD_DESTROYED: usize = 30;
    pub const EXCEPTION_SEARCH_FILTER_ENTER: usize = 57;
    pub const EXCEPTION_SEARCH_FILTER_LEAVE: usize = 58;
    pub const EXCEPTION_UNWIND_FUNCTION_ENTER: usize = 62;
    pub const EXCEPTION_UNWIND_FUNCTION_LEAVE: usize = 63;
    pub const EXCEPTION_CATCHER_ENTER: usize = 66;
    pub const GARBAGE_COLLECTION_STARTED: usize = 73;
    pub const REJIT_COMPILATION_STARTED: usize = 83;
    pub const COUNT: usize = 98;
}

unsafe extern "system" fn initialize(_this: *mut c_void, unknown: *mut c_void) -> Hresult {
    match start(unknown) {
        Some(()) => S_OK,
        None => E_FAIL,
    }
}

/// Takes the region the variables name and hooks the planned methods; None, loading nothing, where any of it fails.
fn start(unknown: *mut c_void) -> Option<()> {
    let name = std::env::var("PASSENGER_RECORDER").ok()?;
    if std::env::var("DOTNET_PROFILER").ok().or_else(|| std::env::var("CORECLR_PROFILER").ok()).as_deref() != Some(&class_text()) {
        return None;
    }
    // The runtime's own code, by a method of what it hands over.
    let runtime = unsafe { **(unknown as *const *const usize) };
    let region = take(&name, std::process::id(), runtime)?;
    for variable in VARIABLES {
        // Before any of the program's code runs, so no thread reads the environment meanwhile.
        unsafe { std::env::remove_var(variable) };
    }
    let mut info: *mut c_void = core::ptr::null_mut();
    unsafe {
        let query: unsafe extern "system" fn(*mut c_void, *const Guid, *mut *mut c_void) -> Hresult = method(unknown, 0);
        if query(unknown, &ICORPROFILERINFO5, &mut info) != S_OK || info.is_null() {
            return None;
        }
    }
    INFO.store(info, Ordering::Relaxed);
    let mut info13: *mut c_void = core::ptr::null_mut();
    unsafe {
        let query: unsafe extern "system" fn(*mut c_void, *const Guid, *mut *mut c_void) -> Hresult = method(unknown, 0);
        if query(unknown, &ICORPROFILERINFO13, &mut info13) == S_OK && !info13.is_null() {
            INFO13.store(info13, Ordering::Relaxed);
        }
    }
    let mut major = 0u16;
    unsafe {
        let runtime: unsafe extern "system" fn(*mut c_void, *mut u16, *mut u32, *mut u16, *mut u16, *mut u16, *mut u16, u32, *mut u32, *mut u16) -> Hresult =
            method(info, info::GET_RUNTIME_INFORMATION);
        runtime(info, core::ptr::null_mut(), core::ptr::null_mut(), &mut major, core::ptr::null_mut(), core::ptr::null_mut(), core::ptr::null_mut(), 0,
            core::ptr::null_mut(), core::ptr::null_mut());
    }
    // The frames the runtime hands its hooks are laid out as these versions lay them.
    let frames = (8..=11).contains(&major);
    FRAMES.store(frames as u32, Ordering::Relaxed);
    let frequency = platform::tick_frequency();
    region.set_u64(header::CLOCK_FREQUENCY, frequency);
    region.set_u64(header::CLOCK_AT_LOAD, platform::ticks());
    region.set_u64(header::WALL_AT_LOAD, platform::wall_microseconds() as u64);
    region.set_u32(header::RUNTIME_MAJOR, major as u32);
    region.set_u32(header::FRAMES_READ, (frames && cfg!(any(target_arch = "aarch64", target_arch = "x86_64"))) as u32);
    CALLS.set(Calls::new(region, platform::coarse_frequency())).ok()?;
    // With no room for them nothing the code reads is handed over, nor where the code would read of the region as if beside it.
    let reads = platform::apart(region.at(0), region.u64(header::SIZE) as usize, runtime) && reads::start(region, major);
    unsafe {
        let mask: unsafe extern "system" fn(*mut c_void, u32, u32) -> Hresult = method(info, info::SET_EVENT_MASK2);
        let watched = MONITOR_ENTERLEAVE | ENABLE_FUNCTION_ARGS | ENABLE_FUNCTION_RETVAL | MONITOR_EXCEPTIONS | MONITOR_THREADS | MONITOR_MODULE_LOADS
            | if !reads { 0 } else if major >= 11 { MONITOR_JIT_COMPILATION | ENABLE_REJIT } else { MONITOR_JIT_COMPILATION };
        if mask(info, watched, HIGH_BASIC_GC) != S_OK {
            return None;
        }
        let mapper: unsafe extern "system" fn(*mut c_void, usize, *mut c_void) -> Hresult = method(info, info::SET_FUNCTION_ID_MAPPER2);
        if mapper(info, map as *const () as usize, core::ptr::null_mut()) != S_OK {
            return None;
        }
        let hooks: unsafe extern "system" fn(*mut c_void, usize, usize, usize) -> Hresult = method(info, info::SET_ENTER_LEAVE_HOOKS3_WITH_INFO);
        if hooks(info, enter as *const () as usize, leave as *const () as usize, tailcall as *const () as usize) != S_OK {
            return None;
        }
    }
    region.add_state(if reads { state::LOADED | state::LOOPS_TWICE } else { state::LOADED });
    Some(())
}

/// The region `name` names, taken for `process` (`claim`), its name let go by the last that opens it; None, unmapped,
/// where it is not taken.
fn take(name: &str, process: u32, runtime: usize) -> Option<Region> {
    let (base, size) = platform::map_region(name, runtime)?;
    let region = unsafe { Region::new(base, size) };
    let Some(last) = claim(region, process) else {
        platform::unmap_region(base, size);
        return None;
    };
    if last {
        platform::let_go(name);
    }
    Some(region)
}

/// Takes a region for `process`, where it is whole and for no other process: Some, saying whether this was the last of
/// those that open it by name (the header's openers), which then lets go of its name; None where it is not taken.
fn claim(region: Region, process: u32) -> Option<bool> {
    let taken = region.is_whole()
        && region.atomic32(header::PROCESS_ID).is_some_and(|owner| {
            owner.compare_exchange(0, process, Ordering::AcqRel, Ordering::Acquire).is_ok() || owner.load(Ordering::Acquire) == process
        });
    let opened = region.atomic32(header::OPENED)?;
    taken.then(|| opened.fetch_add(1, Ordering::AcqRel) + 1 >= region.u32(header::OPENERS))
}

/// The class id as the variable writes it, in braces.
fn class_text() -> String {
    let Guid(a, b, c, d) = CLASS;
    format!("{{{a:08X}-{b:04X}-{c:04X}-{:02X}{:02X}-{:02X}{:02X}{:02X}{:02X}{:02X}{:02X}}}", d[0], d[1], d[2], d[3], d[4], d[5], d[6], d[7])
}

/// A module unloading, a collectible load context's: its plan is let go before another module can load where it lay.
unsafe extern "system" fn module_unloading(_this: *mut c_void, module_id: usize) -> Hresult {
    let Some(calls) = CALLS.get() else { return S_OK };
    let info = info_object();
    let mut base = 0usize;
    let mut name_length = 0u32;
    let mut assembly = 0usize;
    unsafe {
        let module: unsafe extern "system" fn(*mut c_void, usize, *mut usize, u32, *mut u32, *mut u16, *mut usize) -> Hresult = method(info, info::GET_MODULE_INFO);
        if module(info, module_id, &mut base, 0, &mut name_length, core::ptr::null_mut(), &mut assembly) != S_OK {
            base = 0;
        }
    }
    reads::unloaded(module_id);
    plans::unloaded(calls.region, module_id as u64, if base == 0 { u64::MAX } else { base as u64 });
    calls.functions.unloaded(calls.region, module_id as u64);
    S_OK
}

unsafe extern "system" fn thread_destroyed(_this: *mut c_void, thread_id: usize) -> Hresult {
    if let Some(calls) = CALLS.get() {
        calls.threads.let_go(thread_id as u64, &|handle| RuntimeHeap.let_go(handle));
    }
    S_OK
}

unsafe extern "system" fn unwind_enter(_this: *mut c_void, function_id: usize) -> Hresult {
    UNWINDING.with(|cell| {
        let mut entered = cell.get();
        entered.rotate_right(1);
        entered[0] = function_id;
        cell.set(entered);
    });
    thrown_in(function_id);
    S_OK
}

/// The function whose frame an unwind on the thread entered last, no longer one it goes through: left, or it catches there.
fn unwound_from() -> usize {
    UNWINDING.with(|cell| {
        let mut entered = cell.get();
        let last = entered[0];
        entered[0] = 0;
        entered.rotate_left(1);
        cell.set(entered);
        last
    })
}

unsafe extern "system" fn catcher_enter(_this: *mut c_void, _function_id: usize, _object: usize) -> Hresult {
    unwound_from();
    S_OK
}

/// A filter of a frame's asked whether it catches an exception, before anything unwinds.
unsafe extern "system" fn filter_enter(_this: *mut c_void, function_id: usize) -> Hresult {
    thrown_in(function_id);
    filters(true);
    S_OK
}

unsafe extern "system" fn filter_leave(_this: *mut c_void) -> Hresult {
    filters(false);
    S_OK
}

/// Tells what is kept of the calls that a filter runs on the thread, or no more.
fn filters(asked: bool) {
    if let (Some(kept), Some(calls)) = (kept::KEPT.get(), CALLS.get())
        && let Some(slot) = slot_of(calls)
    {
        kept.filters(slot, asked);
    }
}

/// Tells what is kept of the thread's newest call that an exception came to it, where the function is that call's.
fn thrown_in(function_id: usize) {
    if let (Some(kept), Some(calls)) = (kept::KEPT.get(), CALLS.get())
        && calls.functions.hooks(function_id as u64)
        && let Some(slot) = slot_of(calls)
    {
        kept.thrown(slot);
        reads::thrown_through();
    }
}

/// An exception's unwind leaving the frame it entered last, gone: the runtime enters the frame that catches too, which it says
/// and never leaves.
unsafe extern "system" fn unwind_leave(_this: *mut c_void) -> Hresult {
    let function_id = unwound_from() as u64;
    let Some(calls) = CALLS.get() else { return S_OK };
    if function_id == 0 {
        return S_OK;
    }
    let Some(slot) = slot_of(calls) else { return S_OK };
    let region = calls.region;
    let moment = Moment { time: platform::ticks(), frame: 0, return_address: 0, thread: os_thread_of(calls, slot) };
    let matches = |index| region.u64(plans::entry(region, index) + layout::function::FUNCTION_ID) == function_id;
    calls.unwound(slot, moment, matches, || calls.functions.hooks(function_id), &RuntimeHeap);
    S_OK
}

unsafe extern "system" fn collection_started(_this: *mut c_void, _generations: i32, _collected: *const i32, _reason: i32) -> Hresult {
    if let Some(collections) = CALLS.get().and_then(|calls| calls.region.atomic64(header::COLLECTIONS)) {
        collections.fetch_add(1, Ordering::Relaxed);
    }
    S_OK
}

unsafe extern "system" fn nothing(_this: *mut c_void) -> Hresult {
    S_OK
}

unsafe extern "system" fn add_ref(_this: *mut c_void) -> u32 {
    1
}

unsafe extern "system" fn query_callback(this: *mut c_void, iid: *const Guid, out: *mut *mut c_void) -> Hresult {
    let asked = unsafe { *iid };
    let answers = asked == IUNKNOWN || CALLBACKS.contains(&asked);
    unsafe { *out = if answers { this } else { core::ptr::null_mut() } };
    if answers { S_OK } else { E_NOINTERFACE }
}

unsafe extern "system" fn query_factory(this: *mut c_void, iid: *const Guid, out: *mut *mut c_void) -> Hresult {
    let asked = unsafe { *iid };
    let answers = asked == IUNKNOWN || asked == ICLASSFACTORY;
    unsafe { *out = if answers { this } else { core::ptr::null_mut() } };
    if answers { S_OK } else { E_NOINTERFACE }
}

unsafe extern "system" fn create_instance(_this: *mut c_void, _outer: *mut c_void, iid: *const Guid, out: *mut *mut c_void) -> Hresult {
    unsafe { query_callback(&PROFILER as *const Object as *mut c_void, iid, out) }
}

unsafe extern "system" fn lock_server(_this: *mut c_void, _lock: i32) -> Hresult {
    S_OK
}

type Method = unsafe extern "system" fn();

macro_rules! method {
    ($f:expr) => {
        unsafe { core::mem::transmute::<*const (), Method>($f as *const ()) }
    };
}

static CALLBACK_TABLE: [Method; callback::COUNT] = {
    let mut table = [method!(nothing); callback::COUNT];
    table[0] = method!(query_callback);
    table[1] = method!(add_ref);
    table[2] = method!(add_ref);
    table[callback::INITIALIZE] = method!(initialize);
    table[callback::MODULE_UNLOAD_STARTED] = method!(module_unloading);
    table[callback::JIT_COMPILATION_STARTED] = method!(reads::compiling);
    table[callback::REJIT_COMPILATION_STARTED] = method!(reads::compiling_update);
    table[callback::THREAD_DESTROYED] = method!(thread_destroyed);
    table[callback::EXCEPTION_SEARCH_FILTER_ENTER] = method!(filter_enter);
    table[callback::EXCEPTION_SEARCH_FILTER_LEAVE] = method!(filter_leave);
    table[callback::EXCEPTION_UNWIND_FUNCTION_ENTER] = method!(unwind_enter);
    table[callback::EXCEPTION_UNWIND_FUNCTION_LEAVE] = method!(unwind_leave);
    table[callback::EXCEPTION_CATCHER_ENTER] = method!(catcher_enter);
    table[callback::GARBAGE_COLLECTION_STARTED] = method!(collection_started);
    table
};

static FACTORY_TABLE: [Method; 5] = [method!(query_factory), method!(add_ref), method!(add_ref), method!(create_instance), method!(lock_server)];

#[repr(C)]
struct Object {
    table: *const Method,
}

unsafe impl Sync for Object {}

static PROFILER: Object = Object { table: CALLBACK_TABLE.as_ptr() };
static FACTORY: Object = Object { table: FACTORY_TABLE.as_ptr() };

/// The runtime's way in: the factory of the recorder's class, the only class it answers. On Windows it is exported as
/// DllGetClassObject by build.rs, kept out of the import library, as the runtime finds it by that name alone.
#[cfg_attr(not(windows), unsafe(export_name = "DllGetClassObject"))]
#[cfg_attr(windows, unsafe(export_name = "passenger_recorder_class_object"))]
pub unsafe extern "system" fn class_object(class: *const Guid, iid: *const Guid, out: *mut *mut c_void) -> Hresult {
    if class.is_null() || iid.is_null() || out.is_null() {
        return E_FAIL;
    }
    if unsafe { *class } != CLASS {
        unsafe { *out = core::ptr::null_mut() };
        return CLASS_E_CLASSNOTAVAILABLE;
    }
    unsafe { query_factory(&FACTORY as *const Object as *mut c_void, iid, out) }
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn a_region_is_taken_by_one_process_the_last_opener_letting_go_of_its_name() {
        let any = ring::tests::region(1 << 16, 4096);
        any.region.set_u32(header::OPENERS, 2);
        assert_eq!(claim(any.region, 7), Some(false), "the first opener of two lets go of the name");
        assert_eq!(claim(any.region, 8), None, "another process took the region taken");
        assert_eq!(any.region.u32(header::PROCESS_ID), 7, "a refused process was written as the region's");
        assert_eq!(claim(any.region, 7), Some(true), "the second opening lets go of the name");
        let other = ring::tests::region(1 << 16, 4096);
        other.region.set_u32(header::VERSION, layout::VERSION - 1);
        assert_eq!(claim(other.region, 7), None, "a region of another layout was taken");
        assert_eq!(other.region.u32(header::PROCESS_ID), 0, "a region of another layout was written as the process's");
    }

    /// The runtime as GetFunctionEnter3Info answers for a call of `count` values, each one byte at `values`: every range
    /// where the room given holds them all, else none, the room needed written.
    fn runtime(values: &[u8], asked: &core::cell::Cell<u32>) -> impl FnMut(*mut u32, *mut u8) -> Hresult {
        move |size, info| unsafe {
            asked.set(asked.get() + 1);
            let at = core::mem::offset_of!(ArgumentInfo, ranges);
            let needed = (at + values.len().max(1) * core::mem::size_of::<ArgumentRange>()) as u32;
            if *size < needed {
                *size = needed;
                return INSUFFICIENT_BUFFER;
            }
            (info as *mut u32).write_unaligned(values.len() as u32);
            for (i, value) in values.iter().enumerate() {
                let range = ArgumentRange { start: value as *const u8 as usize, length: 1 };
                (info.add(at + i * core::mem::size_of::<ArgumentRange>()) as *mut ArgumentRange).write_unaligned(range);
            }
            S_OK
        }
    }

    #[test]
    fn a_call_of_more_values_than_a_record_keeps_keeps_its_first() {
        for count in [0usize, 5, calls::MOST_VALUES, calls::MOST_VALUES + 1, 20, 300] {
            let values: Vec<u8> = (0..count).map(|i| i as u8).collect();
            let asked = core::cell::Cell::new(0);
            let mut ranges = [Range::NONE; calls::MOST_VALUES];
            let kept = first_ranges(&mut ranges, runtime(&values, &asked));
            assert_eq!(kept, count.min(calls::MOST_VALUES), "a call of {count} values kept {kept} of them");
            for (i, range) in ranges.iter().take(kept).enumerate() {
                assert!(range.start == &values[i] as *const u8 && range.length == 1, "a call of {count} values kept another range as its value {i}");
            }
            assert_eq!(asked.get(), if count > calls::MOST_VALUES { 2 } else { 1 }, "a call of {count} values asked the runtime {} times", asked.get());
        }
        let mut ranges = [Range::NONE; calls::MOST_VALUES];
        assert_eq!(first_ranges(&mut ranges, |_, _| E_FAIL), 0, "a call the runtime refuses kept values");
        assert_eq!(first_ranges(&mut ranges, |_, _| INSUFFICIENT_BUFFER), 0, "a call the runtime asks no more room of kept values");
    }

    #[test]
    #[cfg(target_arch = "aarch64")]
    fn a_call_made_through_code_no_hook_follows_returns_into_the_open_call_its_frames_chain_up_to() {
        // Frame records up a stack, each its caller's frame pointer then where it returns in its caller: the call's own, a
        // library's, another's, then the open call's.
        let mut stack = vec![0u64; 8];
        let base = stack.as_mut_ptr() as u64;
        let record = |i: u64| base + 16 * i;
        stack[0..6].copy_from_slice(&[record(1), 0xA1, record(2), 0xB2, record(3), 0xC3]);
        assert_eq!(returned_into(record(0), 0xA1, record(3)), 0xC3, "a call through two library frames returned elsewhere than into the open call");
        assert_eq!(returned_into(record(2), 0xC3, record(3)), 0xC3, "a call the open call made itself returned elsewhere than its own return address");
        assert_eq!(returned_into(record(0), 0xA1, 0), 0xA1, "a call with no call open returned elsewhere than its own return address");
        stack[2] = 0;
        assert_eq!(returned_into(record(0), 0xA1, record(3)), 0xA1, "a call whose frames chain nowhere returned elsewhere than its own return address");
    }

    /// Calls of runtime-async methods, each the registers its hidden and own arguments take, its own first argument's,
    /// whether it has a this, and where its continuation is read: a thunk's hidden arguments leave none, and one not seen
    /// just before the method's own is never sure.
    #[test]
    fn a_runtime_async_variants_continuation_is_the_register_its_this_return_buffer_and_generic_context_leave_and_a_thunk_has_none() {
        let (context, continuation, this, own) = (0x7F00_1000u64, 0xC0_0000u64, 0xB0_0000u64, 0xA0_0000u64);
        let buffer = 0u64;
        let returned = &buffer as *const u64 as u64;
        let on_stack = |value: u64| value == returned;
        let cases: [(&str, &[u64], Option<usize>, bool, Option<(usize, bool)>); 12] = [
            ("a static method's variant", &[continuation, own], Some(1), false, Some((0, true))),
            ("a static method's variant called", &[0, own], Some(1), false, Some((0, true))),
            ("a static method's thunk", &[own], Some(0), false, None),
            ("a generic static method's thunk, its code shared", &[context, own], Some(1), false, None),
            ("a generic static method's variant, its code shared", &[context, continuation, own], Some(2), false, Some((1, true))),
            ("a static method's thunk returning through a buffer", &[returned, own], Some(1), false, None),
            ("a static method's variant returning through a buffer", &[returned, continuation, own], Some(2), false, Some((1, true))),
            ("an instance method's variant", &[this, continuation, own], Some(2), true, Some((1, true))),
            ("an instance method's thunk", &[this, own], Some(1), true, None),
            ("a generic instance method's variant, its code shared", &[this, context, continuation, own], Some(3), true, Some((2, true))),
            ("a static method's variant of no argument in a register", &[continuation, 0], None, false, Some((0, false))),
            ("a generic static method's variant of no argument in a register", &[context, continuation], None, false, Some((1, false))),
        ];
        for (call, registers, first, has_this, expected) in cases {
            let found = continuation_at(registers, first, has_this, context, on_stack);
            assert_eq!(found, expected, "{call}: its continuation was read from {found:?}, where it lies at {expected:?}");
        }
    }

    /// The platform data a hook is handed for a thunk of a generic static method whose code types share, its generic context
    /// in the first register, where the runtime names it too, and its own first argument in the second; then its variant's,
    /// the continuation between them.
    #[test]
    #[cfg(any(target_arch = "aarch64", all(target_arch = "x86_64", unix)))]
    fn a_shared_generic_methods_thunk_reads_its_generic_context_as_no_continuation() {
        let mut data = [0u64; 40];
        #[cfg(target_arch = "aarch64")]
        let (first, context) = (3usize, 30usize);
        #[cfg(target_arch = "x86_64")]
        let (first, context) = (15usize, 6usize);
        let method = 0x7F00_1000u64;
        (data[first], data[first + 1], data[context]) = (method, 0xA0_0000, method);
        let own = Range { start: (&data[first + 1] as *const u64).cast(), length: 8 };
        let elt = data.as_ptr() as usize;
        FRAMES.store(1, Ordering::Relaxed);
        assert_eq!(hidden_of(&elt as *const usize as usize, &[own], false), None, "the thunk's generic context was read as its continuation");
        (data[first], data[first + 1], data[first + 2]) = (method, 0xC0_0000, 0xA0_0000);
        let own = Range { start: (&data[first + 2] as *const u64).cast(), length: 8 };
        assert_eq!(hidden_of(&elt as *const usize as usize, &[own], false), Some((0xC0_0000, true)), "the variant's continuation was read elsewhere");
    }

    #[test]
    fn the_class_id_reads_as_passenger_gives_it() {
        assert_eq!(class_text(), "{3C2B6F0A-7E21-4D5B-9F4E-2A6C8D1B5E70}");
    }
}
