//! What a method's code read, kept beside the calls (#3794), in a ring of its own so that no number of reads lets a call go: a
//! thread writes into a chunk it alone holds, so a read costs no atomic but the one that takes the next chunk, and says whose
//! call it was of by the call's record. A method read more often than `A_SECOND` in a second hands its loops' reads over for a
//! tenth of the time until the next, their plain copies running meanwhile.

use crate::layout::{NO_POSITION, frame, function, header, plan, plan_flags, read, thread};
use crate::plans;
use crate::region::Region;
use crate::threads::Slot;
use core::cell::Cell;
use core::sync::atomic::{AtomicBool, AtomicPtr, AtomicU32, AtomicU64, Ordering};
use std::collections::HashMap;
use std::sync::{Mutex, OnceLock, RwLock};
use std::thread::Thread;
use std::time::{Duration, Instant};

/// How many reads of a method's are kept whole in a second.
const A_SECOND: u32 = 10_000;
/// How long the loops of one that read more hand their reads over, and of how long: long enough for Windows' clock.
const HANDS_OVER: Duration = Duration::from_millis(16);
const OF: Duration = Duration::from_millis(160);

/// Sites are given out in blocks that never move, so a read finds its own with no lock.
const BLOCK: usize = 1 << 12;
const BLOCKS: usize = 1 << 12;

/// A method whose reads are kept: where its plan lies, from the plans' start, how often it read since a moment, and that
/// moment, in milliseconds since the recorder's first.
struct Method {
    plan: u32,
    reads: AtomicU32,
    since: AtomicU64,
    /// Whether it is over them now, its loops seen to by the minder.
    over: AtomicBool,
    /// Where in the ring a loop of its last said all its locals, and whether one is to say them at its next turn.
    said: AtomicU64,
    says: AtomicBool,
}

/// Milliseconds since this was first asked.
fn now() -> u64 {
    static FIRST: OnceLock<Instant> = OnceLock::new();
    FIRST.get_or_init(Instant::now).elapsed().as_millis() as u64
}

/// A read's place: its method, and what its record says of it.
struct Place {
    method: &'static Method,
    what: u32,
}

pub struct Kept {
    region: Region,
    offset: usize,
    size: u64,
    blocks: [AtomicPtr<Place>; BLOCKS],
    /// The methods over what is kept whole in this second, and the thread that sees to them once there is one.
    over: Mutex<Vec<&'static Method>>,
    minder: OnceLock<Thread>,
    /// The methods whose reads are kept, by where their plans lie.
    methods: RwLock<HashMap<u32, &'static Method>>,
}

pub static KEPT: OnceLock<Kept> = OnceLock::new();

/// The chunk a thread writes into: where its next record goes and where it ends, in the region, and what its records are said
/// to be of, a call, how many collections had begun and the thread's newest record of a call.
#[derive(Clone, Copy)]
struct Mine {
    chunk: usize,
    /// The chunk's own place, which another's is once the ring came round to it.
    position: u64,
    at: usize,
    end: usize,
    call: u64,
    collections: u64,
    last: u64,
    /// The newest call as a filter of a frame below it runs, before anything unwinds, NO_POSITION else: what the filter reads is not that
    /// call's, though it be of the same method.
    filtering: u64,
}

thread_local! {
    static MINE: Cell<Mine> = const { Cell::new(Mine { chunk: 0, position: 0, at: 0, end: 0, call: NO_POSITION, collections: 0, last: 0, filtering: NO_POSITION }) };
}

/// Keeps reads from now on where the region has a ring for them; false for one without.
pub fn start(region: Region) -> bool {
    let (offset, size) = (region.u64(header::READS_OFFSET) as usize, region.u64(header::READS_SIZE));
    if size < 2 * read::CHUNK as u64 || !size.is_power_of_two() || !region.holds(offset, size as usize) {
        return false;
    }
    let kept = Kept { region, offset, size, blocks: [const { AtomicPtr::new(core::ptr::null_mut()) }; BLOCKS], over: Mutex::default(), minder: OnceLock::new(), methods: RwLock::default() };
    KEPT.set(kept).is_ok()
}

