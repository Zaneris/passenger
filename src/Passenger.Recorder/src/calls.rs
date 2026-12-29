//! A call's record and its return's, as the hooks take them: what the plan says to copy of each value, the method's limit
//! of calls a second, and the thread's open calls kept whether or not it records.

use crate::layout::{NO_POSITION, function, header, holding, plan, plan_flags, record_flags, record_kind, state, thread, value_kind};
use crate::plans::{self, Functions};
use crate::region::Region;
use crate::ring::{Copied, Head, Ring};
use crate::threads::{Closed, Open, Slot, Threads};
use core::sync::atomic::{AtomicU64, Ordering};

/// The most values a record keeps of a call, the rest left out.
pub const MOST_VALUES: usize = 16;

/// Where one of a call's values lies, as the runtime gives it: its start and length.
#[derive(Clone, Copy)]
pub struct Range {
    pub start: *const u8,
    pub length: u32,
}

impl Range {
    pub const NONE: Range = Range { start: core::ptr::null(), length: 0 };
}

/// What a hook knows of the moment beside its values: the time, the frame's address and the call's return address.
#[derive(Clone, Copy)]
pub struct Moment {
    pub time: u64,
    pub frame: u64,
    pub return_address: u64,
    pub thread: u32,
}

/// What a hook read of a call's values into their ranges: how many, and for a runtime-async method the argument the
/// runtime passes before the person's (a resumption's continuation, null on a call) and whether it is surely that, its
/// place among the call's other hidden arguments known.
#[derive(Clone, Copy, Default)]
pub struct Values {
    pub count: usize,
    pub hidden: Option<(u64, bool)>,
}

/// What the hooks ask of the runtime of the program's objects: an object's size, and a weak handle that follows one
/// wherever a collection moves it.
pub trait Heap {
    /// The size of the object at `address`.
    fn size_of(&self, address: u64) -> u64;
    /// A weak handle following the object at `address`; 0 where the runtime gives none.
    fn hold(&self, address: u64) -> u64;
    /// Where the object `handle` follows lies now; 0 once it is collected.
    fn held(&self, handle: u64) -> u64;
    /// Lets go of a handle `hold` gave.
    fn let_go(&self, handle: u64);
}

/// The recorder over its region.
pub struct Calls {
    pub region: Region,
    pub ring: Ring,
    pub threads: Threads,
    pub functions: Functions,
    /// The window of the limit, 2 to the power of this in the coarse clock's ticks: a second or up to twice as long.
    window_shift: u32,
    /// The coarse clock's ticks a second.
    frequency: u64,
    /// The limit as last read (high half) and the calls a window it allows (low half).
    limit: AtomicU64,
}

impl Calls {
    /// The recorder over `region`, a method's limit counted in windows of the coarse clock, `frequency` ticks a second.
    pub fn new(region: Region, frequency: u64) -> Calls {
        let frequency = frequency.max(1);
        Calls {
            region,
            ring: Ring::of(region),
            threads: Threads::of(region),
            functions: Functions::new(),
            window_shift: 64 - (frequency - 1).leading_zeros(),
            frequency,
            limit: AtomicU64::new(0),
        }
    }

    /// The calls a window the header's limit allows; u32::MAX for none.
    fn allowed(&self) -> u32 {
        let limit = self.region.u32(header::LIMIT);
        if limit == 0 {
            return u32::MAX;
        }
        let cached = self.limit.load(Ordering::Relaxed);
        if (cached >> 32) as u32 == limit {
            return cached as u32;
        }
        let allowed = ((limit as u64) << self.window_shift) / self.frequency;
        let allowed = allowed.clamp(1, u32::MAX as u64 - 1) as u32;
        self.limit.store(((limit as u64) << 32) | allowed as u64, Ordering::Relaxed);
        allowed
    }

    /// Whether a call of the function at `entry` made at `now` (the coarse clock's) is recorded, counting it against its
    /// limit.
    fn records(&self, entry: usize, now: u64) -> bool {
        let r = self.region;
        let state = r.state();
        if state & state::RECORDING == 0 {
            return false;
        }
        let window = (now >> self.window_shift) as u32;
        let count = if r.u32(entry + function::WINDOW) != window {
            r.set_u32(entry + function::WINDOW, window);
            1
        } else {
            r.u32(entry + function::IN_WINDOW).saturating_add(1)
        };
        r.set_u32(entry + function::IN_WINDOW, count);
        if count > self.allowed() {
            r.set_u64(entry + function::LEFT_OUT, r.u64(entry + function::LEFT_OUT).wrapping_add(1));
            return false;
        }
        true
    }

    fn collections(&self) -> u32 {
        self.region.u64(header::COLLECTIONS) as u32
    }

    /// The plan of the function at `entry`.
    fn plan_of(&self, entry: usize) -> usize {
        self.region.u64(header::PLANS_OFFSET) as usize + self.region.u32(entry + function::PLAN) as usize
    }

    /// Whether the function at `entry` is a runtime-async method's.
    pub fn is_runtime_async(&self, entry: usize) -> bool {
        self.region.u8(self.plan_of(entry) + plan::FLAGS) & plan_flags::RUNTIME_ASYNC != 0
    }

    /// Whether the function at `entry` has a this, its first value.
    pub fn has_this(&self, entry: usize) -> bool {
        self.region.u8(self.plan_of(entry) + plan::FLAGS) & plan_flags::HAS_THIS != 0
    }

