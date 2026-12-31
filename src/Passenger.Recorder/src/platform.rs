//! What the recorder asks of the system: the shared region by its name, a monotonic clock, a coarse one and the wall clock.

use core::ffi::c_void;

/// The region the debugger made under `name`, mapped whole, apart from the code at `runtime` where the system has such a place;
/// None where it cannot be opened.
pub fn map_region(name: &str, runtime: usize) -> Option<(*mut u8, usize)> {
    imp::map_region(name, runtime)
}

/// Past what an x64 instruction reaches from anywhere the runtime puts code, twice over.
const APART: usize = 4 << 30;

/// Whether the `size` bytes at `base` lie apart from the code at `runtime`. What moved code reads by its address has to: on x64 Windows
/// a breakpoint in such code ended the program, or didn't bind, where a byte it read lay about 1 GB above the runtime's, and none did
/// further off. As far as seen, for the JIT compiles the method twice there, by one distance and by another.
pub fn apart(base: *const u8, size: usize, runtime: usize) -> bool {
    (base as usize).saturating_sub(runtime) >= APART || runtime.saturating_sub(base as usize + size) >= APART
}

/// Has `map` map `size` bytes where the system likes (0), or where that isn't apart from `runtime`, at a place that is; the
/// first where none is to be had.
fn placed(size: usize, runtime: usize, map: impl Fn(usize) -> Option<*mut u8>, unmap: impl Fn(*mut u8)) -> Option<*mut u8> {
    let first = map(0)?;
    if apart(first, size, runtime) {
        return Some(first);
    }
    // Whole pages of any system's.
    let places = (1..=32).flat_map(|step| [runtime.checked_sub(step * 2 * APART), runtime.checked_add(step * 2 * APART)]).flatten().map(|at| at & !0xFFFF);
    for at in places {
        let Some(other) = map(at) else { continue };
        if apart(other, size, runtime) {
            unmap(first);
            return Some(other);
        }
        unmap(other);
    }
    Some(first)
}

/// Unmaps a region `map_region` mapped, which the recorder did not take.
pub fn unmap_region(base: *mut u8, size: usize) {
    imp::unmap_region(base, size)
}

/// Lets go of the region's name, on systems where a name outlives its mappings.
pub fn let_go(name: &str) {
    imp::let_go(name)
}

/// The monotonic clock's ticks now.
pub fn ticks() -> u64 {
    imp::ticks()
}

/// How many ticks make a second.
pub fn tick_frequency() -> u64 {
    imp::tick_frequency()
}

/// A monotonic clock read at a fraction of `ticks`' cost, its ticks lagging it by up to a few milliseconds: what a method's
/// limit of calls a second counts its windows by, at each call.
pub fn coarse_ticks() -> u64 {
    imp::coarse_ticks()
}

/// How many of `coarse_ticks`' ticks make a second.
pub fn coarse_frequency() -> u64 {
    imp::coarse_frequency()
}

/// Copies `length` bytes at `from` to `to` where every one of them can be read, never faulting where one cannot: false,
/// `to` left as it was, where any can't. What lies on the calling thread's stack above its own frame is read as it lies,
/// anything else (an object's field, a static, native memory) through the system, which refuses what is not mapped readable.
pub fn copy_readable(from: *const u8, to: *mut u8, length: usize) -> bool {
    let start = from as usize;
    let Some(end) = start.checked_add(length) else { return false };
    if length == 0 {
        return true;
    }
    let here = &end as *const usize as usize;
    let (low, high) = stack::bounds();
    if low <= here && here <= start && end <= high {
        unsafe { core::ptr::copy_nonoverlapping(from, to, length) };
        return true;
    }
    imp::copy_readable(from, to, length)
}

/// What of the calling thread's stack above this call's own frame lies within `reach` of `address`: from where, and to where.
pub fn stack_around(address: usize, reach: usize) -> (usize, usize) {
    let here = &address as *const usize as usize;
    let (low, high) = stack::bounds();
    if address < low.max(here) || address >= high {
        return (address, address);
    }
    (address.saturating_sub(reach).max(here).next_multiple_of(8), (address + reach).min(high) & !7)
}

