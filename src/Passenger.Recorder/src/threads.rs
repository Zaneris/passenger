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

    /// Frees the slot of the runtime's thread `thread_id`, which has ended.
    pub fn let_go(&self, thread_id: u64) {
        let used = self.region.u32(header::THREADS_USED).min(self.capacity);
        for index in 0..used {
            let slot = self.offset + index as usize * self.slot_size();
            if self.region.u64(slot + thread::THREAD_ID) == thread_id && self.region.u32(slot + thread::TAKEN) == 1 {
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

    /// Reads the open call at `at` for its closer, who takes what it holds: the frame holds nothing after.
    fn take_open(&self, at: usize) -> Open {
        let open = self.read(at);
        self.region.set_u8(at + frame::HOLDS, holding::NOTHING);
        open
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
    /// let go, as are calls deeper than the slot holds where the first of them lay no higher.
    pub fn settle(&self, slot: Slot, address: u64) {
        if address == 0 {
            return;
        }
        let r = self.region;
        let from = r.u64(slot.0 + thread::DEEPER_FRAME);
        if r.u32(slot.0 + thread::DEEPER) != 0 && from != 0 && from <= address {
            r.set_u32(slot.0 + thread::DEEPER, 0);
        }
        let mut depth = r.u32(slot.0 + thread::DEPTH);
        while depth > 0 && r.u32(slot.0 + thread::DEEPER) == 0 {
            let below = r.u64(self.frame_at(slot, depth - 1) + frame::ADDRESS);
            if below == 0 || below > address {
                break;
            }
            depth -= 1;
        }
        r.set_u32(slot.0 + thread::DEPTH, depth);
    }

    /// Counts a call deeper than `slot` holds, whose frame is at `address`, until it returns or is unwound.
    fn go_deeper(&self, slot: Slot, address: u64) {
        let deeper = self.region.u32(slot.0 + thread::DEEPER);
        if deeper == 0 {
            self.region.set_u64(slot.0 + thread::DEEPER_FRAME, address);
        }
        self.region.set_u32(slot.0 + thread::DEEPER, deeper.saturating_add(1));
    }

    /// Opens a call on `slot`, settled for it; false, counting it deeper, where the slot holds no more. A handle the frame
    /// it takes held still, its call left unheard, is given to `let_go`.
    pub fn push(&self, slot: Slot, open: Open, let_go: &dyn Fn(u64)) -> bool {
        let depth = self.region.u32(slot.0 + thread::DEPTH);
        if depth >= self.frames {
            self.go_deeper(slot, open.address);
            return false;
        }
        let at = self.frame_at(slot, depth);
        let r = self.region;
        if r.u8(at + frame::HOLDS) == holding::HANDLE {
            let_go(r.u64(at + frame::HELD));
        }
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
    /// heard (those above it go with it); a call deeper than the slot holds first.
    pub fn pop(&self, slot: Slot, function: u32) -> Closed {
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
                self.region.set_u32(slot.0 + thread::DEPTH, index);
                return Closed::Call(self.take_open(at));
            }
        }
        Closed::None
    }

    /// Whether a call of `function` may go unopened on `slot`, its return and its unwind closing nothing: no open call of
    /// `function` lies where a return (`pop`) or an unwind looks, nor any call deeper than the slot holds, whose count a
    /// return would take.
    pub fn passes_unopened(&self, slot: Slot, function: u32) -> bool {
        if self.region.u32(slot.0 + thread::DEEPER) != 0 {
            return false;
        }
        let depth = self.region.u32(slot.0 + thread::DEPTH);
        (0..depth.min(UNHEARD_REACH)).all(|below| self.region.u32(self.frame_at(slot, depth - 1 - below) + frame::FUNCTION) != function)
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
        assert!(threads.push(slot, open(1, 0, true), &|_| {}));
        assert!(threads.push(slot, open(2, 1, false), &|_| {}));
        assert!(threads.push(slot, open(3, 1, true), &|_| {}));
        assert_eq!(threads.depth_now(slot), 2);
        // 3's return was never heard (a tail call, say): 2's return closes both.
        match threads.pop(slot, 2) {
            Closed::Call(call) => assert_eq!(call.function, 2),
            _ => panic!("2 was open"),
        }
        assert_eq!(threads.depth_now(slot), 1);
        assert!(matches!(threads.pop(slot, 9), Closed::None));
    }

    #[test]
    fn calls_deeper_than_a_slot_holds_are_counted_and_closed_first() {
        let test = region(1 << 14, 4096);
        let threads = Threads::of(test.region);
        let slot = threads.take(11, 1).expect("a slot");
        for depth in 0..4 {
            assert!(threads.push(slot, open(5, depth, true), &|_| {}));
        }
        assert!(!threads.push(slot, open(5, 4, true), &|_| {}));
        assert!(matches!(threads.pop(slot, 5), Closed::Deep));
        assert!(matches!(threads.pop(slot, 5), Closed::Call(call) if call.depth == 3));
    }

    #[test]
    fn a_call_whose_frame_lies_no_higher_than_a_new_ones_was_left_unheard() {
        let test = region(1 << 14, 4096);
        let threads = Threads::of(test.region);
        let slot = threads.take(11, 1).expect("a slot");
        let at = |function: u32, address: u64| Open { position: 0, address, function, depth: 0, recorded: true, this: 0, holds: 0, held: 0 };
        assert!(threads.push(slot, at(1, 0x9000), &|_| {}));
        assert!(threads.push(slot, at(2, 0x8000), &|_| {}));
        assert!(threads.push(slot, at(3, 0x7000), &|_| {}));
        // 2 and 3 suspended, leaving no return; 4 is called from 1 where 2 stood.
        threads.settle(slot, 0x8000);
        assert_eq!(threads.depth_now(slot), 1, "a call after calls left unheard ran inside them");
        assert!(threads.push(slot, at(4, 0x8000), &|_| {}));
        assert!(matches!(threads.pop(slot, 4), Closed::Call(call) if call.function == 4));
        assert!(matches!(threads.pop(slot, 1), Closed::Call(call) if call.function == 1));
        assert!(matches!(threads.pop(slot, 1), Closed::None));
    }

    #[test]
    fn an_unwind_through_calls_deeper_than_a_slot_holds_counts_them_down_by_the_hooked_frames_it_leaves() {
        let test = region(1 << 14, 4096);
        let threads = Threads::of(test.region);
        let slot = threads.take(11, 1).expect("a slot");
        for depth in 0..4 {
            assert!(threads.push(slot, open(5, depth, true), &|_| {}));
        }
        for _ in 0..3 {
            assert!(!threads.push(slot, open(5, 4, true), &|_| {}));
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
            assert!(threads.push(slot, at(i as u32, address), &|_| {}));
        }
        assert!(!threads.push(slot, at(4, 0x5000), &|_| {}));
        assert!(!threads.push(slot, at(5, 0x4000), &|_| {}));
        // Deeper than the first deeper call, a call is one of them.
        threads.settle(slot, 0x3000);
        assert!(!threads.push(slot, at(6, 0x3000), &|_| {}), "a call inside those deeper than the slot holds was opened");
        assert!(matches!(threads.pop(slot, 6), Closed::Deep));
        // All three left unheard (suspended), a call made where the slot's last lay lets them go, and it.
        threads.settle(slot, 0x6000);
        assert!(threads.push(slot, at(7, 0x6000), &|_| {}), "calls deeper than the slot holds, left unheard, kept the slot full");
        assert!(matches!(threads.pop(slot, 7), Closed::Call(call) if call.function == 7));
        assert!(matches!(threads.pop(slot, 2), Closed::Call(call) if call.function == 2));
    }

    #[test]
    fn an_ended_threads_slot_is_taken_again() {
        let test = region(1 << 14, 4096);
        let threads = Threads::of(test.region);
        let slots: Vec<Slot> = (0..4).map(|i| threads.take(i, i as u64 + 1).expect("a slot")).collect();
        assert!(threads.take(9, 9).is_none());
        threads.let_go(2);
        assert_eq!(threads.take(9, 9), Some(slots[1]));
    }

    #[test]
    fn a_handle_a_frame_holds_is_let_go_once_by_its_closer_or_as_the_frame_is_taken_again() {
        let test = region(1 << 14, 4096);
        let threads = Threads::of(test.region);
        let slot = threads.take(11, 1).expect("a slot");
        let let_go = core::cell::RefCell::new(Vec::new());
        let gone = |handle: u64| let_go.borrow_mut().push(handle);
        let held = |function: u32, handle: u64| Open { holds: holding::HANDLE, held: handle, ..open(function, 0, false) };
        assert!(threads.push(slot, open(1, 0, true), &gone));
        assert!(threads.push(slot, held(2, 0xA0), &gone));
        assert!(threads.push(slot, held(3, 0xB0), &gone));
        // 3 closed by its return: its closer takes its handle, and its frame taken again lets go of nothing.
        assert!(matches!(threads.pop(slot, 3), Closed::Call(call) if call.holds == holding::HANDLE && call.held == 0xB0));
        assert!(threads.push(slot, open(4, 1, true), &gone));
        assert!(let_go.borrow().is_empty(), "a handle its closer took was let go of again");
        // 1's return closes 2 and 4 unheard: 2's handle is let go of as its frame is taken again.
        assert!(matches!(threads.pop(slot, 1), Closed::Call(call) if call.function == 1));
        assert!(threads.push(slot, open(5, 0, true), &gone));
        assert!(threads.push(slot, open(6, 1, true), &gone));
        assert_eq!(*let_go.borrow(), [0xA0], "the handle of a call left unheard");
    }
}
