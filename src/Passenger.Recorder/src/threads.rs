//! Each thread's open calls, in a slot of the region the thread takes as it first calls a hooked method: what a return
//! or an unwind closes, how many recorded calls a call runs inside, and, for the debugger at a stop, every thread's open
//! calls however long ago they began. A slot is the thread's alone; only taking one is shared.

use crate::layout::{frame, header, holding, thread};
use crate::region::{Plain, Region};
use core::sync::atomic::Ordering;

/// A thread's slot, by its offset in the region.
#[derive(Clone, Copy, PartialEq, Eq, Debug)]
pub struct Slot(pub usize);

/// An open call as its slot holds it.
#[derive(Clone, Copy, PartialEq, Eq, Debug)]
pub struct Open {
    pub position: u64,
    pub address: u64,
    pub function: u32,
    pub depth: u16,
    pub recorded: bool,
    /// A state machine's MoveNext's object as its run began, which its record names; 0 for any other call.
    pub this: u64,
    /// What finds that object again at the run's end (a collection may move it meanwhile), as `held` says: a weak handle
    /// it holds, the collections begun as it began, or nothing.
    pub holds: u8,
    pub held: u64,
}

/// An open call as the region lays it, read and written whole.
#[repr(C)]
#[derive(Clone, Copy, Default)]
struct Frame {
    position: u64,
    address: u64,
    function: u32,
    depth: u16,
    recorded: u8,
    holds: u8,
    this: u64,
    held: u64,
}

// Integers alone, with no padding: every bit pattern is a Frame.
unsafe impl Plain for Frame {}

const _: () = assert!(
    core::mem::size_of::<Frame>() == frame::SIZE
        && core::mem::offset_of!(Frame, position) == frame::POSITION
        && core::mem::offset_of!(Frame, address) == frame::ADDRESS
        && core::mem::offset_of!(Frame, function) == frame::FUNCTION
        && core::mem::offset_of!(Frame, depth) == frame::DEPTH
        && core::mem::offset_of!(Frame, recorded) == frame::RECORDED
        && core::mem::offset_of!(Frame, holds) == frame::HOLDS
        && core::mem::offset_of!(Frame, this) == frame::THIS
        && core::mem::offset_of!(Frame, held) == frame::HELD
);

/// How many open calls a return looks through, the newest first, for its own: those above it left unheard.
const UNHEARD_REACH: u32 = 8;

/// What a return or an unwind found: the call it closes, if its slot held it.
pub enum Closed {
    Call(Open),
    /// One deeper than the slot holds.
    Deep,
    None,
}

#[derive(Clone, Copy)]
pub struct Threads {
    region: Region,
    offset: usize,
    capacity: u32,
    frames: u32,
}

impl Threads {
    pub fn of(region: Region) -> Threads {
        Threads {
            region,
            offset: region.u64(header::THREADS_OFFSET) as usize,
            capacity: region.u32(header::THREADS_CAPACITY),
            frames: region.u32(header::FRAMES_PER_THREAD),
        }
    }

    fn slot_size(&self) -> usize {
        thread::HEADER_SIZE + self.frames as usize * frame::SIZE
    }

    /// Takes a free slot for a thread; None where every slot is taken.
    pub fn take(&self, os_thread: u32, thread_id: u64) -> Option<Slot> {
        for index in 0..self.capacity {
            let slot = self.offset + index as usize * self.slot_size();
            let taken = self.region.atomic32(slot + thread::TAKEN)?;
            if taken.compare_exchange(0, 1, Ordering::Acquire, Ordering::Relaxed).is_ok() {
                self.region.set_u32(slot + thread::OS_THREAD, os_thread);
                self.region.set_u32(slot + thread::DEPTH, 0);
                self.region.set_u32(slot + thread::DEEPER, 0);
                self.region.set_u64(slot + thread::THREAD_ID, thread_id);
                if let Some(used) = self.region.atomic32(header::THREADS_USED) {
                    used.fetch_max(index + 1, Ordering::Relaxed);
                }
                return Some(Slot(slot));
            }
        }
        None
    }

    /// Frees the slot of the runtime's thread `thread_id`, which has ended, giving `let_go` the handles its open calls held.
    pub fn let_go(&self, thread_id: u64, let_go: &dyn Fn(u64)) {
        let used = self.region.u32(header::THREADS_USED).min(self.capacity);
        for index in 0..used {
            let slot = self.offset + index as usize * self.slot_size();
            if self.region.u64(slot + thread::THREAD_ID) == thread_id && self.region.u32(slot + thread::TAKEN) == 1 {
                self.let_go_of(Slot(slot), 0, self.region.u32(slot + thread::DEPTH), let_go);
                self.region.set_u32(slot + thread::DEPTH, 0);
                self.region.set_u32(slot + thread::DEEPER, 0);
                self.region.set_u64(slot + thread::THREAD_ID, 0);
                if let Some(taken) = self.region.atomic32(slot + thread::TAKEN) {
                    taken.store(0, Ordering::Release);
                }
            }
        }
    }