/// Whether `address` lies on the calling thread's stack.
pub fn on_stack(address: u64) -> bool {
    let (low, high) = stack::bounds();
    low as u64 <= address && address < high as u64
}

/// The calling thread's stack as the system gives it, read once a thread.
mod stack {
    use core::cell::Cell;

    thread_local! {
        /// Its lowest and highest address; (0, 0) before it is read, (1, 0) where the system gave none.
        static BOUNDS: Cell<(usize, usize)> = const { Cell::new((0, 0)) };
    }

    pub fn bounds() -> (usize, usize) {
        BOUNDS.with(|cell| {
            if cell.get() == (0, 0) {
                cell.set(super::imp::stack_bounds().unwrap_or((1, 0)));
            }
            cell.get()
        })
    }
}

/// The wall clock now, in microseconds since 1970 (UTC).
pub fn wall_microseconds() -> i64 {
    match std::time::SystemTime::now().duration_since(std::time::UNIX_EPOCH) {
        Ok(since) => since.as_micros() as i64,
        Err(_) => 0,
    }
}

#[cfg(unix)]
mod imp {
    use super::*;
    use core::ffi::{c_char, c_int};

    #[cfg_attr(all(target_os = "linux", target_env = "gnu"), link(name = "rt"))]
    unsafe extern "C" {
        fn shm_open(name: *const c_char, flags: c_int, ...) -> c_int;
        fn shm_unlink(name: *const c_char) -> c_int;
        fn mmap(address: *mut c_void, length: usize, protection: c_int, flags: c_int, descriptor: c_int, offset: i64) -> *mut c_void;
        fn munmap(address: *mut c_void, length: usize) -> c_int;
        fn close(descriptor: c_int) -> c_int;
    }

    const READ_WRITE: c_int = 2;
    const PROTECTION: c_int = 3;
    const SHARED: c_int = 1;

    /// `name` ending in a NUL, as the system takes it; None where it is no shared memory's name.
    fn c_name(name: &str) -> Option<[u8; 64]> {
        let mut named = [0u8; 64];
        let bytes = name.as_bytes();
        if bytes.is_empty() || bytes.len() >= named.len() || bytes.contains(&0) {
            return None;
        }
        named[..bytes.len()].copy_from_slice(bytes);
        Some(named)
    }

    pub fn let_go(name: &str) {
        if let Some(named) = c_name(name) {
            unsafe { shm_unlink(named.as_ptr() as *const c_char) };
        }
    }

    pub fn unmap_region(base: *mut u8, size: usize) {
        unsafe { munmap(base as *mut c_void, size) };
    }

    pub fn map_region(name: &str, runtime: usize) -> Option<(*mut u8, usize)> {
        let named = c_name(name)?;
        let name = named.as_ptr() as *const c_char;
        unsafe {
            let descriptor = shm_open(name, READ_WRITE, 0 as c_int);
            if descriptor < 0 {
                return None;
            }
            // The header says how big the region is.
            let first = mmap(core::ptr::null_mut(), 4096, PROTECTION, SHARED, descriptor, 0);
            let mapped = if first as isize == -1 {
                None
            } else {
                let size = (first as *const u64).add(1).read_unaligned() as usize;
                munmap(first, 4096);
                let map = |at: usize| {
                    let base = mmap(at as *mut c_void, size, PROTECTION, SHARED, descriptor, 0);
                    (base as isize != -1).then_some(base as *mut u8)
                };
                if size >= 4096 { super::placed(size, runtime, map, |base| unmap_region(base, size)).map(|base| (base, size)) } else { None }
            };
            close(descriptor);
            mapped
        }
    }

    #[cfg(target_os = "macos")]
    mod clock {
        #[repr(C)]
        struct Timebase {
            numerator: u32,
            denominator: u32,
        }

        unsafe extern "C" {
            fn mach_absolute_time() -> u64;
            fn mach_timebase_info(info: *mut Timebase) -> i32;
        }

