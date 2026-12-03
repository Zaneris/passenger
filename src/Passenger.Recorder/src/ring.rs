//! The ring of records: each reserved by one atomic add on the head, so threads never wait on one another, within one
//! chunk, so a reader can start at any chunk's start; a record that would cross a chunk's end leaves its space as filler
//! and is reserved again.

use crate::layout::{aligned, header, record, record_kind, value, value_flags, value_kind};
use crate::platform;
use crate::region::Region;
use core::sync::atomic::Ordering;

/// One of a record's values as copied: its kind, whether it was cut, the address it holds (an object's or a pointee's,
/// none for bytes) and the bytes at `source`, `length` of them.
#[derive(Clone, Copy)]
pub struct Copied {
    pub kind: u8,
    pub cut: bool,
    pub address: Option<u64>,
    pub source: *const u8,
    pub length: u16,
}

impl Copied {
    pub const NONE: Copied = Copied { kind: 0, cut: false, address: None, source: core::ptr::null(), length: 0 };

    /// The bytes it takes in a record.
    pub fn size(&self) -> usize {
        aligned(value::HEADER_SIZE + if self.address.is_some() { value::ADDRESS_SIZE } else { 0 } + self.length as usize)
    }
}

/// A record's header fields beside its kind.
#[derive(Clone, Copy)]
pub struct Head {
    pub kind: u8,
    pub depth: u16,
    pub function: u32,
    pub thread: u32,
    pub time: u64,
    pub link: u64,
    pub frame: u64,
    pub collections: u32,
    pub flags: u32,
}

#[derive(Clone, Copy)]
pub struct Ring {
    region: Region,
    offset: usize,
    size: u64,
    chunk: u64,
}

impl Ring {
    /// The ring of a region whose layout was checked whole.
    pub fn of(region: Region) -> Ring {
        Ring {
            region,
            offset: region.u64(header::RING_OFFSET) as usize,
            size: region.u64(header::RING_SIZE),
            chunk: region.u32(header::CHUNK_SIZE) as u64,
        }
    }

    /// Reserves `length` bytes (a multiple of 8, at most a chunk): the record's position and its offset in the region.
    pub fn reserve(&self, length: usize) -> Option<(u64, usize)> {
        let head = self.region.atomic64(header::HEAD)?;
        let length = length as u64;
        if length == 0 || length % 8 != 0 || length > self.chunk {
            return None;
        }
        loop {
            let position = head.fetch_add(length, Ordering::Relaxed);
            let end = (position | (self.chunk - 1)) + 1;
            if position + length <= end {
                return Some((position, self.offset_of(position)));
            }
            // The space this reservation took on both sides of the chunk's end is its own to leave.
            self.fill(position, end - position);
            self.fill(end, position + length - end);
        }
    }

    fn offset_of(&self, position: u64) -> usize {
        self.offset + (position & (self.size - 1)) as usize
    }

    fn fill(&self, position: u64, length: u64) {
        let at = self.offset_of(position);
        self.region.set_u32(at + record::SIZE, length as u32);
        self.region.set_u8(at + record::KIND, record_kind::FILLER);
    }

    /// Writes a record of `values` and returns its position; None where it could not be reserved.
    pub fn write(&self, head: &Head, values: &[Copied]) -> Option<u64> {
        let length = record::HEADER_SIZE + values.iter().map(Copied::size).sum::<usize>();
        let (position, at) = self.reserve(length)?;
        let r = self.region;
        r.set_u32(at + record::SIZE, length as u32);
        r.set_u8(at + record::KIND, head.kind);
        r.set_u8(at + record::VALUES, values.len() as u8);
        r.set_u16(at + record::DEPTH, head.depth);
        r.set_u32(at + record::FUNCTION, head.function);
        r.set_u32(at + record::THREAD, head.thread);
        r.set_u64(at + record::TIME, head.time);
        r.set_u64(at + record::LINK, head.link);
        r.set_u64(at + record::FRAME, head.frame);
        r.set_u32(at + record::COLLECTIONS, head.collections);
        r.set_u32(at + record::FLAGS, head.flags);
        let mut cursor = at + record::HEADER_SIZE;
        for copied in values {
            r.set_u8(cursor + value::KIND, copied.kind);
            let mut flags = if copied.cut { value_flags::CUT } else { 0 };
            r.set_u16(cursor + value::LENGTH, copied.length);
            let mut bytes = cursor + value::HEADER_SIZE;
            if let Some(address) = copied.address {
                r.set_u64(bytes, address);
                bytes += value::ADDRESS_SIZE;
            }
            let length = copied.length as usize;
            if length > 0 && !copied.source.is_null() && r.holds(bytes, length) {
                // A managed pointer may point anywhere, unreadable memory too: its bytes are copied only where readable.
                if copied.kind != value_kind::POINTEE && copied.kind != value_kind::THIS_VALUE {
                    unsafe { core::ptr::copy_nonoverlapping(copied.source, r.at(bytes), length) };
                } else if !platform::copy_readable(copied.source, r.at(bytes), length) {
                    unsafe { core::ptr::write_bytes(r.at(bytes), 0, length) };
                    flags |= value_flags::UNREAD;
                }
            }
            r.set_u8(cursor + value::FLAGS, flags);
            cursor += copied.size();
        }
        Some(position)
    }
}