    fn frame_at(&self, slot: Slot, index: u32) -> usize {
        slot.0 + thread::HEADER_SIZE + index as usize * frame::SIZE
    }

    fn read(&self, at: usize) -> Open {
        let read: Frame = self.region.read(at);
        Open {
            position: read.position,
            address: read.address,
            function: read.function,
            depth: read.depth,
            recorded: read.recorded != 0,
            this: read.this,
            holds: read.holds,
            held: read.held,
        }
    }

    /// Gives `let_go` the handles of the open calls at `from` to `to` on `slot`, which go unclosed: a frame holds a handle
    /// only while its call is open, so none outlives the thread that took it.
    fn let_go_of(&self, slot: Slot, from: u32, to: u32, let_go: &dyn Fn(u64)) {
        for index in from..to.min(self.frames) {
            let at = self.frame_at(slot, index);
            if self.region.u8(at + frame::HOLDS) == holding::HANDLE {
                let_go(self.region.u64(at + frame::HELD));
                self.region.set_u8(at + frame::HOLDS, holding::NOTHING);
            }
        }
    }

    /// Reads the open call at `at` for its closer, who takes what it holds: the frame holds nothing after.
    fn take_open(&self, at: usize) -> Open {
        let open = self.read(at);
        self.region.set_u8(at + frame::HOLDS, holding::NOTHING);
        open
    }

    /// The frame of the newest call open on the thread, recorded or not (a state machine's run among them); 0 for none.
    pub fn open_frame(&self, slot: Slot) -> u64 {
        let depth = self.region.u32(slot.0 + thread::DEPTH);
        if depth == 0 {
            return 0;
        }
        self.region.u64(self.frame_at(slot, depth - 1) + frame::ADDRESS)
    }

    /// How many recorded calls a call made now on the thread runs inside.
    pub fn depth_now(&self, slot: Slot) -> u16 {
        let depth = self.region.u32(slot.0 + thread::DEPTH);
        if depth == 0 {
            return 0;
        }
        let top = self.frame_at(slot, depth - 1);
        self.region.u16(top + frame::DEPTH).saturating_add((self.region.u8(top + frame::RECORDED) != 0) as u16)
    }

    /// Readies `slot` for a call whose frame is at `address` (0 where not known): calls whose frames lie no higher on the
    /// stack than the new one's have left it unheard (a runtime-async method suspending leaves with no return), so they are
    /// let go, as are calls deeper than the slot holds where the first of them lay no higher, their handles to `let_go`.
    pub fn settle(&self, slot: Slot, address: u64, let_go: &dyn Fn(u64)) {
        if address == 0 {
            return;
        }
        let r = self.region;
        let from = r.u64(slot.0 + thread::DEEPER_FRAME);
        if r.u32(slot.0 + thread::DEEPER) != 0 && from != 0 && from <= address {
            r.set_u32(slot.0 + thread::DEEPER, 0);
        }
        let open = r.u32(slot.0 + thread::DEPTH);
        let mut depth = open;
        while depth > 0 && r.u32(slot.0 + thread::DEEPER) == 0 {
            let below = r.u64(self.frame_at(slot, depth - 1) + frame::ADDRESS);
            if below == 0 || below > address {
                break;
            }
            depth -= 1;
        }
        if depth < open {
            self.let_go_of(slot, depth, open, let_go);
            r.set_u32(slot.0 + thread::DEPTH, depth);
        }
    }

    /// Whether a call made now on `slot`, its frame at `address`, lies deeper than the slot holds once settled for it
    /// (`settle`, its handles to `let_go`): counted then until it returns or is unwound, opened nowhere, and counted once
    /// among the calls left out (`LEFT_OUT_DEEP`).
    #[inline]
    pub fn deeper(&self, slot: Slot, address: u64, let_go: &dyn Fn(u64)) -> bool {
        self.region.u32(slot.0 + thread::DEPTH) >= self.frames && self.deeper_once_settled(slot, address, let_go)
    }