        pub fn ticks() -> u64 {
            unsafe { mach_absolute_time() }
        }

        pub fn tick_frequency() -> u64 {
            let mut base = Timebase { numerator: 0, denominator: 0 };
            if unsafe { mach_timebase_info(&mut base) } != 0 || base.numerator == 0 {
                return 1_000_000_000;
            }
            1_000_000_000u64 * base.denominator as u64 / base.numerator as u64
        }

        /// The counter itself, which costs no call into the system.
        pub fn coarse_ticks() -> u64 {
            ticks()
        }

        pub fn coarse_frequency() -> u64 {
            tick_frequency()
        }
    }

    #[cfg(not(target_os = "macos"))]
    mod clock {
        #[repr(C)]
        struct Timespec {
            seconds: i64,
            nanoseconds: i64,
        }

        unsafe extern "C" {
            fn clock_gettime(clock: i32, time: *mut Timespec) -> i32;
        }

        const MONOTONIC: i32 = 1;
        /// The monotonic clock as of the system's last timer tick, which reads no counter.
        const MONOTONIC_COARSE: i32 = 6;

        fn read(clock: i32) -> u64 {
            let mut time = Timespec { seconds: 0, nanoseconds: 0 };
            unsafe { clock_gettime(clock, &mut time) };
            time.seconds as u64 * 1_000_000_000 + time.nanoseconds as u64
        }

        pub fn ticks() -> u64 {
            read(MONOTONIC)
        }

        pub fn tick_frequency() -> u64 {
            1_000_000_000
        }

        pub fn coarse_ticks() -> u64 {
            read(MONOTONIC_COARSE)
        }

        pub fn coarse_frequency() -> u64 {
            1_000_000_000
        }
    }

    pub use clock::{coarse_frequency, coarse_ticks, tick_frequency, ticks};

    #[cfg(target_os = "macos")]
    mod memory {
        use core::ffi::c_void;

        unsafe extern "C" {
            static mach_task_self_: u32;
            fn mach_vm_read_overwrite(task: u32, address: u64, size: u64, data: u64, read: *mut u64) -> i32;
            fn pthread_self() -> *mut c_void;
            fn pthread_get_stackaddr_np(thread: *mut c_void) -> *mut c_void;
            fn pthread_get_stacksize_np(thread: *mut c_void) -> usize;
        }

        /// The kernel copies what is mapped readable and answers an error for the rest.
        pub fn copy_readable(from: *const u8, to: *mut u8, length: usize) -> bool {
            let mut read = 0u64;
            let answered = unsafe { mach_vm_read_overwrite(mach_task_self_, from as u64, length as u64, to as u64, &mut read) };
            answered == 0 && read == length as u64
        }

        pub fn stack_bounds() -> Option<(usize, usize)> {
            let (high, size) = unsafe {
                let thread = pthread_self();
                (pthread_get_stackaddr_np(thread) as usize, pthread_get_stacksize_np(thread))
            };
            (high > size && size > 0).then(|| (high - size, high))
        }
    }

    #[cfg(not(target_os = "macos"))]
    mod memory {
        use core::ffi::{c_int, c_void};

        #[repr(C)]
        struct Slice {
            base: *mut c_void,
            length: usize,
        }

        unsafe extern "C" {
            fn getpid() -> c_int;
            fn process_vm_readv(process: c_int, local: *const Slice, locals: usize, remote: *const Slice, remotes: usize, flags: usize) -> isize;
            fn pthread_self() -> usize;
            fn pthread_getattr_np(thread: usize, attributes: *mut u64) -> c_int;
            fn pthread_attr_getstack(attributes: *const u64, low: *mut *mut c_void, size: *mut usize) -> c_int;
            fn pthread_attr_destroy(attributes: *mut u64) -> c_int;
        }

        /// The kernel copies what is mapped readable and answers an error for the rest.
        pub fn copy_readable(from: *const u8, to: *mut u8, length: usize) -> bool {
            let local = Slice { base: to as *mut c_void, length };
            let remote = Slice { base: from as *mut c_void, length };
            unsafe { process_vm_readv(getpid(), &local, 1, &remote, 1, 0) == length as isize }
        }

