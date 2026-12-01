//! A call's record and its return's, as the hooks take them: what the plan says to copy of each value, the method's limit
//! of calls a second, the chosen code where only it records, and the thread's open calls kept whether or not it records.

use crate::layout::{NO_POSITION, function, header, plan, plan_flags, record_kind, state, value_kind};
use crate::plans;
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

/// What a hook knows of the moment beside its values: the time, the frame's address and the call's return address.
#[derive(Clone, Copy)]
pub struct Moment {
    pub time: u64,
    pub frame: u64,
    pub return_address: u64,
    pub thread: u32,
}

/// The recorder over its region.
pub struct Calls {
    pub region: Region,
    pub ring: Ring,
    pub threads: Threads,
    /// The window of the limit, 2 to the power of this in ticks: a second or up to twice as long.
    window_shift: u32,
    frequency: u64,
    /// The limit as last read (high half) and the calls a window it allows (low half).
    limit: AtomicU64,
}

impl Calls {
    pub fn new(region: Region, frequency: u64) -> Calls {
        let frequency = frequency.max(1);
        Calls {
            region,
            ring: Ring::of(region),
            threads: Threads::of(region),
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

    /// Whether a call of the function at `entry` is recorded now, counting it against its limit.
    fn records(&self, entry: usize, time: u64) -> bool {
        let r = self.region;
        let state = r.state();
        if state & state::RECORDING == 0 || state & state::ONLY_CHOSEN != 0 && r.u32(entry + function::FLAGS) & plan_flags::CHOSEN as u32 == 0 {
            return false;
        }
        let window = (time >> self.window_shift) as u32;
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
        r.set_u64(entry + function::RECORDED, r.u64(entry + function::RECORDED).wrapping_add(1));
        true
    }

    fn collections(&self) -> u32 {
        self.region.u64(header::COLLECTIONS) as u32
    }

    /// A call of function `index` entered on `slot`, its values where `ranges` says; `size_of` gives an object's size.
    pub fn enter(&self, slot: Slot, index: u32, moment: Moment, ranges: &[Range], size_of: &dyn Fn(u64) -> u64) {
        let r = self.region;
        let entry = plans::entry(r, index);
        let depth = self.threads.depth_now(slot);
        let mut position = NO_POSITION;
        if self.records(entry, moment.time) {
            let planned = r.u64(header::PLANS_OFFSET) as usize + r.u32(entry + function::PLAN) as usize;
            let count = r.u8(planned + plan::COUNT) as usize;
            let object_bytes = r.u32(header::OBJECT_BYTES);
            let value_size = r.u32(entry + function::VALUE_SIZE);
            let mut copied = [Copied::NONE; MOST_VALUES];
            let taken = ranges.len().min(MOST_VALUES);
            for (i, range) in ranges.iter().take(taken).enumerate() {
                let (kind, size) = if i < count {
                    (r.u8(planned + plan::VALUES + 2 * i), r.u8(planned + plan::VALUES + 2 * i + 1) as u32)
                } else {
                    (value_kind::BYTES, 0)
                };
                copied[i] = copy(kind, size, value_size, *range, object_bytes, size_of);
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
            };
            position = self.ring.write(&head, &copied[..taken]).unwrap_or(NO_POSITION);
        }
        let open = Open { position, address: moment.frame, function: index, depth, recorded: position != NO_POSITION };
        if !self.threads.push(slot, open) {
            if let Some(deep) = r.atomic64(header::LEFT_OUT_DEEP) {
                deep.fetch_add(1, Ordering::Relaxed);
            }
        }
    }

    /// A call of function `index` returning on `slot`, its value where `range` says, recorded where its call was.
    pub fn leave(&self, slot: Slot, index: u32, moment: Moment, range: Option<Range>, size_of: &dyn Fn(u64) -> u64) {
        let Closed::Call(call) = self.threads.pop(slot, index) else {
            return;
        };
        if !call.recorded {
            return;
        }
        let r = self.region;
        let entry = plans::entry(r, index);
        let planned = r.u64(header::PLANS_OFFSET) as usize + r.u32(entry + function::PLAN) as usize;
        let kind = r.u8(planned + plan::RETURN);
        let mut copied = [Copied::NONE; 1];
        let values = match range {
            Some(range) if kind != value_kind::SKIP => {
                copied[0] = copy(kind, r.u8(planned + plan::RETURN_SIZE) as u32, 0, range, r.u32(header::OBJECT_BYTES), size_of);
                &copied[..]
            }
            _ => &copied[..0],
        };
        self.closed(record_kind::RETURN, call, moment, values);
    }

    /// The newest open call on `slot` left by an exception unwinding its frame, where `matches` says the frame is its.
    pub fn unwound(&self, slot: Slot, moment: Moment, matches: impl Fn(u32) -> bool) {
        if let Closed::Call(call) = self.threads.unwind(slot, matches) {
            if call.recorded {
                self.closed(record_kind::UNWOUND, call, moment, &[]);
            }
        }
    }

    fn closed(&self, kind: u8, call: Open, moment: Moment, values: &[Copied]) {
        let head = Head {
            kind,
            depth: call.depth,
            function: call.function,
            thread: moment.thread,
            time: moment.time,
            link: call.position,
            frame: call.address,
            collections: self.collections(),
        };
        self.ring.write(&head, values);
    }
}

/// One value copied as its plan's `kind` says: `size` a pointee's bytes, `value_size` a struct's this.
pub fn copy(kind: u8, size: u32, value_size: u32, range: Range, object_bytes: u32, size_of: &dyn Fn(u64) -> u64) -> Copied {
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
            let whole = size_of(address);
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
    use crate::layout::{module, plan_flags, record, value};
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
            let planned = plans::plan_of(r, 0x7000, token).expect("planned");
            plans::take_function(r, token as u64, 0x7000, token, planned, 0, 0).expect("hooked");
        }
        r.set_u32(header::STATE, state::RECORDING);
        test
    }