impl Kept {
    /// The method planned at `planned`, whose sites `first..` are of `what` each: said before any of its code runs.
    pub fn sites(&self, planned: usize, first: usize, what: impl Iterator<Item = u32>) {
        let plan = (planned - self.region.u64(header::PLANS_OFFSET) as usize) as u32;
        let said = AtomicU64::new(self.region.u64(header::READS_HEAD));
        let method: &'static Method = Box::leak(Box::new(Method { plan, reads: AtomicU32::new(0), since: AtomicU64::new(now()), over: AtomicBool::new(false), said, says: AtomicBool::new(false) }));
        if let Ok(mut methods) = self.methods.write() {
            methods.insert(plan, method);
        }
        for (site, what) in (first..).zip(what) {
            let Some(block) = self.blocks.get(site / BLOCK) else { return };
            let mut places = block.load(Ordering::Acquire);
            if places.is_null() {
                // One thread at a time says a method's sites, under the lock that gives them out.
                let made: Vec<Place> = (0..BLOCK).map(|_| Place { method, what: 0 }).collect();
                places = Box::leak(made.into_boxed_slice()).as_mut_ptr();
                block.store(places, Ordering::Release);
            }
            unsafe { places.add(site % BLOCK).write(Place { method, what }) };
        }
    }

    /// Keeps `count` words at `from` as read at `site` by the newest call of the thread's; none where that call isn't recorded, or
    /// isn't the method's, which then went unrecorded itself.
    #[inline]
    pub unsafe fn keep(&self, slot: Slot, site: u32, count: usize, from: *const u64) {
        let Some(place) = self.place(site) else { return };
        let Some((call, plan)) = self.top(slot) else { return };
        if plan != place.method.plan {
            return;
        }
        // Counted without a lock, so that two threads at once may lose some of each other's, a count begun anew too: what was lost is
        // counted again, as past the limit is asked and not at it.
        let reads = place.method.reads.load(Ordering::Relaxed).saturating_add(1);
        place.method.reads.store(reads, Ordering::Relaxed);
        if reads >= A_SECOND && !place.method.over.load(Ordering::Relaxed) {
            self.over(place.method);
        }
        unsafe { self.write(slot, call, place.what, count, from) };
    }

    /// Whether a step over goes through the method `site` is of.
    #[inline]
    pub fn steps(&self, site: u32) -> bool {
        let stepped = self.region.u64(header::STEPPED);
        stepped != 0 && self.place(site).is_some_and(|place| stepped == self.region.u64(header::PLANS_OFFSET) + place.method.plan as u64)
    }

    fn place(&self, site: u32) -> Option<&Place> {
        let places = self.blocks.get(site as usize / BLOCK)?.load(Ordering::Acquire);
        (!places.is_null()).then(|| unsafe { &*places.add(site as usize % BLOCK) })
    }

    /// The newest call open on the thread where it is recorded: its record's position, and where its method's plan lies.
    #[inline]
    fn top(&self, slot: Slot) -> Option<(u64, u32)> {
        let r = self.region;
        let depth = r.u32(slot.0 + thread::DEPTH);
        if depth == 0 || r.u32(slot.0 + thread::DEEPER) != 0 {
            return None;
        }
        let top = slot.0 + thread::HEADER_SIZE + (depth as usize - 1) * frame::SIZE;
        let call = r.u64(top + frame::POSITION);
        (call != NO_POSITION).then(|| (call, r.u32(plans::entry(r, r.u32(top + frame::FUNCTION)) + function::PLAN)))
    }