    /// Whether the function at `entry` was compiled with a loop laid twice.
    fn lays_loops_twice(&self, entry: usize) -> bool {
        self.region.u8(self.plan_of(entry) + plan::FLAGS) & plan_flags::LOOPS_TWICE != 0
    }

    /// Whether the function at `entry` is a state machine's MoveNext.
    fn is_state_machine(&self, entry: usize) -> bool {
        self.region.u32(entry + function::FLAGS) as u8 & plan_flags::STATE_MACHINE != 0
    }

    /// Whether the function at `entry` marks a loop's turn, recorded only where the person's own code calls it.
    fn is_turn(&self, entry: usize) -> bool {
        self.region.u32(entry + function::FLAGS) as u8 & plan_flags::TURN != 0
    }

    /// A call of function `index` entered on `slot` at `now` (the coarse clock's), its frame at `frame`; `moment` and
    /// `read`, which puts its values' ranges into those it is given, are asked only for a call recorded (or a state
    /// machine's run begun while recording), as the clock and the runtime's reading of the values are most of what a
    /// recorded call costs beside the runtime's own hooks. A call deeper than the slot holds is left out whole, its return
    /// closing no record, counted once (`Threads::deeper`) and never against its method's limit. A loop's turn is asked
    /// `by_person` while recording, and one the person's code did not make is left out uncounted.
    pub fn enter(
        &self,
        slot: Slot,
        index: u32,
        now: u64,
        frame: u64,
        moment: impl FnOnce() -> Moment,
        read: impl FnOnce(&mut [Range; MOST_VALUES]) -> Values,
        by_person: impl FnOnce() -> bool,
        heap: &dyn Heap,
    ) {
        let r = self.region;
        if self.threads.deeper(slot, frame, &|handle| heap.let_go(handle)) {
            return;
        }
        let entry = plans::entry(r, index);
        if self.is_state_machine(entry) {
            self.threads.settle(slot, frame, &|handle| heap.let_go(handle));
            self.resumed(slot, index, frame, moment, self.threads.depth_now(slot), read, heap);
            return;
        }
        let recorded = if self.is_turn(entry) { r.state() & state::RECORDING != 0 && by_person() && self.records(entry, now) } else { self.records(entry, now) };
        // A call left out adds no depth to what it calls, so it is opened only where its return would close another.
        // One whose loops are laid twice is opened always: the debugger asks which threads run it.
        if !recorded && !self.lays_loops_twice(entry) && self.threads.passes_unopened(slot, index) {
            return;
        }
        self.threads.settle(slot, frame, &|handle| heap.let_go(handle));
        let depth = self.threads.depth_now(slot);
        let position = if recorded { self.last(slot, self.record_call(entry, index, depth, moment(), read, heap)) } else { NO_POSITION };
        let open = Open { position, address: frame, function: index, depth, recorded: position != NO_POSITION, this: 0, holds: holding::NOTHING, held: 0 };
        self.threads.push(slot, open);
    }

    /// Keeps a record's position as the thread's newest, by which what its code reads stands among its calls.
    fn last(&self, slot: Slot, position: u64) -> u64 {
        if position != NO_POSITION {
            self.region.set_u64(slot.0 + thread::LAST, position);
        }
        position
    }

    /// A recorded call's record, its values read by `read` and copied as its plan says: its position, NO_POSITION where
    /// the ring had no room. Kept apart from `enter`, so a call left out takes none of the stack its copies do.
    #[inline(never)]
    fn record_call(&self, entry: usize, index: u32, depth: u16, moment: Moment, read: impl FnOnce(&mut [Range; MOST_VALUES]) -> Values, heap: &dyn Heap) -> u64 {
        let r = self.region;
        let mut read_into = [Range::NONE; MOST_VALUES];
        let values = read(&mut read_into);
        let ranges = &read_into[..values.count.min(MOST_VALUES)];
        let planned = r.u64(header::PLANS_OFFSET) as usize + r.u32(entry + function::PLAN) as usize;
        let count = r.u8(planned + plan::COUNT) as usize;
        // A runtime-async method's resumption is entered with its arguments' places holding what they last held.
        let raw = r.u8(planned + plan::FLAGS) & plan_flags::RUNTIME_ASYNC != 0;
        let object_bytes = r.u32(header::OBJECT_BYTES);
        let value_size = r.u32(entry + function::VALUE_SIZE);
        let mut copied = [Copied::NONE; MOST_VALUES];
        let taken = ranges.len().min(MOST_VALUES);
        for (i, range) in ranges.iter().take(taken).enumerate() {
            let (kind, size) = if i < count && !raw {
                (r.u8(planned + plan::VALUES + 2 * i), r.u8(planned + plan::VALUES + 2 * i + 1) as u32)
            } else {
                (value_kind::BYTES, 0)
            };
            copied[i] = copy(kind, size, value_size, *range, object_bytes, heap);
        }
        let mut flags = 0;
        let mut taken = taken;
        // A runtime-async method's continuation after its own values, its object copied only where it is surely one.
        let hidden = values.hidden.unwrap_or((0, false)).0.to_le_bytes();
        if let Some((value, variant)) = values.hidden.filter(|_| raw && taken + 2 <= MOST_VALUES) {
            flags |= record_flags::HIDDEN | if variant { record_flags::VARIANT } else { 0 };
            copied[taken] = copy(value_kind::BYTES, 0, 0, Range { start: hidden.as_ptr(), length: 8 }, object_bytes, heap);
            taken += 1;
            if variant && value != 0 {
                copied[taken] = copy(value_kind::OBJECT, 0, 0, Range { start: hidden.as_ptr(), length: 8 }, object_bytes, heap);
                taken += 1;
            }
        }
        let head = Head {
            kind: record_kind::CALL,
            depth,
            function: index,
            thread: moment.thread,
            time: moment.time,
            link: moment.return_address,
            frame: moment.frame,
            collections: self.collections(),
            flags,
        };
        self.ring.write(&head, &copied[..taken]).unwrap_or(NO_POSITION)
    }