    fn at(time: u64) -> Moment {
        Moment { time, frame: 0x1000 - time, return_address: 0xFEED, thread: 42 }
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
        calls.enter(slot, 0, at(1), &ranges, &|_| 24);
        let result = 12i32.to_le_bytes();
        calls.leave(slot, 0, at(2), Some(Range { start: result.as_ptr(), length: 4 }), &nothing);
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

    #[test]
    fn a_method_past_its_limit_leaves_its_calls_out_and_counts_them() {
        let test = planned();
        test.region.set_u32(header::LIMIT, 3);
        let calls = Calls::new(test.region, 1_000_000_000);
        let slot = calls.threads.take(42, 1).expect("a slot");
        let this = [0u8; 8];
        for i in 0..10 {
            calls.enter(slot, 1, at(10 + i), &[Range { start: this.as_ptr(), length: 8 }], &nothing);
            calls.leave(slot, 1, at(11 + i), None, &nothing);
        }
        let entry = plans::entry(test.region, 1);
        assert_eq!(test.region.u64(entry + function::LEFT_OUT), 7);
        assert_eq!(records(test.region, 0).len(), 6, "three calls and their returns");
        assert_eq!(calls.threads.depth_now(slot), 0, "every call closed, recorded or not");
    }

    #[test]
    fn a_call_inside_a_recorded_one_says_its_depth_and_an_unwind_closes_it() {
        let test = planned();
        let calls = Calls::new(test.region, 1_000_000_000);
        let slot = calls.threads.take(42, 1).expect("a slot");
        let this = [0u8; 8];
        let ranges = [Range { start: this.as_ptr(), length: 8 }];
        calls.enter(slot, 1, at(1), &ranges, &nothing);
        calls.enter(slot, 1, at(2), &ranges, &nothing);
        calls.unwound(slot, at(3), |function| function == 1);
        calls.unwound(slot, at(4), |function| function == 1);
        let read = records(test.region, 0);
        let ring_at = test.region.u64(header::RING_OFFSET) as usize;
        let depths: Vec<u16> = read.iter().map(|r| test.region.u16(ring_at + r.0 as usize + record::DEPTH)).collect();
        assert_eq!(read.iter().map(|r| r.1).collect::<Vec<_>>(), [record_kind::CALL, record_kind::CALL, record_kind::UNWOUND, record_kind::UNWOUND]);
        assert_eq!(depths, [0, 1, 1, 0]);
    }

    #[test]
    fn where_only_chosen_code_records_another_method_keeps_its_place_unrecorded() {
        let test = planned();
        test.region.set_u32(header::STATE, state::RECORDING | state::ONLY_CHOSEN);
        let chosen = plans::entry(test.region, 1);
        test.region.set_u32(chosen + function::FLAGS, test.region.u32(chosen + function::FLAGS) | plan_flags::CHOSEN as u32);
        let calls = Calls::new(test.region, 1_000_000_000);
        let slot = calls.threads.take(42, 1).expect("a slot");
        let number = 1i32.to_le_bytes();
        let null = 0u64.to_le_bytes();
        calls.enter(slot, 0, at(1), &[Range { start: number.as_ptr(), length: 4 }, Range { start: null.as_ptr(), length: 8 }], &nothing);
        calls.enter(slot, 1, at(2), &[Range { start: null.as_ptr(), length: 8 }], &nothing);
        let read = records(test.region, 0);
        assert_eq!(read.len(), 1);
        let ring_at = test.region.u64(header::RING_OFFSET) as usize;
        assert_eq!(test.region.u32(ring_at + read[0].0 as usize + record::FUNCTION), 1);
        assert_eq!(test.region.u16(ring_at + read[0].0 as usize + record::DEPTH), 0, "an unrecorded call adds no depth");
    }
}