    /// Writes a record of `call`'s into the thread's chunk, or its next.
    #[inline]
    unsafe fn write(&self, slot: Slot, call: u64, what: u32, count: usize, from: *const u64) {
        let r = self.region;
        let mut mine = MINE.with(Cell::get);
        if mine.filtering == call && what != read::THROWN {
            return;
        }
        let collections = r.u64(header::COLLECTIONS);
        let size = read::HEADER + count * 8;
        let last = r.u64(slot.0 + thread::LAST);
        let marks = mine.call != call || mine.collections != collections || mine.last != last;
        // A thread idle since may find its chunk another's.
        if mine.at + size + if marks { read::MARK } else { 0 } > mine.end || r.u64(mine.chunk + read::POSITION) != mine.position {
            let Some(next) = self.chunk(slot) else { return };
            mine = Mine { filtering: mine.filtering, ..next };
        }
        if mine.call != call || mine.collections != collections || mine.last != last {
            r.set_u32(mine.at + read::WHAT, read::OF_CALL);
            r.set_u32(mine.at + read::WORDS, 3);
            r.set_u64(mine.at + read::HEADER, call);
            r.set_u64(mine.at + read::HEADER + 8, collections);
            r.set_u64(mine.at + read::HEADER + 16, last);
            (mine.at, mine.call, mine.collections, mine.last) = (mine.at + read::MARK, call, collections, last);
        }
        r.set_u32(mine.at + read::WHAT, what);
        r.set_u32(mine.at + read::WORDS, count as u32);
        unsafe { core::ptr::copy_nonoverlapping(from as *const u8, r.at(mine.at + read::HEADER), count * 8) };
        mine.at += size;
        r.set_u32(mine.chunk + read::USED, (mine.at - mine.chunk) as u32);
        MINE.with(|cell| cell.set(mine));
    }

    /// An exception going through the thread's newest call, or one asked whether it is caught there: what its code did then is
    /// none of what follows the instruction it stood at.
    pub fn thrown(&self, slot: Slot) {
        if let Some((call, plan)) = self.top(slot)
            && self.methods.read().is_ok_and(|methods| methods.contains_key(&plan))
        {
            unsafe { self.write(slot, call, read::THROWN, 0, core::ptr::null()) };
        }
    }

    /// A filter of the thread's asked, or answered.
    pub fn filters(&self, slot: Slot, asked: bool) {
        let call = if asked { self.top(slot).map_or(NO_POSITION, |(call, _)| call) } else { NO_POSITION };
        MINE.with(|cell| cell.set(Mine { filtering: call, ..cell.get() }));
    }

    /// A loop gone over to its plain copy: back at once, which it tells, where that was asked only so that it says its locals.
    pub fn left(&self, site: u32) -> bool {
        let Some(place) = self.place(site).filter(|place| place.method.says.swap(false, Ordering::Relaxed)) else { return false };
        self.wants(place.method, true);
        true
    }

    /// Has each call open on the thread whose loops have not said their locals for a quarter of the ring say them at their next
    /// turn, so a call as long as the program is known from there once what it read first is let go.
    #[cold]
    fn say(&self, slot: Slot, position: u64) {
        let r = self.region;
        let Ok(methods) = self.methods.read() else { return };
        for index in 0..r.u32(slot.0 + thread::DEPTH) as usize {
            let function = r.u32(slot.0 + thread::HEADER_SIZE + index * frame::SIZE + frame::FUNCTION);
            let plan = r.u32(plans::entry(r, function) + function::PLAN);
            let planned = r.u64(header::PLANS_OFFSET) as usize + plan as usize;
            let Some(method) = methods.get(&plan).filter(|_| r.u8(planned + plan::FLAGS) & plan_flags::LOOPS_TWICE != 0) else { continue };
            if position.saturating_sub(method.said.load(Ordering::Relaxed)) > self.size / 4 {
                method.said.store(position, Ordering::Relaxed);
                if r.u8(planned + plan::WANTED) != 0 {
                    method.says.store(true, Ordering::Relaxed);
                    self.wants(method, false);
                }
            }
        }
    }