    /// A state machine's run begun: its object, copied whole as far as twice an object's bytes, and the run opened as no
    /// call, so what it calls stands as deep as the call that started it, holding what finds the object again at its end.
    #[inline(never)]
    fn resumed(
        &self,
        slot: Slot,
        index: u32,
        frame: u64,
        moment: impl FnOnce() -> Moment,
        depth: u16,
        read: impl FnOnce(&mut [Range; MOST_VALUES]) -> Values,
        heap: &dyn Heap,
    ) {
        let r = self.region;
        let mut read_into = [Range::NONE; MOST_VALUES];
        let count = if r.state() & state::RECORDING != 0 { read(&mut read_into).count.min(MOST_VALUES) } else { 0 };
        let ranges = &read_into[..count];
        let machine = match ranges.first() {
            Some(range) if range.length >= 8 && !range.start.is_null() => unsafe { (range.start as *const u64).read_unaligned() },
            _ => 0,
        };
        let mut position = NO_POSITION;
        let (mut holds, mut held) = (holding::NOTHING, 0);
        if r.state() & state::RECORDING != 0 && machine != 0 {
            let moment = moment();
            let copied = [copy(value_kind::OBJECT, 0, 0, ranges[0], 2 * r.u32(header::OBJECT_BYTES), heap)];
            let head = Head {
                kind: record_kind::RESUMED,
                depth,
                function: index,
                thread: moment.thread,
                time: moment.time,
                link: machine,
                frame: moment.frame,
                collections: self.collections(),
                flags: 0,
            };
            position = self.last(slot, self.ring.write(&head, &copied).unwrap_or(NO_POSITION));
            if position != NO_POSITION {
                // A collection during the run moves the object: its address as the run began then holds another's bytes.
                let handle = heap.hold(machine);
                (holds, held) = if handle != 0 { (holding::HANDLE, handle) } else { (holding::COLLECTIONS, r.u64(header::COLLECTIONS)) };
            }
        }
        let open = Open { position, address: frame, function: index, depth, recorded: false, this: machine, holds, held };
        self.threads.push(slot, open);
    }

    /// Where the object of a state machine's run lies as the run ends, by what its open call holds: 0 where that is not
    /// known (a collection began during the run and no handle followed the object) or the object was collected.
    fn machine_now(&self, call: &Open, heap: &dyn Heap) -> u64 {
        match call.holds {
            holding::HANDLE => {
                let now = heap.held(call.held);
                heap.let_go(call.held);
                now
            }
            holding::COLLECTIONS if call.held == self.region.u64(header::COLLECTIONS) => call.this,
            _ => 0,
        }
    }

    /// A state machine's run ended, at an await or done: its object copied again where it lies now (none where that is not
    /// known), and its builder's task where its plan names the builder, whose value a completed run's task holds; the
    /// record names the object where the run began.
    #[inline(never)]
    fn suspended(&self, slot: Slot, call: Open, moment: impl FnOnce() -> Moment, heap: &dyn Heap) {
        let r = self.region;
        let now = self.machine_now(&call, heap);
        if call.position == NO_POSITION || call.this == 0 {
            return;
        }
        let moment = moment();
        let entry = plans::entry(r, call.function);
        let object_bytes = r.u32(header::OBJECT_BYTES);
        let machine = now.to_le_bytes();
        let mut copied = [Copied::NONE; 2];
        let mut count = 0;
        if now != 0 {
            copied[0] = copy(value_kind::OBJECT, 0, 0, Range { start: machine.as_ptr(), length: 8 }, 2 * object_bytes, heap);
            count = 1;
        }
        let builder = r.u32(entry + function::VALUE_SIZE) as u64;
        if now != 0 && builder != 0 && builder + 8 <= heap.size_of(now) {
            let task = unsafe { ((now + builder) as *const u64).read_unaligned() }.to_le_bytes();
            copied[1] = copy(value_kind::OBJECT, 0, 0, Range { start: task.as_ptr(), length: 8 }, object_bytes, heap);
            count = 2;
        }
        let head = Head {
            kind: record_kind::SUSPENDED,
            depth: call.depth,
            function: call.function,
            thread: moment.thread,
            time: moment.time,
            link: call.this,
            frame: call.address,
            collections: self.collections(),
            flags: 0,
        };
        self.last(slot, self.ring.write(&head, &copied[..count]).unwrap_or(NO_POSITION));
    }

    /// A call of function `index` returning on `slot`, recorded where its call was: `moment` and `value`, where its value
    /// lies, asked only then.
    pub fn leave(&self, slot: Slot, index: u32, moment: impl FnOnce() -> Moment, value: impl FnOnce() -> Option<Range>, heap: &dyn Heap) {
        let Closed::Call(call) = self.threads.pop(slot, index, &|handle| heap.let_go(handle)) else {
            return;
        };
        let r = self.region;
        let entry = plans::entry(r, index);
        if self.is_state_machine(entry) {
            self.suspended(slot, call, moment, heap);
            return;
        }
        if call.recorded {
            self.record_return(slot, entry, call, moment, value, heap);
        }
    }