        pub fn stack_bounds() -> Option<(usize, usize)> {
            // pthread_attr_t, as large as any C library makes it.
            let mut attributes = [0u64; 16];
            let mut low: *mut c_void = core::ptr::null_mut();
            let mut size = 0usize;
            unsafe {
                if pthread_getattr_np(pthread_self(), attributes.as_mut_ptr()) != 0 {
                    return None;
                }
                let read = pthread_attr_getstack(attributes.as_ptr(), &mut low, &mut size);
                pthread_attr_destroy(attributes.as_mut_ptr());
                (read == 0 && !low.is_null() && size > 0).then(|| (low as usize, low as usize + size))
            }
        }
    }

    pub use memory::{copy_readable, stack_bounds};
}

#[cfg(windows)]
mod imp {
    use super::*;

    #[link(name = "kernel32")]
    unsafe extern "system" {
        fn OpenFileMappingW(access: u32, inherit: i32, name: *const u16) -> *mut c_void;
        fn MapViewOfFile(mapping: *mut c_void, access: u32, offset_high: u32, offset_low: u32, length: usize) -> *mut c_void;
        fn MapViewOfFileEx(mapping: *mut c_void, access: u32, offset_high: u32, offset_low: u32, length: usize, at: *mut c_void) -> *mut c_void;
        fn UnmapViewOfFile(address: *const c_void) -> i32;
        fn CloseHandle(handle: *mut c_void) -> i32;
        fn QueryPerformanceCounter(count: *mut i64) -> i32;
        fn QueryPerformanceFrequency(frequency: *mut i64) -> i32;
        fn GetTickCount64() -> u64;
        fn GetCurrentProcess() -> *mut c_void;
        fn ReadProcessMemory(process: *mut c_void, from: *const c_void, to: *mut c_void, length: usize, read: *mut usize) -> i32;
        fn GetCurrentThreadStackLimits(low: *mut usize, high: *mut usize);
    }

    const ALL_ACCESS: u32 = 0x000F_001F;

    pub fn map_region(name: &str, runtime: usize) -> Option<(*mut u8, usize)> {
        let mut wide = [0u16; 128];
        let mut length = 0;
        for unit in name.encode_utf16() {
            if length + 1 >= wide.len() || unit == 0 {
                return None;
            }
            wide[length] = unit;
            length += 1;
        }
        unsafe {
            let mapping = OpenFileMappingW(ALL_ACCESS, 0, wide.as_ptr());
            if mapping.is_null() {
                return None;
            }
            let first = MapViewOfFile(mapping, ALL_ACCESS, 0, 0, 4096);
            let mapped = if first.is_null() {
                None
            } else {
                let size = (first as *const u64).add(1).read_unaligned() as usize;
                UnmapViewOfFile(first);
                let map = |at: usize| {
                    let base = MapViewOfFileEx(mapping, ALL_ACCESS, 0, 0, size, at as *mut c_void) as *mut u8;
                    (!base.is_null()).then_some(base)
                };
                if size >= 4096 { super::placed(size, runtime, map, |base| unmap_region(base, size)).map(|base| (base, size)) } else { None }
            };
            // The view keeps the section for as long as the program runs.
            CloseHandle(mapping);
            mapped
        }
    }

    pub fn unmap_region(base: *mut u8, _size: usize) {
        unsafe { UnmapViewOfFile(base as *const c_void) };
    }

    /// A section's name goes with its last handle.
    pub fn let_go(_name: &str) {}

    pub fn ticks() -> u64 {
        let mut count = 0i64;
        unsafe { QueryPerformanceCounter(&mut count) };
        count as u64
    }

    pub fn tick_frequency() -> u64 {
        let mut frequency = 0i64;
        unsafe { QueryPerformanceFrequency(&mut frequency) };
        if frequency > 0 { frequency as u64 } else { 1 }
    }