    /// `deeper` where the slot was full as the call was made, kept off the hooks' own path.
    #[cold]
    #[inline(never)]
    fn deeper_once_settled(&self, slot: Slot, address: u64, let_go: &dyn Fn(u64)) -> bool {
        self.settle(slot, address, let_go);
        if self.region.u32(slot.0 + thread::DEPTH) < self.frames {
            return false;
        }
        let deeper = self.region.u32(slot.0 + thread::DEEPER);
        if deeper == 0 {
            self.region.set_u64(slot.0 + thread::DEEPER_FRAME, address);
        }
        self.region.set_u32(slot.0 + thread::DEEPER, deeper.saturating_add(1));
        if let Some(deep) = self.region.atomic64(header::LEFT_OUT_DEEP) {
            deep.fetch_add(1, Ordering::Relaxed);
        }
        true
    }

    /// Opens a call on `slot`, settled for it, where `deeper` found it room; false, opening nothing, where it holds no more.
    pub fn push(&self, slot: Slot, open: Open) -> bool {
        let depth = self.region.u32(slot.0 + thread::DEPTH);
        if depth >= self.frames {
            return false;
        }
        let at = self.frame_at(slot, depth);
        let r = self.region;
        let written = Frame {
            position: open.position,
            address: open.address,
            function: open.function,
            depth: open.depth,
            recorded: open.recorded as u8,
            holds: open.holds,
            this: open.this,
            held: open.held,
        };
        r.write(at, written);
        r.set_u32(slot.0 + thread::DEPTH, depth + 1);
        true
    }

    /// Closes the newest open call of `function`: the newest of all, or one of the few below it whose returns were never
    /// heard (those above it go with it, their handles to `let_go`); a call deeper than the slot holds first.
    pub fn pop(&self, slot: Slot, function: u32, let_go: &dyn Fn(u64)) -> Closed {
        let deeper = self.region.u32(slot.0 + thread::DEEPER);
        if deeper > 0 {
            self.region.set_u32(slot.0 + thread::DEEPER, deeper - 1);
            return Closed::Deep;
        }
        let depth = self.region.u32(slot.0 + thread::DEPTH);
        for below in 0..depth.min(UNHEARD_REACH) {
            let index = depth - 1 - below;
            let at = self.frame_at(slot, index);
            if self.region.u32(at + frame::FUNCTION) == function {
                if below > 0 {
                    self.let_go_of(slot, index + 1, depth, let_go);
                }
                self.region.set_u32(slot.0 + thread::DEPTH, index);
                return Closed::Call(self.take_open(at));
            }
        }
        Closed::None
    }

    /// Whether a call of `function` may go unopened on `slot`, which `deeper` found room for (so it counts no deeper call a
    /// return would take), its return and its unwind closing nothing: no open call of `function`, nor of another a method's own code is
    /// compiled as, lies where a return (`pop`), an unwind or a read (kept.rs, which tells them by the method) looks.
    pub fn passes_unopened(&self, slot: Slot, function: u32) -> bool {
        let depth = self.region.u32(slot.0 + thread::DEPTH);
        let plan = |index| self.region.u32(crate::plans::entry(self.region, index) + crate::layout::function::PLAN);
        let mine = plan(function);
        (0..depth.min(UNHEARD_REACH)).all(|below| {
            let open = self.region.u32(self.frame_at(slot, depth - 1 - below) + frame::FUNCTION);
            open != function && plan(open) != mine
        })
    }

    /// Closes the newest open call where the runtime has unwound the frame of a function `matches` says is its: an unwind
    /// passes every frame, hooked or not, so only the newest open call can be the one. Where calls deeper than the slot
    /// holds are open, the frame is one of them where its function is one the recorder hooks (`hooked`), every call of
    /// which was counted there.
    pub fn unwind(&self, slot: Slot, matches: impl Fn(u32) -> bool, hooked: impl FnOnce() -> bool) -> Closed {
        let deeper = self.region.u32(slot.0 + thread::DEEPER);
        if deeper > 0 {
            if !hooked() {
                return Closed::None;
            }
            self.region.set_u32(slot.0 + thread::DEEPER, deeper - 1);
            return Closed::Deep;
        }
        let depth = self.region.u32(slot.0 + thread::DEPTH);
        if depth == 0 {
            return Closed::None;
        }
        let at = self.frame_at(slot, depth - 1);
        if matches(self.region.u32(at + frame::FUNCTION)) {
            self.region.set_u32(slot.0 + thread::DEPTH, depth - 1);
            return Closed::Call(self.take_open(at));
        }
        Closed::None
    }
}

#[cfg(test)]
mod tests {
    use super::*;
    use crate::ring::tests::region;

    fn open(function: u32, depth: u16, recorded: bool) -> Open {
        Open { position: function as u64 * 100, address: 0, function, depth, recorded, this: 0, holds: 0, held: 0 }
    }