    /// A recorded call's return: `moment`, and its value where the method returns one, as `value` finds it. Kept apart
    /// from `leave`, so the return of a call left out takes none of the stack its copy does.
    #[inline(never)]
    fn record_return(&self, slot: Slot, entry: usize, call: Open, moment: impl FnOnce() -> Moment, value: impl FnOnce() -> Option<Range>, heap: &dyn Heap) {
        let r = self.region;
        let planned = r.u64(header::PLANS_OFFSET) as usize + r.u32(entry + function::PLAN) as usize;
        // A runtime-async method returns its task or, where its awaits suspended it, its value: its bytes alone are kept.
        let kind = if r.u8(planned + plan::FLAGS) & plan_flags::RUNTIME_ASYNC != 0 && r.u8(planned + plan::RETURN) != value_kind::SKIP {
            value_kind::BYTES
        } else {
            r.u8(planned + plan::RETURN)
        };
        let moment = moment();
        let mut copied = [Copied::NONE; 1];
        let values = match if kind == value_kind::SKIP { None } else { value() } {
            Some(range) => {
                copied[0] = copy(kind, r.u8(planned + plan::RETURN_SIZE) as u32, 0, range, r.u32(header::OBJECT_BYTES), heap);
                &copied[..]
            }
            None => &copied[..0],
        };
        self.closed(slot, record_kind::RETURN, call, moment, values);
    }

    /// The newest open call on `slot` left by an exception unwinding its frame, where `matches` says the frame is its, or
    /// a call deeper than the slot holds where the frame's function is one the recorder hooks (`hooked`).
    pub fn unwound(&self, slot: Slot, moment: Moment, matches: impl Fn(u32) -> bool, hooked: impl FnOnce() -> bool, heap: &dyn Heap) {
        if let Closed::Call(call) = self.threads.unwind(slot, matches, hooked) {
            if call.holds == holding::HANDLE {
                heap.let_go(call.held);
            }
            if call.recorded {
                self.closed(slot, record_kind::UNWOUND, call, moment, &[]);
            }
        }
    }

    fn closed(&self, slot: Slot, kind: u8, call: Open, moment: Moment, values: &[Copied]) {
        let head = Head {
            kind,
            depth: call.depth,
            function: call.function,
            thread: moment.thread,
            time: moment.time,
            link: call.position,
            frame: call.address,
            collections: self.collections(),
            flags: 0,
        };
        self.last(slot, self.ring.write(&head, values).unwrap_or(NO_POSITION));
    }
}

/// One value copied as its plan's `kind` says: `size` a pointee's bytes, `value_size` a struct's this.
pub fn copy(kind: u8, size: u32, value_size: u32, range: Range, object_bytes: u32, heap: &dyn Heap) -> Copied {
    let pointer = || if range.length >= 8 && !range.start.is_null() { unsafe { (range.start as *const u64).read_unaligned() } } else { 0 };
    match kind {
        value_kind::BYTES => {
            let length = range.length.min(object_bytes);
            Copied { kind, cut: range.length > length, address: None, source: range.start, length: length as u16 }
        }
        value_kind::OBJECT => {
            let address = pointer();
            if address == 0 {
                return Copied { kind, cut: false, address: Some(0), source: core::ptr::null(), length: 0 };
            }
            let whole = heap.size_of(address);
            let length = whole.min(object_bytes as u64) as u32;
            Copied { kind, cut: whole > length as u64, address: Some(address), source: address as *const u8, length: length as u16 }
        }
        value_kind::POINTEE | value_kind::THIS_VALUE => {
            let address = pointer();
            let wanted = if kind == value_kind::THIS_VALUE { value_size } else { size };
            let length = if address == 0 { 0 } else { wanted.min(object_bytes) };
            Copied { kind, cut: wanted > length, address: Some(address), source: address as *const u8, length: length as u16 }
        }
        _ => Copied { kind: value_kind::SKIP, cut: false, address: None, source: core::ptr::null(), length: 0 },
    }
}

#[cfg(test)]
mod tests {
    use super::*;
    use crate::layout::{aligned, module, plan_flags, record, value};
    use crate::ring::tests::{TestRegion, records, region};

    /// A region whose module 0x7000 plans method 1 (static, an int and a string, returning an int) and method 2 (an
    /// object's method, returning nothing), each hooked, as functions 0 and 1.
    fn planned() -> TestRegion {
        let test = region(1 << 16, 4096);
        let r = test.region;
        let plans = r.u64(header::PLANS_OFFSET) as usize;
        let index = 8usize;
        let first = 16usize;
        r.set_u8(plans + first + plan::FLAGS, plan_flags::RECORDED);
        r.set_u8(plans + first + plan::COUNT, 2);
        r.set_u8(plans + first + plan::RETURN, value_kind::BYTES);
        r.set_u8(plans + first + plan::VALUES, value_kind::BYTES);
        r.set_u8(plans + first + plan::VALUES + 2, value_kind::OBJECT);
        let second = 32usize;
        r.set_u8(plans + second + plan::FLAGS, plan_flags::RECORDED | plan_flags::HAS_THIS);
        r.set_u8(plans + second + plan::COUNT, 1);
        r.set_u8(plans + second + plan::VALUES, value_kind::OBJECT);
        r.set_u32(plans + index, first as u32);
        r.set_u32(plans + index + 4, second as u32);
        let modules = r.u64(header::MODULES_OFFSET) as usize;
        r.set_u64(modules + module::BASE, 0x7000);
        r.set_u32(modules + module::METHODS, 2);
        r.set_u32(modules + module::INDEX, index as u32);
        r.set_u32(header::MODULES_USED, 1);
        for token in [0x0600_0001u32, 0x0600_0002] {
            let planned = plans::plan_of(r, 0xA, 0x7000, token).expect("planned");
            plans::take_function(r, token as u64, token, planned, 0).expect("hooked");
        }
        r.set_u32(header::STATE, state::RECORDING);
        test
    }