#[cfg(test)]
pub mod tests {
    use super::*;
    use crate::layout;

    /// A region of the layout's parts at small sizes, in memory of its own: the test's stand-in for the debugger's.
    pub struct TestRegion {
        /// The memory the region views, held for as long as the test uses it.
        _memory: Vec<u64>,
        pub region: Region,
    }

    pub fn region(ring: u64, chunk: u32) -> TestRegion {
        let modules = 4usize;
        let plans = 4096u64;
        let functions = 16u32;
        let threads = 4u32;
        let frames = 4u32;
        let mut offset = 4096u64;
        let modules_at = offset;
        offset += (modules * layout::module::SIZE) as u64;
        let plans_at = offset;
        offset += plans;
        let functions_at = offset;
        offset += functions as u64 * layout::function::SIZE as u64;
        let threads_at = offset;
        offset += threads as u64 * (layout::thread::HEADER_SIZE as u64 + frames as u64 * layout::frame::SIZE as u64);
        let ring_at = offset;
        offset += ring;
        let mut memory = vec![0u64; offset as usize / 8];
        let region = unsafe { Region::new(memory.as_mut_ptr() as *mut u8, offset as usize) };
        region.set_u32(header::MAGIC, layout::MAGIC);
        region.set_u32(header::VERSION, layout::VERSION);
        region.set_u64(header::SIZE, offset);
        region.set_u64(header::MODULES_OFFSET, modules_at);
        region.set_u32(header::MODULES_CAPACITY, modules as u32);
        region.set_u64(header::PLANS_OFFSET, plans_at);
        region.set_u64(header::PLANS_CAPACITY, plans);
        region.set_u64(header::FUNCTIONS_OFFSET, functions_at);
        region.set_u32(header::FUNCTIONS_CAPACITY, functions);
        region.set_u64(header::THREADS_OFFSET, threads_at);
        region.set_u32(header::THREADS_CAPACITY, threads);
        region.set_u32(header::FRAMES_PER_THREAD, frames);
        region.set_u64(header::RING_OFFSET, ring_at);
        region.set_u64(header::RING_SIZE, ring);
        region.set_u32(header::CHUNK_SIZE, chunk);
        region.set_u32(header::OBJECT_BYTES, 128);
        TestRegion { _memory: memory, region }
    }

    /// Each record's position, kind and size from `from` to the head, fillers passed over, as the debugger reads them.
    pub fn records(region: Region, from: u64) -> Vec<(u64, u8, u32)> {
        let ring = Ring::of(region);
        let head = region.u64(header::HEAD);
        let mut out = Vec::new();
        let mut position = from;
        while position < head {
            let at = ring.offset_of(position);
            let size = region.u32(at + record::SIZE);
            assert!(size >= 8 && size % 8 == 0, "a record at {position} has size {size}");
            let kind = region.u8(at + record::KIND);
            if kind != record_kind::FILLER {
                out.push((position, kind, size));
            }
            position += size as u64;
        }
        out
    }

    fn head(kind: u8, function: u32) -> Head {
        Head { kind, depth: 0, function, thread: 7, time: 1, link: 0, frame: 0, collections: 0, flags: 0 }
    }

    #[test]
    fn a_record_keeps_its_values_bytes_and_addresses() {
        let test = region(1 << 16, 4096);
        let ring = Ring::of(test.region);
        let bytes = 0x1122_3344u32.to_le_bytes();
        let object = [9u8; 20];
        let values = [
            Copied { kind: layout::value_kind::BYTES, cut: false, address: None, source: bytes.as_ptr(), length: 4 },
            Copied { kind: layout::value_kind::OBJECT, cut: true, address: Some(0xABCD), source: object.as_ptr(), length: 20 },
        ];
        let position = ring.write(&head(record_kind::CALL, 3), &values).expect("reserved");
        let at = ring.offset_of(position);
        let r = test.region;
        assert_eq!(r.u32(at + record::SIZE) as usize, record::HEADER_SIZE + 8 + 32);
        assert_eq!(r.u8(at + record::VALUES), 2);
        assert_eq!(r.u32(at + record::FUNCTION), 3);
        let first = at + record::HEADER_SIZE;
        assert_eq!(r.u32(first + value::HEADER_SIZE), 0x1122_3344);
        let second = first + 8;
        assert_eq!(r.u8(second + value::FLAGS), value_flags::CUT);
        assert_eq!(r.u64(second + value::HEADER_SIZE), 0xABCD);
        assert_eq!(r.u8(second + value::HEADER_SIZE + 8 + 19), 9);
    }