    #[test]
    fn a_return_closes_its_call_and_those_left_above_it() {
        let test = region(1 << 14, 4096);
        let threads = Threads::of(test.region);
        let slot = threads.take(11, 1).expect("a slot");
        assert!(threads.push(slot, open(1, 0, true)));
        assert!(threads.push(slot, open(2, 1, false)));
        assert!(threads.push(slot, open(3, 1, true)));
        assert_eq!(threads.depth_now(slot), 2);
        // 3's return was never heard (a tail call, say): 2's return closes both.
        match threads.pop(slot, 2, &|_| {}) {
            Closed::Call(call) => assert_eq!(call.function, 2),
            _ => panic!("2 was open"),
        }
        assert_eq!(threads.depth_now(slot), 1);
        assert!(matches!(threads.pop(slot, 9, &|_| {}), Closed::None));
    }

    /// Three functions, two of them a generic method compiled for two types: a call of either left unopened above one of the other would
    /// have its reads taken for that one's.
    #[test]
    fn a_call_left_out_is_opened_above_one_of_its_method_for_other_types() {
        let test = region(1 << 14, 4096);
        let threads = Threads::of(test.region);
        for (function, plan) in [(1, 64), (2, 128), (3, 128)] {
            test.region.set_u32(crate::plans::entry(test.region, function) + crate::layout::function::PLAN, plan);
        }
        let slot = threads.take(11, 1).expect("a slot");
        assert!(threads.push(slot, open(2, 0, true)));
        assert!(threads.passes_unopened(slot, 1));
        assert!(!threads.passes_unopened(slot, 2), "a call above one of its own method is left unopened");
        assert!(!threads.passes_unopened(slot, 3), "a call above one of its method for another type is left unopened");
    }

    #[test]
    fn calls_deeper_than_a_slot_holds_are_counted_and_closed_first() {
        let test = region(1 << 14, 4096);
        let threads = Threads::of(test.region);
        let slot = threads.take(11, 1).expect("a slot");
        for depth in 0..4 {
            assert!(!threads.deeper(slot, 0, &|_| {}));
            assert!(threads.push(slot, open(5, depth, true)));
        }
        assert!(threads.deeper(slot, 0, &|_| {}));
        assert!(!threads.push(slot, open(5, 4, true)), "a call was opened past the slot's last frame");
        assert!(matches!(threads.pop(slot, 5, &|_| {}), Closed::Deep));
        assert!(matches!(threads.pop(slot, 5, &|_| {}), Closed::Call(call) if call.depth == 3));
    }

    #[test]
    fn a_call_whose_frame_lies_no_higher_than_a_new_ones_was_left_unheard() {
        let test = region(1 << 14, 4096);
        let threads = Threads::of(test.region);
        let slot = threads.take(11, 1).expect("a slot");
        let at = |function: u32, address: u64| Open { position: 0, address, function, depth: 0, recorded: true, this: 0, holds: 0, held: 0 };
        assert!(threads.push(slot, at(1, 0x9000)));
        assert!(threads.push(slot, at(2, 0x8000)));
        assert!(threads.push(slot, at(3, 0x7000)));
        // 2 and 3 suspended, leaving no return; 4 is called from 1 where 2 stood.
        threads.settle(slot, 0x8000, &|_| {});
        assert_eq!(threads.depth_now(slot), 1, "a call after calls left unheard ran inside them");
        assert!(threads.push(slot, at(4, 0x8000)));
        assert!(matches!(threads.pop(slot, 4, &|_| {}), Closed::Call(call) if call.function == 4));
        assert!(matches!(threads.pop(slot, 1, &|_| {}), Closed::Call(call) if call.function == 1));
        assert!(matches!(threads.pop(slot, 1, &|_| {}), Closed::None));
    }

    #[test]
    fn an_unwind_through_calls_deeper_than_a_slot_holds_counts_them_down_by_the_hooked_frames_it_leaves() {
        let test = region(1 << 14, 4096);
        let threads = Threads::of(test.region);
        let slot = threads.take(11, 1).expect("a slot");
        for depth in 0..4 {
            assert!(threads.push(slot, open(5, depth, true)));
        }
        for _ in 0..3 {
            assert!(threads.deeper(slot, 0, &|_| {}));
        }
        // The thrower's frames above the hooked calls, unhooked, close nothing; each hooked one closes a deeper call.
        assert!(matches!(threads.unwind(slot, |function| function == 5, || false), Closed::None));
        for _ in 0..3 {
            assert!(matches!(threads.unwind(slot, |function| function == 5, || true), Closed::Deep));
        }
        assert!(matches!(threads.unwind(slot, |function| function == 5, || true), Closed::Call(call) if call.depth == 3));
        assert_eq!(threads.depth_now(slot), 3, "the calls after the unwind stand as deep as the frame it stopped at");
    }

