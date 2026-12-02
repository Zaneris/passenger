//! Each thread's open calls, in a slot of the region the thread takes as it first calls a hooked method: what a return
//! or an unwind closes, how many recorded calls a call runs inside, and, for the debugger at a stop, every thread's open
//! calls however long ago they began. A slot is the thread's alone; only taking one is shared.

use crate::layout::{frame, header, thread};
use crate::region::Region;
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
    /// A state machine's MoveNext's object, which its record names; 0 for any other call.
    pub this: u64,
}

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
        let r = self.region;
        Open {
            position: r.u64(at + frame::POSITION),
            address: r.u64(at + frame::ADDRESS),
            function: r.u32(at + frame::FUNCTION),
            depth: r.u16(at + frame::DEPTH),
            recorded: r.u8(at + frame::RECORDED) != 0,
            this: r.u64(at + frame::THIS),
        }
    }

    /// How many recorded calls a call made now on the thread runs inside.
    pub fn depth_now(&self, slot: Slot) -> u16 {
        let depth = self.region.u32(slot.0 + thread::DEPTH);
        if depth == 0 {
            return 0;
        }
        let top = self.read(self.frame_at(slot, depth - 1));
        top.depth.saturating_add(top.recorded as u16)
    }

    /// Opens a call; false where it is deeper than the slot holds, which the thread then counts until it returns. Calls
    /// whose frames lie no higher on the stack than the new one's have left it unheard (a runtime-async method suspending
    /// leaves with no return) and are let go first.
    pub fn push(&self, slot: Slot, open: Open) -> bool {
        let mut depth = self.region.u32(slot.0 + thread::DEPTH);
        if open.address != 0 {
            while depth > 0 && self.region.u32(slot.0 + thread::DEEPER) == 0 {
                let below = self.read(self.frame_at(slot, depth - 1));
                if below.address == 0 || below.address > open.address {
                    break;
                }
                depth -= 1;
            }
            self.region.set_u32(slot.0 + thread::DEPTH, depth);
        }
        if depth >= self.frames {
            self.region.set_u32(slot.0 + thread::DEEPER, self.region.u32(slot.0 + thread::DEEPER).saturating_add(1));
            return false;
        }
        let at = self.frame_at(slot, depth);
        let r = self.region;
        r.set_u64(at + frame::POSITION, open.position);
        r.set_u64(at + frame::ADDRESS, open.address);
        r.set_u32(at + frame::FUNCTION, open.function);
        r.set_u16(at + frame::DEPTH, open.depth);
        r.set_u8(at + frame::RECORDED, open.recorded as u8);
        r.set_u64(at + frame::THIS, open.this);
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
        for below in 0..depth.min(8) {
            let index = depth - 1 - below;
            let open = self.read(self.frame_at(slot, index));
            if open.function == function {
                self.region.set_u32(slot.0 + thread::DEPTH, index);
                return Closed::Call(open);
            }
        }
        Closed::None
    }

    /// Closes the newest open call where the runtime unwinds the frame of `function`, matched by whom it calls: an
    /// unwind passes every frame, hooked or not, so only the newest open call can be the one.
    pub fn unwind(&self, slot: Slot, matches: impl Fn(u32) -> bool) -> Closed {
        let deeper = self.region.u32(slot.0 + thread::DEEPER);
        if deeper > 0 {
            return Closed::None;
        }
        let depth = self.region.u32(slot.0 + thread::DEPTH);
        if depth == 0 {
            return Closed::None;
        }
        let open = self.read(self.frame_at(slot, depth - 1));
        if matches(open.function) {
            self.region.set_u32(slot.0 + thread::DEPTH, depth - 1);
            return Closed::Call(open);
        }
        Closed::None
    }
}

#[cfg(test)]
mod tests {
    use super::*;
    use crate::ring::tests::region;

    fn open(function: u32, depth: u16, recorded: bool) -> Open {
        Open { position: function as u64 * 100, address: 0, function, depth, recorded, this: 0 }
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
            assert!(threads.push(slot, open(5, depth, true)));
        }
        assert!(!threads.push(slot, open(5, 4, true)));
        assert!(matches!(threads.pop(slot, 5), Closed::Deep));
        assert!(matches!(threads.pop(slot, 5), Closed::Call(call) if call.depth == 3));
    }

    #[test]
    fn a_call_whose_frame_lies_no_higher_than_a_new_ones_was_left_unheard() {
        let test = region(1 << 14, 4096);
        let threads = Threads::of(test.region);
        let slot = threads.take(11, 1).expect("a slot");
        let at = |function: u32, address: u64| Open { position: 0, address, function, depth: 0, recorded: true, this: 0 };
        assert!(threads.push(slot, at(1, 0x9000)));
        assert!(threads.push(slot, at(2, 0x8000)));
        assert!(threads.push(slot, at(3, 0x7000)));
        // 2 and 3 suspended, leaving no return; 4 is called from 1 where 2 stood.
        assert!(threads.push(slot, at(4, 0x8000)));
        assert!(matches!(threads.pop(slot, 4), Closed::Call(call) if call.function == 4));
        assert!(matches!(threads.pop(slot, 1), Closed::Call(call) if call.function == 1));
        assert!(matches!(threads.pop(slot, 1), Closed::None));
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
}