    /// The address just past a page that can be read, where one that cannot begins; held for the test run.
    fn unreadable_page() -> *const u8 {
        const PAGE: usize = 1 << 16;
        #[cfg(unix)]
        unsafe {
            use core::ffi::c_void;
            unsafe extern "C" {
                fn mmap(address: *mut c_void, length: usize, protection: i32, flags: i32, descriptor: i32, offset: i64) -> *mut c_void;
                fn mprotect(address: *mut c_void, length: usize, protection: i32) -> i32;
            }
            let anonymous = if cfg!(target_os = "macos") { 0x1000 } else { 0x20 };
            let base = mmap(core::ptr::null_mut(), 2 * PAGE, 3, 2 | anonymous, -1, 0) as *mut u8;
            assert!(base as isize != -1 && mprotect(base.add(PAGE) as *mut c_void, PAGE, 0) == 0, "no page was made unreadable");
            base.add(PAGE)
        }
        #[cfg(windows)]
        unsafe {
            unsafe extern "system" {
                fn VirtualAlloc(address: *mut u8, length: usize, kind: u32, protection: u32) -> *mut u8;
            }
            let base = VirtualAlloc(core::ptr::null_mut(), 2 * PAGE, 0x2000, 1);
            assert!(!base.is_null() && VirtualAlloc(base, PAGE, 0x1000, 4) == base, "no page was left unreadable");
            base.add(PAGE)
        }
    }

    #[test]
    fn a_pointees_bytes_are_kept_where_they_can_be_read_and_marked_unread_where_they_cannot() {
        let test = region(1 << 16, 4096);
        let ring = Ring::of(test.region);
        let on_stack = 0x1122_3344u32.to_le_bytes();
        let on_heap = Box::new(0x5566_7788u32.to_le_bytes());
        let end = unreadable_page();
        let pointee = |source: *const u8| Copied { kind: layout::value_kind::POINTEE, cut: false, address: Some(source as u64), source, length: 4 };
        // The thread's own stack, the heap, past a buffer's end, and straddling it.
        let values = [pointee(on_stack.as_ptr()), pointee(on_heap.as_ptr()), pointee(end), pointee(end.wrapping_sub(2))];
        let position = ring.write(&head(record_kind::CALL, 1), &values).expect("reserved");
        let r = test.region;
        let read: Vec<(u8, u32)> = (0..values.len())
            .map(|i| {
                let at = ring.offset_of(position) + record::HEADER_SIZE + i * aligned(value::HEADER_SIZE + value::ADDRESS_SIZE + 4);
                (r.u8(at + value::FLAGS), r.u32(at + value::HEADER_SIZE + value::ADDRESS_SIZE))
            })
            .collect();
        assert_eq!(read, [(0, 0x1122_3344), (0, 0x5566_7788), (value_flags::UNREAD, 0), (value_flags::UNREAD, 0)]);
    }

    #[test]
    fn no_record_crosses_a_chunk_and_the_ring_wraps() {
        let test = region(1 << 14, 4096);
        let ring = Ring::of(test.region);
        let bytes = [1u8; 100];
        let one = [Copied { kind: layout::value_kind::BYTES, cut: false, address: None, source: bytes.as_ptr(), length: 100 }];
        let mut written = Vec::new();
        for i in 0..1000 {
            written.push(ring.write(&head(record_kind::CALL, i), &one).expect("reserved"));
        }
        for &position in &written {
            let length = (record::HEADER_SIZE + aligned(4 + 100)) as u64;
            assert_eq!(position / 4096, (position + length - 1) / 4096, "a record at {position} crosses a chunk");
        }
        // The newest whole chunks read back as the records written there, in order.
        let head = test.region.u64(header::HEAD);
        let from = ((head - (1 << 14)) | 4095) + 1;
        let read = records(test.region, from);
        let expected: Vec<u64> = written.iter().copied().filter(|&p| p >= from).collect();
        assert_eq!(read.iter().map(|r| r.0).collect::<Vec<_>>(), expected);
    }
}