    /// The next chunk of the ring, the calling thread's alone; its position and thread are written before any record.
    #[cold]
    fn chunk(&self, slot: Slot) -> Option<Mine> {
        let position = self.region.atomic64(header::READS_HEAD)?.fetch_add(read::CHUNK as u64, Ordering::Relaxed);
        let chunk = self.offset + (position & (self.size - 1)) as usize;
        self.region.set_u32(chunk + read::USED, 0);
        self.region.set_u64(chunk + read::POSITION, position);
        self.region.set_u32(chunk + read::THREAD, self.region.u32(slot.0 + thread::OS_THREAD));
        self.say(slot, position);
        Some(Mine { chunk, position, at: chunk + read::CHUNK_HEADER, end: chunk + read::CHUNK, call: NO_POSITION, collections: 0, last: 0, filtering: NO_POSITION })
    }

    /// A method has read as much as is kept whole in a second: where it took it less, its loops run in their plain copies but
    /// for a tenth of the time; else it is counted anew. No clock is asked until then.
    #[cold]
    fn over(&self, method: &'static Method) {
        if method.over.swap(true, Ordering::Relaxed) {
            return;
        }
        let at = now();
        if at - method.since.swap(at, Ordering::Relaxed) >= 1_000 {
            method.reads.store(0, Ordering::Relaxed);
            method.over.store(false, Ordering::Relaxed);
            return;
        }
        self.wants(method, false);
        let Ok(mut over) = self.over.lock() else { return };
        over.push(method);
        drop(over);
        self.minder.get_or_init(|| std::thread::Builder::new().name("Passenger recorder".into()).spawn(mind).map_or_else(|_| std::thread::current(), |made| made.thread().clone())).unpark();
    }

    fn wants(&self, method: &Method, wanted: bool) {
        self.region.set_u8(self.region.u64(header::PLANS_OFFSET) as usize + method.plan as usize + plan::WANTED, wanted as u8);
    }

    fn all_over(&self, each: impl FnMut(&&'static Method)) {
        if let Ok(over) = self.over.lock() {
            over.iter().for_each(each);
        }
    }
}

/// Gives the loops of the methods over their share of time, and all of it again as the second ends; asleep while there is none.
fn mind() {
    let Some(kept) = KEPT.get() else { return };
    loop {
        while kept.over.lock().is_ok_and(|over| over.is_empty()) {
            std::thread::park();
        }
        let began = Instant::now();
        while began.elapsed() < Duration::from_secs(1) {
            kept.all_over(|method| kept.wants(method, false));
            std::thread::sleep(OF - HANDS_OVER);
            kept.all_over(|method| kept.wants(method, true));
            std::thread::sleep(HANDS_OVER);
        }
        let Ok(mut over) = kept.over.lock() else { return };
        for method in over.drain(..) {
            method.since.store(now(), Ordering::Relaxed);
            method.reads.store(0, Ordering::Relaxed);
            kept.wants(method, true);
            method.over.store(false, Ordering::Relaxed);
        }
    }
}

#[cfg(test)]
mod tests {
    use super::*;
    use crate::layout::module;
    use crate::ring::tests::region;

    const SIZE: usize = 4 * read::CHUNK;

    /// A region with a ring for reads, one hooked function of the plan at 64, and a thread's slot with calls open.
    struct Rig {
        _memory: Vec<u64>,
        region: Region,
        slot: Slot,
        kept: &'static Kept,
    }

