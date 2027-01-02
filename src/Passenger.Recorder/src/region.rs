//! The shared region as the recorder reads and writes it: plain reads and writes of its parts, atomic ones where another
//! thread or the debugger changes the same field, every access checked against the region's size.

use crate::layout::{self, header};
use core::sync::atomic::{AtomicU8, AtomicU32, AtomicU64, Ordering};

/// A value read and written whole, as its bytes: a C struct of integers, every bit pattern of which is one.
///
/// # Safety
/// Every bit pattern of the type's size must be a valid value of it.
pub unsafe trait Plain: Copy + Default {}

/// A view of the region at `base`, `size` bytes long, which stays mapped for as long as the program runs.
#[derive(Clone, Copy)]
pub struct Region {
    base: *mut u8,
    size: usize,
}

// The region's own fields that threads share are atomics; the rest one thread writes, or the debugger while all wait.
unsafe impl Send for Region {}
unsafe impl Sync for Region {}

impl Region {
    /// A view of `size` bytes at `base`, which must stay mapped and be 8-byte aligned.
    pub const unsafe fn new(base: *mut u8, size: usize) -> Region {
        Region { base, size }
    }

    /// Whether `length` bytes at `offset` lie inside the region.
    pub fn holds(&self, offset: usize, length: usize) -> bool {
        offset.checked_add(length).is_some_and(|end| end <= self.size)
    }

    /// The address of `offset`, which the caller has checked lies inside.
    pub fn at(&self, offset: usize) -> *mut u8 {
        self.base.wrapping_add(offset)
    }

    pub fn u8(&self, offset: usize) -> u8 {
        if self.holds(offset, 1) { unsafe { self.at(offset).read() } } else { 0 }
    }

    pub fn u16(&self, offset: usize) -> u16 {
        if self.holds(offset, 2) { unsafe { (self.at(offset) as *const u16).read_unaligned() } } else { 0 }
    }

    pub fn u32(&self, offset: usize) -> u32 {
        if self.holds(offset, 4) { unsafe { (self.at(offset) as *const u32).read_unaligned() } } else { 0 }
    }

    pub fn u64(&self, offset: usize) -> u64 {
        if self.holds(offset, 8) { unsafe { (self.at(offset) as *const u64).read_unaligned() } } else { 0 }
    }

    pub fn set_u8(&self, offset: usize, value: u8) {
        if self.holds(offset, 1) {
            unsafe { self.at(offset).write(value) }
        }
    }

    pub fn set_u16(&self, offset: usize, value: u16) {
        if self.holds(offset, 2) {
            unsafe { (self.at(offset) as *mut u16).write_unaligned(value) }
        }
    }

    pub fn set_u32(&self, offset: usize, value: u32) {
        if self.holds(offset, 4) {
            unsafe { (self.at(offset) as *mut u32).write_unaligned(value) }
        }
    }

    pub fn set_u64(&self, offset: usize, value: u64) {
        if self.holds(offset, 8) {
            unsafe { (self.at(offset) as *mut u64).write_unaligned(value) }
        }
    }

    /// The plain value at `offset`, every bit pattern of which is a `T`; T's default where it is not inside.
    pub fn read<T: Plain>(&self, offset: usize) -> T {
        if self.holds(offset, core::mem::size_of::<T>()) { unsafe { (self.at(offset) as *const T).read_unaligned() } } else { T::default() }
    }

    /// Writes a plain value at `offset`, where it lies inside.
    pub fn write<T: Plain>(&self, offset: usize, value: T) {
        if self.holds(offset, core::mem::size_of::<T>()) {
            unsafe { (self.at(offset) as *mut T).write_unaligned(value) }
        }
    }

    /// The 4-byte aligned field at `offset` as an atomic; None where it is not inside or not aligned.
    pub fn atomic32(&self, offset: usize) -> Option<&AtomicU32> {
        if self.holds(offset, 4) && offset % 4 == 0 { Some(unsafe { &*(self.at(offset) as *const AtomicU32) }) } else { None }
    }

    /// The byte at `offset` as an atomic; None where it is not inside.
    pub fn atomic8(&self, offset: usize) -> Option<&AtomicU8> {
        self.holds(offset, 1).then(|| unsafe { &*(self.at(offset) as *const AtomicU8) })
    }

    /// The 8-byte aligned field at `offset` as an atomic; None where it is not inside or not aligned.
    pub fn atomic64(&self, offset: usize) -> Option<&AtomicU64> {
        if self.holds(offset, 8) && offset % 8 == 0 { Some(unsafe { &*(self.at(offset) as *const AtomicU64) }) } else { None }
    }

    /// The header's state flags, as the debugger last set them.
    pub fn state(&self) -> u32 {
        self.atomic32(header::STATE).map_or(0, |state| state.load(Ordering::Relaxed))
    }

    /// Sets the recorder's own state flags beside the debugger's.
    pub fn add_state(&self, flags: u32) {
        if let Some(state) = self.atomic32(header::STATE) {
            state.fetch_or(flags, Ordering::Relaxed);
        }
    }

    /// Whether the region is one of this layout, as big as it says, its parts inside it.
    pub fn is_whole(&self) -> bool {
        self.u32(header::MAGIC) == layout::MAGIC
            && self.u32(header::VERSION) == layout::VERSION
            && self.u64(header::SIZE) == self.size as u64
            && self.part_fits(header::MODULES_OFFSET, self.u32(header::MODULES_CAPACITY) as u64 * layout::module::SIZE as u64)
            && self.part_fits(header::PLANS_OFFSET, self.u64(header::PLANS_CAPACITY))
            && self.part_fits(header::FUNCTIONS_OFFSET, self.u32(header::FUNCTIONS_CAPACITY) as u64 * layout::function::SIZE as u64)
            && self.part_fits(
                header::THREADS_OFFSET,
                self.u32(header::THREADS_CAPACITY) as u64 * (layout::thread::HEADER_SIZE as u64 + self.u32(header::FRAMES_PER_THREAD) as u64 * layout::frame::SIZE as u64),
            )
            && self.part_fits(header::RING_OFFSET, self.u64(header::RING_SIZE))
            && self.u64(header::RING_SIZE).is_power_of_two()
            && self.u32(header::CHUNK_SIZE).is_power_of_two()
            && self.u32(header::CHUNK_SIZE) as u64 <= self.u64(header::RING_SIZE)
            && self.u32(header::CHUNK_SIZE) >= 4096
    }

    /// Whether the part whose offset the header holds at `field` is 8-byte aligned and `length` bytes of it fit.
    fn part_fits(&self, field: usize, length: u64) -> bool {
        let offset = self.u64(field);
        offset % 8 == 0 && offset.checked_add(length).is_some_and(|end| end <= self.size as u64)
    }
}