    fn at(time: u64) -> Moment {
        Moment { time, frame: 0x1000 - time, return_address: 0xFEED, thread: 42 }
    }

    /// A call of `index` entered at `time`, by both clocks, its frame where `at` places it.
    fn enter(calls: &Calls, slot: Slot, index: u32, time: u64, read: impl FnOnce(&mut [Range; MOST_VALUES]) -> Values, heap: &dyn Heap) {
        calls.enter(slot, index, time, at(time).frame, || at(time), read, || true, heap);
    }

    /// A hook's read of a call's values that finds them in `given`.
    fn given(given: &[Range]) -> impl FnOnce(&mut [Range; MOST_VALUES]) -> Values + '_ {
        move |ranges| {
            ranges[..given.len()].copy_from_slice(given);
            Values { count: given.len(), hidden: None }
        }
    }

    /// The program's heap as a test lays it out: each object's size, and the weak handles taken, each following its object
    /// where the test moves it, None once let go.
    struct TestHeap<'a> {
        sizes: &'a dyn Fn(u64) -> u64,
        gives_handles: bool,
        handles: core::cell::RefCell<Vec<Option<u64>>>,
    }

    impl<'a> TestHeap<'a> {
        fn of(sizes: &'a dyn Fn(u64) -> u64) -> TestHeap<'a> {
            TestHeap { sizes, gives_handles: true, handles: core::cell::RefCell::new(Vec::new()) }
        }

        /// A collection moving the object at `from` to `to`.
        fn moved(&self, from: u64, to: u64) {
            for held in self.handles.borrow_mut().iter_mut().flatten() {
                if *held == from {
                    *held = to;
                }
            }
        }

        fn held_still(&self) -> usize {
            self.handles.borrow().iter().flatten().count()
        }
    }

    impl Heap for TestHeap<'_> {
        fn size_of(&self, address: u64) -> u64 {
            (self.sizes)(address)
        }

        fn hold(&self, address: u64) -> u64 {
            if !self.gives_handles {
                return 0;
            }
            let mut handles = self.handles.borrow_mut();
            handles.push(Some(address));
            handles.len() as u64
        }

        fn held(&self, handle: u64) -> u64 {
            self.handles.borrow()[handle as usize - 1].expect("a handle read after it was let go")
        }

        fn let_go(&self, handle: u64) {
            assert!(self.handles.borrow_mut()[handle as usize - 1].take().is_some(), "a handle let go of twice");
        }
    }

    fn nothing(_: u64) -> u64 {
        0
    }

    #[test]
    fn a_call_and_its_return_are_kept_linked_with_their_values() {
        let test = planned();
        let calls = Calls::new(test.region, 1_000_000_000);
        let slot = calls.threads.take(42, 1).expect("a slot");
        let number = 7i32.to_le_bytes();
        // An object of 24 bytes: its type's pointer, then 16 bytes of fields.
        let object: [u64; 3] = [0xC1A55, 5, 6];
        let reference = (object.as_ptr() as u64).to_le_bytes();
        let ranges = [Range { start: number.as_ptr(), length: 4 }, Range { start: reference.as_ptr(), length: 8 }];
        enter(&calls, slot, 0, 1, given(&ranges), &TestHeap::of(&|_| 24));
        let result = 12i32.to_le_bytes();
        calls.leave(slot, 0, || at(2), || Some(Range { start: result.as_ptr(), length: 4 }), &TestHeap::of(&nothing));
        let read = records(test.region, 0);
        assert_eq!(read.iter().map(|r| r.1).collect::<Vec<_>>(), [record_kind::CALL, record_kind::RETURN]);
        let ring_at = test.region.u64(header::RING_OFFSET) as usize;
        let call = ring_at + read[0].0 as usize;
        let back = ring_at + read[1].0 as usize;
        assert_eq!(test.region.u64(back + record::LINK), read[0].0, "the return names its call");
        assert_eq!(test.region.u64(call + record::LINK), 0xFEED);
        let first = call + record::HEADER_SIZE;
        assert_eq!(test.region.u32(first + value::HEADER_SIZE), 7);
        let second = first + 8;
        assert_eq!(test.region.u64(second + value::HEADER_SIZE), object.as_ptr() as u64);
        assert_eq!(test.region.u16(second + value::LENGTH), 24);
        assert_eq!(test.region.u64(second + value::HEADER_SIZE + 8), 0xC1A55, "the object's type");
        assert_eq!(test.region.u32(back + record::HEADER_SIZE + value::HEADER_SIZE), 12);
    }

    /// A region planned as `planned` does, with a third method, MoveNext, planned as a state machine whose builder is field
    /// 0x04000002, at offset 16 of its object, hooked as function 2.
    fn planned_machine() -> (TestRegion, u32) {
        let test = planned();
        let r = test.region;
        // A third method, MoveNext, planned as a state machine whose builder is field 0x04000002, at offset 16 of its object.
        let plans = r.u64(header::PLANS_OFFSET) as usize;
        let third = 64usize;
        r.set_u8(plans + third + plan::FLAGS, plan_flags::RECORDED | plan_flags::HAS_THIS | plan_flags::STATE_MACHINE);
        r.set_u8(plans + third + plan::COUNT, 1);
        r.set_u8(plans + third + plan::VALUES, value_kind::OBJECT);
        r.set_u32(plans + third + plan::VALUES + 2, 0x0400_0002);
        let modules = r.u64(header::MODULES_OFFSET) as usize;
        r.set_u32(modules + module::METHODS, 3);
        r.set_u32(plans + 8 + 8, third as u32);
        let planned = plans::plan_of(r, 0xA, 0x7000, 0x0600_0003).expect("planned");
        assert_eq!(plans::builder_token(r, planned.plan), 0x0400_0002);
        let index = plans::take_function(r, 3, 0x0600_0003, planned, 16).expect("hooked");
        (test, index)
    }

    #[test]
    fn a_state_machines_run_is_no_call_and_leaves_with_its_object_and_its_task() {
        let (test, index) = planned_machine();
        let r = test.region;
        let calls = Calls::new(r, 1_000_000_000);
        let slot = calls.threads.take(42, 1).expect("a slot");
        let task: [u64; 3] = [0x7A5C, 1, 5];
        let machine: [u64; 4] = [0x5EA7, 0xFFFF_FFFE, task.as_ptr() as u64, 4];
        let this = (machine.as_ptr() as u64).to_le_bytes();
        let sizes = |address: u64| if address == machine.as_ptr() as u64 { 32 } else { 24 };
        let heap = TestHeap::of(&sizes);
        enter(&calls, slot, 0, 1, given(&[Range { start: 1i32.to_le_bytes().as_ptr(), length: 4 }, Range { start: 0u64.to_le_bytes().as_ptr(), length: 8 }]), &heap);
        enter(&calls, slot, index, 2, given(&[Range { start: this.as_ptr(), length: 8 }]), &heap);
        assert_eq!(calls.threads.depth_now(slot), 1, "a run adds no depth");
        calls.leave(slot, index, || at(3), || None, &heap);
        assert_eq!(heap.held_still(), 0, "the run's handle was held on past its end");
        let read = records(r, 0);
        assert_eq!(read.iter().map(|record| record.1).collect::<Vec<_>>(), [record_kind::CALL, record_kind::RESUMED, record_kind::SUSPENDED]);
        let ring_at = r.u64(header::RING_OFFSET) as usize;
        let left = ring_at + read[2].0 as usize;
        assert_eq!(r.u64(left + record::LINK), machine.as_ptr() as u64);
        assert_eq!(r.u8(left + record::VALUES), 2);
        let second = left + record::HEADER_SIZE + aligned(value::HEADER_SIZE + 8 + 32);
        assert_eq!(r.u64(second + value::HEADER_SIZE), task.as_ptr() as u64, "the builder's task");
        assert_eq!(r.u64(second + value::HEADER_SIZE + 8 + 16), 5, "its value");
    }

    #[test]
    fn a_method_past_its_limit_leaves_its_calls_out_and_counts_them() {
        let test = planned();
        test.region.set_u32(header::LIMIT, 3);
        let calls = Calls::new(test.region, 1_000_000_000);
        let slot = calls.threads.take(42, 1).expect("a slot");
        let this = [0u8; 8];
        let ranges = [Range { start: this.as_ptr(), length: 8 }];
        let (read, timed, returned) = (core::cell::Cell::new(0), core::cell::Cell::new(0), core::cell::Cell::new(0));
        for i in 0..10 {
            let reading = given(&ranges);
            let moment = || { timed.set(timed.get() + 1); at(10 + i) };
            calls.enter(slot, 1, 10 + i, at(10 + i).frame, moment, |ranges| { read.set(read.get() + 1); reading(ranges) }, || true, &TestHeap::of(&nothing));
            calls.leave(slot, 1, || { returned.set(returned.get() + 1); at(11 + i) }, || None, &TestHeap::of(&nothing));
        }
        let entry = plans::entry(test.region, 1);
        assert_eq!(test.region.u64(entry + function::LEFT_OUT), 7);
        assert_eq!((read.get(), timed.get(), returned.get()), (3, 3, 3), "a call past the limit had its values or its time read, costing what a recorded one does");
        assert_eq!(records(test.region, 0).len(), 6, "three calls and their returns");
        assert_eq!(calls.threads.depth_now(slot), 0, "every call closed, recorded or not");
    }

    #[test]
    fn a_loops_turn_is_recorded_only_where_the_persons_code_made_it_and_one_made_elsewhere_counts_nothing() {
        let test = planned();
        let r = test.region;
        r.set_u32(header::LIMIT, 2);
        // Method 1 marks a loop's turn: Thread.Sleep, say.
        let second = r.u64(header::PLANS_OFFSET) as usize + 32;
        r.set_u8(second + plan::FLAGS, plan_flags::RECORDED | plan_flags::HAS_THIS | plan_flags::TURN);
        r.set_u32(plans::entry(r, 1) + function::FLAGS, r.u8(second + plan::FLAGS) as u32);
        let calls = Calls::new(r, 1_000_000_000);
        let slot = calls.threads.take(42, 1).expect("a slot");
        let this = [0u8; 8];
        let ranges = [Range { start: this.as_ptr(), length: 8 }];
        let heap = TestHeap::of(&nothing);
        let asked = core::cell::Cell::new(0);
        let asked = &asked;
        let by = |person: bool| move || { asked.set(asked.get() + 1); person };
        let at_time = |time: u64| at(time);
        // Made by other code (the runtime's own sleep, say) three times, then by the person's twice.
        for (time, person) in [(1u64, false), (3, false), (5, false), (7, true), (9, true)] {
            calls.enter(slot, 1, time, at_time(time).frame, || at_time(time), given(&ranges), by(person), &heap);
            assert_eq!(r.u32(slot.0 + thread::DEPTH), person as u32, "a turn the person's code did not make was opened, or one it made was not");
            calls.leave(slot, 1, || at_time(time + 1), || None, &heap);
        }
        assert_eq!(records(r, 0).iter().map(|record| record.1).collect::<Vec<_>>(), [record_kind::CALL, record_kind::RETURN, record_kind::CALL, record_kind::RETURN]);
        assert_eq!(r.u64(plans::entry(r, 1) + function::LEFT_OUT), 0, "a turn the person's code did not make was counted against its method's limit");
        // While not recording, whose code made it is never asked.
        r.set_u32(header::STATE, 0);
        let before = asked.get();
        calls.enter(slot, 1, 11, at_time(11).frame, || at_time(11), given(&ranges), by(true), &heap);
        calls.leave(slot, 1, || at_time(12), || None, &heap);
        assert_eq!(asked.get(), before, "whose code made a turn was asked while not recording");
        // A method no turn asks nothing.
        r.set_u32(header::STATE, state::RECORDING);
        calls.enter(slot, 0, 13, at_time(13).frame, || at_time(13), given(&ranges), by(false), &heap);
        assert_eq!((asked.get(), r.u32(slot.0 + thread::DEPTH)), (before, 1), "a call of the person's own method asked whose code made it, or was left out");
    }

    #[test]
    fn a_call_left_out_opens_nothing_but_inside_a_call_of_its_own_method_whose_return_it_would_close() {
        let test = planned();
        let r = test.region;
        r.set_u32(header::LIMIT, 1);
        let calls = Calls::new(r, 1_000_000_000);
        let slot = calls.threads.take(42, 1).expect("a slot");
        let this = [0u8; 8];
        let ranges = [Range { start: this.as_ptr(), length: 8 }];
        let heap = TestHeap::of(&nothing);
        let open = || r.u32(slot.0 + thread::DEPTH);
        enter(&calls, slot, 0, 1, given(&ranges), &heap);
        enter(&calls, slot, 1, 2, given(&ranges), &heap);
        calls.leave(slot, 1, || at(3), || None, &heap);
        enter(&calls, slot, 1, 4, given(&ranges), &heap);
        assert_eq!(open(), 1, "a call left out, with no call of its method open, was opened");
        calls.leave(slot, 1, || at(5), || None, &heap);
        enter(&calls, slot, 0, 6, given(&ranges), &heap);
        assert_eq!(open(), 2, "a call left out inside a recorded call of its method was not opened, so its return would close that one");
        calls.leave(slot, 0, || at(7), || None, &heap);
        calls.leave(slot, 0, || at(8), || None, &heap);
        let read = records(r, 0);
        assert_eq!(read.iter().map(|record| record.1).collect::<Vec<_>>(), [record_kind::CALL, record_kind::CALL, record_kind::RETURN, record_kind::RETURN]);
        let ring_at = r.u64(header::RING_OFFSET) as usize;
        assert_eq!(r.u64(ring_at + read[3].0 as usize + record::LINK), read[0].0, "the last return closed another call than the recorded one");
        assert_eq!(r.u64(ring_at + read[3].0 as usize + record::TIME), 8, "the recorded call closed as its inner call, left out, returned");
        assert_eq!(open(), 0);
    }

    #[test]
    fn a_call_deeper_than_its_thread_is_followed_is_left_out_whole_counted_once_and_never_against_its_limit() {
        let (test, machine) = planned_machine();
        let r = test.region;
        r.set_u32(header::LIMIT, 5);
        let calls = Calls::new(r, 1_000_000_000);
        let slot = calls.threads.take(42, 1).expect("a slot");
        let this = [0u8; 8];
        let ranges = [Range { start: this.as_ptr(), length: 8 }];
        let heap = TestHeap::of(&|_| 24);
        // A recursion of 1 seven calls deep, a state machine's run inside it, on a thread whose slot holds four.
        for time in 1..=7 {
            enter(&calls, slot, 1, time, given(&ranges), &heap);
        }
        enter(&calls, slot, machine, 8, given(&ranges), &heap);
        assert_eq!(r.u64(header::LEFT_OUT_DEEP), 4, "the calls deeper than the slot holds, each counted once");
        assert_eq!(heap.held_still(), 0, "a run deeper than the slot holds took a handle");
        calls.leave(slot, machine, || at(9), || None, &heap);
        for time in 10..=16 {
            calls.leave(slot, 1, || at(time), || None, &heap);
        }
        // Five calls a window: the four recorded and this one, the deeper ones never counted against the limit.
        enter(&calls, slot, 1, 17, given(&ranges), &heap);
        calls.leave(slot, 1, || at(18), || None, &heap);
        assert_eq!(r.u64(plans::entry(r, 1) + function::LEFT_OUT), 0, "a call deeper than the slot holds was counted as past its method's limit");
        let ring_at = r.u64(header::RING_OFFSET) as usize;
        let read = records(r, 0);
        let shown: Vec<(u8, u16)> = read.iter().map(|record| (record.1, r.u16(ring_at + record.0 as usize + record::DEPTH))).collect();
        let (call, back) = (record_kind::CALL, record_kind::RETURN);
        assert_eq!(
            shown,
            [(call, 0), (call, 1), (call, 2), (call, 3), (back, 3), (back, 2), (back, 1), (back, 0), (call, 0), (back, 0)],
            "a call deeper than the slot holds was recorded, or a return closed another call than its own"
        );
        for (i, returned) in [(3, 4), (2, 5), (1, 6), (0, 7), (8, 9)] {
            assert_eq!(r.u64(ring_at + read[returned].0 as usize + record::LINK), read[i].0, "a return linked to another call than its own");
        }
    }

    #[test]
    fn a_call_inside_a_recorded_one_says_its_depth_and_an_unwind_closes_it() {
        let test = planned();
        let calls = Calls::new(test.region, 1_000_000_000);
        let slot = calls.threads.take(42, 1).expect("a slot");
        let this = [0u8; 8];
        let ranges = [Range { start: this.as_ptr(), length: 8 }];
        let heap = TestHeap::of(&nothing);
        enter(&calls, slot, 1, 1, given(&ranges), &heap);
        enter(&calls, slot, 1, 2, given(&ranges), &heap);
        calls.unwound(slot, at(3), |function| function == 1, || true, &heap);
        calls.unwound(slot, at(4), |function| function == 1, || true, &heap);
        let read = records(test.region, 0);
        let ring_at = test.region.u64(header::RING_OFFSET) as usize;
        let depths: Vec<u16> = read.iter().map(|r| test.region.u16(ring_at + r.0 as usize + record::DEPTH)).collect();
        assert_eq!(read.iter().map(|r| r.1).collect::<Vec<_>>(), [record_kind::CALL, record_kind::CALL, record_kind::UNWOUND, record_kind::UNWOUND]);
        assert_eq!(depths, [0, 1, 1, 0]);
    }

    #[test]
    fn a_call_after_calls_left_unheard_says_the_depth_they_left() {
        let test = planned();
        let r = test.region;
        let calls = Calls::new(r, 1_000_000_000);
        let slot = calls.threads.take(42, 1).expect("a slot");
        let this = [0u8; 8];
        let ranges = [Range { start: this.as_ptr(), length: 8 }];
        let heap = TestHeap::of(&nothing);
        // 1's calls at 0x8000 and 0x7000 suspend, leaving no return; 1 is called again from 0's frame, where the first lay.
        for (time, frame) in [(1u64, 0x9000u64), (2, 0x8000), (3, 0x7000), (4, 0x8000)] {
            let index = if time == 1 { 0 } else { 1 };
            calls.enter(slot, index, time, frame, || Moment { frame, ..at(time) }, given(&ranges), || true, &heap);
        }
        let ring_at = r.u64(header::RING_OFFSET) as usize;
        let depths: Vec<u16> = records(r, 0).iter().map(|record| r.u16(ring_at + record.0 as usize + record::DEPTH)).collect();
        assert_eq!(depths, [0, 1, 2, 1], "a call after calls left unheard was recorded as deep as it would have run inside them");
    }

    #[test]
    fn a_state_machine_a_collection_moves_during_its_run_is_read_where_it_lies_at_the_runs_end() {
        let (test, index) = planned_machine();
        let r = test.region;
        let task: [u64; 3] = [0x7A5C, 1, 9];
        let began: [u64; 4] = [0x5EA7, 0, 0, 4];
        // Where the collection put it, run to completion: its state -2, its builder's task set.
        let moved: [u64; 4] = [0x5EA7, 0xFFFF_FFFE, task.as_ptr() as u64, 4];
        let (from, to) = (began.as_ptr() as u64, moved.as_ptr() as u64);
        let collected = core::cell::Cell::new(false);
        let sizes = |address: u64| {
            assert!(!(collected.get() && address == from), "the object was read where the run began, after a collection moved it");
            if address == from || address == to { 32 } else { 24 }
        };
        for gives_handles in [true, false] {
            collected.set(false);
            let heap = TestHeap { gives_handles, ..TestHeap::of(&sizes) };
            let calls = Calls::new(r, 1_000_000_000);
            let slot = calls.threads.take(42, 1).expect("a slot");
            let start = r.u64(header::HEAD);
            let this = from.to_le_bytes();
            enter(&calls, slot, index, 2, given(&[Range { start: this.as_ptr(), length: 8 }]), &heap);
            collected.set(true);
            heap.moved(from, to);
            if let Some(collections) = r.atomic64(header::COLLECTIONS) {
                collections.fetch_add(1, Ordering::Relaxed);
            }
            calls.leave(slot, index, || at(3), || None, &heap);
            let read = records(r, start);
            assert_eq!(read.iter().map(|record| record.1).collect::<Vec<_>>(), [record_kind::RESUMED, record_kind::SUSPENDED]);
            let left = r.u64(header::RING_OFFSET) as usize + read[1].0 as usize;
            assert_eq!(r.u64(left + record::LINK), from, "the run's end names its object where the run began");
            if gives_handles {
                assert_eq!(r.u8(left + record::VALUES), 2);
                assert_eq!(r.u64(left + record::HEADER_SIZE + value::HEADER_SIZE), to, "the object's copy says where it lies now");
                let second = left + record::HEADER_SIZE + aligned(value::HEADER_SIZE + 8 + 32);
                assert_eq!(r.u64(second + value::HEADER_SIZE + 8 + 16), 9, "the completed run's task's value");
                assert_eq!(heap.held_still(), 0, "the run's handle was held on past its end");
            } else {
                assert_eq!(r.u8(left + record::VALUES), 0, "without a handle, a run a collection began during keeps no copy");
            }
            calls.threads.let_go(1, &|handle| heap.let_go(handle));
        }
    }
}