    fn rig() -> Rig {
        let small = region(4096, 1024);
        let own = small.region.u64(header::SIZE) as usize;
        let mut memory = vec![0u64; (own + SIZE) / 8];
        let whole = unsafe { Region::new(memory.as_mut_ptr() as *mut u8, own + SIZE) };
        unsafe { core::ptr::copy_nonoverlapping(small.region.at(0), whole.at(0), own) };
        whole.set_u64(header::READS_OFFSET, own as u64);
        whole.set_u64(header::READS_SIZE, SIZE as u64);
        for index in 0..2 {
            whole.set_u32(plans::entry(whole, index) + function::PLAN, 64 * (index + 1));
        }
        let slot = Slot(whole.u64(header::THREADS_OFFSET) as usize);
        whole.set_u32(slot.0 + thread::OS_THREAD, 77);
        let kept = Box::leak(Box::new(Kept { region: whole, offset: own, size: SIZE as u64, blocks: [const { AtomicPtr::new(core::ptr::null_mut()) }; BLOCKS], over: Mutex::default(), minder: OnceLock::new(), methods: RwLock::default() }));
        let _ = module::SIZE;
        MINE.with(|cell| cell.set(Mine { chunk: 0, position: 0, at: 0, end: 0, call: NO_POSITION, collections: 0, last: 0, filtering: NO_POSITION }));
        Rig { _memory: memory, region: whole, slot, kept }
    }

    fn open(rig: &Rig, depth: u32, function: u32, call: u64) {
        let top = rig.slot.0 + thread::HEADER_SIZE + (depth as usize - 1) * frame::SIZE;
        rig.region.set_u32(rig.slot.0 + thread::DEPTH, depth);
        rig.region.set_u64(top + frame::POSITION, call);
        rig.region.set_u32(top + frame::FUNCTION, function);
    }

    /// The records of every chunk in turn: what, and words.
    fn records(rig: &Rig) -> Vec<(u32, Vec<u64>)> {
        let mut all = Vec::new();
        for n in 0..rig.region.u64(header::READS_HEAD) / read::CHUNK as u64 {
            let chunk = rig.kept.offset + n as usize * read::CHUNK;
            assert!(rig.region.u32(chunk + read::THREAD) == 77 && rig.region.u64(chunk + read::POSITION) == n * read::CHUNK as u64);
            let mut at = read::CHUNK_HEADER;
            while at < rig.region.u32(chunk + read::USED) as usize {
                let words = rig.region.u32(chunk + at + read::WORDS) as usize;
                all.push((rig.region.u32(chunk + at + read::WHAT), (0..words).map(|k| rig.region.u64(chunk + at + read::HEADER + 8 * k)).collect()));
                at += read::HEADER + 8 * words;
            }
        }
        all
    }

    #[test]
    fn a_read_is_kept_as_its_calls_own_and_one_of_a_call_not_recorded_nowhere() {
        let rig = rig();
        let plans = rig.region.u64(header::PLANS_OFFSET) as usize;
        rig.kept.sites(plans + 64, 5, [40, 41].into_iter());
        rig.kept.sites(plans + 128, 7, [90].into_iter());
        let read = |site: u32, words: &[u64]| unsafe { rig.kept.keep(rig.slot, site, words.len(), words.as_ptr()) };
        open(&rig, 1, 0, 1000);
        read(5, &[1]);
        read(6, &[2, 3]);
        open(&rig, 2, 1, 2000);
        read(7, &[]);
        // Of the method below, whose call this can't be; and of a call no record was made of.
        read(5, &[8]);
        open(&rig, 2, 1, NO_POSITION);
        read(7, &[9]);
        open(&rig, 1, 0, 1000);
        rig.region.set_u64(header::COLLECTIONS, 1);
        read(5, &[4]);
        let of = |call, collections| (read::OF_CALL, vec![call, collections, 0]);
        assert_eq!(records(&rig), [of(1000, 0), (40, vec![1]), (41, vec![2, 3]), of(2000, 0), (90, vec![]), of(1000, 1), (40, vec![4])]);
    }