    /// Milliseconds since the system started, as of its last timer tick.
    pub fn coarse_ticks() -> u64 {
        unsafe { GetTickCount64() }
    }

    pub fn coarse_frequency() -> u64 {
        1000
    }

    /// The system copies what is committed readable and answers an error for the rest.
    pub fn copy_readable(from: *const u8, to: *mut u8, length: usize) -> bool {
        let mut read = 0usize;
        unsafe { ReadProcessMemory(GetCurrentProcess(), from as *const c_void, to as *mut c_void, length, &mut read) != 0 && read == length }
    }

    pub fn stack_bounds() -> Option<(usize, usize)> {
        let (mut low, mut high) = (0usize, 0usize);
        unsafe { GetCurrentThreadStackLimits(&mut low, &mut high) };
        (low != 0 && high > low).then_some((low, high))
    }
}

#[cfg(test)]
mod tests {
    use super::*;
    use core::cell::RefCell;

    const SIZE: usize = 32 << 20;
    const CODE: usize = 0x7FFF_B03C_0000;

    /// Where the region lies once the system first gives `first`, and any place asked for but those `taken` says are.
    fn place(first: usize, taken: impl Fn(usize) -> bool) -> (usize, Vec<usize>) {
        let mapped = RefCell::new(Vec::new());
        let map = |at: usize| {
            let at = if at == 0 { first } else { at };
            (!taken(at)).then(|| {
                mapped.borrow_mut().push(at);
                at as *mut u8
            })
        };
        let at = placed(SIZE, CODE, map, |base| mapped.borrow_mut().retain(|&at| at != base as usize)).unwrap() as usize;
        (at, mapped.into_inner())
    }

    /// Where Windows put the recorder's own library, 0.8 GB over the runtime's, its code could not be debugged: nothing it reads by its
    /// address is left there, wherever within the reach of an instruction the system first puts it.
    #[test]
    fn a_region_is_mapped_apart_from_the_runtimes_code() {
        for near in [0, 0x3486_0000, 0x7FF0_0000, 0xFFFF_0000] {
            for first in [CODE + near, CODE - near, CODE - near - SIZE] {
                let (at, left) = place(first, |_| false);
                assert!(apart(at as *const u8, SIZE, CODE) && left == [at], "given {first:X} beside {CODE:X} it lies at {at:X}, {left:X?} left mapped");
            }
        }
        assert_eq!(place(0x1480_A680_0000, |_| false).0, 0x1480_A680_0000, "one that lies apart is moved");
        let (at, _) = place(CODE + (1 << 30), |at| at > CODE - (40 << 30) && at != CODE + (1 << 30));
        assert!(apart(at as *const u8, SIZE, CODE), "it isn't looked for past the places that are taken");
        let near = CODE + (1 << 30);
        assert_eq!(place(near, |at| at != near), (near, vec![near]), "with no place apart it isn't mapped at all");
        assert!(!apart(near as *const u8, SIZE, CODE));
    }

    /// The system does map at such a place.
    #[cfg(unix)]
    #[test]
    fn the_system_maps_apart_from_where_it_likes_to() {
        unsafe extern "C" {
            fn mmap(at: *mut core::ffi::c_void, length: usize, protection: i32, flags: i32, file: i32, offset: i64) -> *mut core::ffi::c_void;
            fn munmap(at: *mut core::ffi::c_void, length: usize) -> i32;
        }
        let private = if cfg!(target_os = "macos") { 0x1002 } else { 0x22 };
        let map = |at: usize| {
            let base = unsafe { mmap(at as *mut core::ffi::c_void, SIZE, 3, private, -1, 0) };
            (base as isize != -1).then_some(base as *mut u8)
        };
        let unmap = |base: *mut u8| _ = unsafe { munmap(base as *mut core::ffi::c_void, SIZE) };
        let liked = map(0).unwrap() as usize;
        unmap(liked as *mut u8);
        let at = placed(SIZE, liked, map, unmap).unwrap();
        assert!(apart(at, SIZE, liked), "beside {liked:X} it is mapped at {at:?}");
        unmap(at);
    }
}
