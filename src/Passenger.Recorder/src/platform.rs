//! What the recorder asks of the system: the shared region by its name, a monotonic clock and the wall clock.

use core::ffi::c_void;

/// The region the debugger made under `name`, mapped whole; None where it cannot be opened.
pub fn map_region(name: &str) -> Option<(*mut u8, usize)> {
    imp::map_region(name)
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

    pub fn map_region(name: &str) -> Option<(*mut u8, usize)> {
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
                let whole = if size >= 4096 { mmap(core::ptr::null_mut(), size, PROTECTION, SHARED, descriptor, 0) } else { -1isize as *mut c_void };
                if whole as isize == -1 { None } else { Some((whole as *mut u8, size)) }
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

        pub fn ticks() -> u64 {
            let mut time = Timespec { seconds: 0, nanoseconds: 0 };
            unsafe { clock_gettime(MONOTONIC, &mut time) };
            time.seconds as u64 * 1_000_000_000 + time.nanoseconds as u64
        }

        pub fn tick_frequency() -> u64 {
            1_000_000_000
        }
    }

    pub use clock::{tick_frequency, ticks};
}

#[cfg(windows)]
mod imp {
    use super::*;

    #[link(name = "kernel32")]
    unsafe extern "system" {
        fn OpenFileMappingW(access: u32, inherit: i32, name: *const u16) -> *mut c_void;
        fn MapViewOfFile(mapping: *mut c_void, access: u32, offset_high: u32, offset_low: u32, length: usize) -> *mut c_void;
        fn UnmapViewOfFile(address: *const c_void) -> i32;
        fn CloseHandle(handle: *mut c_void) -> i32;
        fn QueryPerformanceCounter(count: *mut i64) -> i32;
        fn QueryPerformanceFrequency(frequency: *mut i64) -> i32;
    }

    const ALL_ACCESS: u32 = 0x000F_001F;

    pub fn map_region(name: &str) -> Option<(*mut u8, usize)> {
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
                let whole = if size >= 4096 { MapViewOfFile(mapping, ALL_ACCESS, 0, 0, size) } else { core::ptr::null_mut() };
                if whole.is_null() { None } else { Some((whole as *mut u8, size)) }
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
}