    #[test]
    fn each_chunk_says_whose_its_reads_are_and_a_method_read_too_often_gives_its_loops_up() {
        let rig = rig();
        let planned = rig.region.u64(header::PLANS_OFFSET) as usize + 64;
        rig.region.set_u8(planned + plan::WANTED, 1);
        rig.kept.sites(planned, 0, [40].into_iter());
        open(&rig, 1, 0, 1000);
        for value in 0..600u64 {
            unsafe { rig.kept.keep(rig.slot, 0, 1, &value) };
        }
        let all = records(&rig);
        let marks = all.iter().filter(|r| r.0 == read::OF_CALL).count();
        assert!(marks as u64 == rig.region.u64(header::READS_HEAD) / read::CHUNK as u64 && marks > 1, "a chunk begins without saying whose its reads are");
        assert!(all.iter().filter(|r| r.0 == 40).map(|r| r.1[0]).eq(0..600));
        assert_eq!(rig.region.u8(planned + plan::WANTED), 1);
        for value in 600..A_SECOND as u64 {
            unsafe { rig.kept.keep(rig.slot, 0, 1, &value) };
        }
        assert_eq!(rig.region.u8(planned + plan::WANTED), 0, "a method over its reads a second still has its loops hand them over");
    }

    /// A method is the one stepped through only while the debugger names its plan, whatever its sites.
    #[test]
    fn only_the_method_the_debugger_names_is_stepped_through() {
        let rig = rig();
        let plans = rig.region.u64(header::PLANS_OFFSET) as usize;
        rig.kept.sites(plans + 64, 0, [40, 44].into_iter());
        rig.kept.sites(plans + 128, 2, [40].into_iter());
        let stepped = |plan: u64| {
            rig.region.set_u64(header::STEPPED, plan);
            [0, 1, 2].map(|site| rig.kept.steps(site))
        };
        assert_eq!(stepped(0), [false; 3]);
        assert_eq!(stepped(plans as u64 + 64), [true, true, false]);
        assert_eq!(stepped(plans as u64 + 128), [false, false, true]);
    }

    /// Two threads count one method's reads: one that began before the count was begun anew puts back what it had, and the method is
    /// over its reads again, not never.
    #[test]
    fn a_count_put_back_past_the_limit_is_past_it_still() {
        let rig = rig();
        let planned = rig.region.u64(header::PLANS_OFFSET) as usize + 64;
        rig.region.set_u8(planned + plan::WANTED, 1);
        rig.kept.sites(planned, 0, [40].into_iter());
        open(&rig, 1, 0, 1000);
        let method = rig.kept.place(0).unwrap().method;
        method.reads.store(A_SECOND + 7, Ordering::Relaxed);
        unsafe { rig.kept.keep(rig.slot, 0, 0, core::ptr::null()) };
        assert!(rig.region.u8(planned + plan::WANTED) == 0 && method.over.load(Ordering::Relaxed), "a method far over its reads a second has no limit");
    }

    /// A filter of a frame runs before the calls above it unwind: what it reads is none of theirs, though the newest be of its own method.
    #[test]
    fn what_a_filter_reads_is_no_read_of_the_call_it_is_asked_in() {
        let rig = rig();
        rig.kept.sites(rig.region.u64(header::PLANS_OFFSET) as usize + 64, 0, [40].into_iter());
        let read = |value: u64| unsafe { rig.kept.keep(rig.slot, 0, 1, &value) };
        open(&rig, 1, 0, 1000);
        open(&rig, 2, 0, 2000);
        read(1);
        rig.kept.thrown(rig.slot);
        rig.kept.filters(rig.slot, true);
        read(2);
        // A call of the filter's own, of the same method.
        open(&rig, 3, 0, 3000);
        read(3);
        open(&rig, 2, 0, 2000);
        rig.kept.filters(rig.slot, false);
        open(&rig, 1, 0, 1000);
        read(4);
        let of = |call| (read::OF_CALL, vec![call, 0, 0]);
        assert_eq!(records(&rig), [of(2000), (40, vec![1]), (read::THROWN, vec![]), of(3000), (40, vec![3]), of(1000), (40, vec![4])]);
    }
}