    #[test]
    fn calls_deeper_than_a_slot_holds_left_unheard_are_let_go_where_a_call_lies_no_lower_than_the_first() {
        let test = region(1 << 14, 4096);
        let threads = Threads::of(test.region);
        let slot = threads.take(11, 1).expect("a slot");
        let at = |function: u32, address: u64| Open { position: 0, address, function, depth: 0, recorded: true, this: 0, holds: 0, held: 0 };
        for (i, address) in [0x9000, 0x8000, 0x7000, 0x6000].into_iter().enumerate() {
            assert!(threads.push(slot, at(i as u32, address)));
        }
        assert!(threads.deeper(slot, 0x5000, &|_| {}));
        assert!(threads.deeper(slot, 0x4000, &|_| {}));
        // Deeper than the first deeper call, a call is one of them.
        assert!(threads.deeper(slot, 0x3000, &|_| {}), "a call inside those deeper than the slot holds was given room");
        assert!(matches!(threads.pop(slot, 6, &|_| {}), Closed::Deep));
        // All three left unheard (suspended), a call made where the slot's last lay lets them go, and it.
        assert!(!threads.deeper(slot, 0x6000, &|_| {}), "calls deeper than the slot holds, left unheard, kept the slot full");
        threads.settle(slot, 0x6000, &|_| {});
        assert!(threads.push(slot, at(7, 0x6000)));
        assert!(matches!(threads.pop(slot, 7, &|_| {}), Closed::Call(call) if call.function == 7));
        assert!(matches!(threads.pop(slot, 2, &|_| {}), Closed::Call(call) if call.function == 2));
    }

    #[test]
    fn an_ended_threads_slot_is_taken_again() {
        let test = region(1 << 14, 4096);
        let threads = Threads::of(test.region);
        let slots: Vec<Slot> = (0..4).map(|i| threads.take(i, i as u64 + 1).expect("a slot")).collect();
        assert!(threads.take(9, 9).is_none());
        threads.let_go(2, &|_| {});
        assert_eq!(threads.take(9, 9), Some(slots[1]));
    }

    #[test]
    fn a_handle_a_frame_holds_is_let_go_once_by_its_closer_as_its_call_goes_unheard_or_as_its_thread_ends() {
        let test = region(1 << 14, 4096);
        let threads = Threads::of(test.region);
        let slot = threads.take(11, 1).expect("a slot");
        let let_go = core::cell::RefCell::new(Vec::new());
        let gone = |handle: u64| let_go.borrow_mut().push(handle);
        let held = |function: u32, handle: u64| Open { holds: holding::HANDLE, held: handle, ..open(function, 0, false) };
        assert!(threads.push(slot, open(1, 0, true)));
        assert!(threads.push(slot, held(2, 0xA0)));
        assert!(threads.push(slot, held(3, 0xB0)));
        // 3 closed by its return: its closer takes its handle, and its frame taken again lets go of nothing.
        assert!(matches!(threads.pop(slot, 3, &gone), Closed::Call(call) if call.holds == holding::HANDLE && call.held == 0xB0));
        assert!(threads.push(slot, open(4, 1, true)));
        assert!(let_go.borrow().is_empty(), "a handle its closer took was let go of again");
        // 1's return closes 2 and 4 unheard: 2's handle is let go of as it goes.
        assert!(matches!(threads.pop(slot, 1, &gone), Closed::Call(call) if call.function == 1));
        assert_eq!(*let_go.borrow(), [0xA0], "the handle of a call left unheard");
        // A thread ending with runs open lets go of their handles, and its slot taken again holds none of them.
        assert!(threads.push(slot, open(5, 0, true)));
        assert!(threads.push(slot, held(6, 0xC0)));
        assert!(threads.push(slot, held(7, 0xD0)));
        threads.let_go(1, &gone);
        assert_eq!(*let_go.borrow(), [0xA0, 0xC0, 0xD0], "the handles of the open runs of a thread that ended");
        let again = threads.take(12, 2).expect("the slot again");
        assert!(threads.push(again, held(8, 0xE0)));
        assert!(matches!(threads.pop(again, 8, &gone), Closed::Call(call) if call.held == 0xE0));
        threads.let_go(2, &gone);
        assert_eq!(let_go.borrow().len(), 3, "a handle let go of twice, or one its closer took");
    }
}
