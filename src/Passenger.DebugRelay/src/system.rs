//! What the relay asks of the C library, declared here alike for every device: the loader, the heap, sockets, threads
//! and their locks, the environment, a monotonic clock, and the log the system keeps of the app (Android's) or the app's
//! standard error (Apple's).

use alloc::vec::Vec;
use core::cell::UnsafeCell;
use core::ffi::{CStr, c_char, c_int, c_uint, c_void};

#[repr(C)]
pub struct LoadedAt {
    pub file: *const c_char,
    pub base: *mut c_void,
    pub symbol: *const c_char,
    pub address: *mut c_void,
}

#[repr(C)]
pub struct Polled {
    pub descriptor: c_int,
    pub events: i16,
    pub returned: i16,
}

/// A timespec, whose two longs are 64 bits on every device the relay runs on.
#[repr(C)]
struct Moment {
    seconds: i64,
    nanoseconds: i64,
}

#[cfg_attr(target_os = "android", link(name = "c"))]
#[cfg_attr(target_os = "android", link(name = "dl"))]
#[cfg_attr(target_os = "android", link(name = "log"))]
#[cfg_attr(target_vendor = "apple", link(name = "System"))]
unsafe extern "C" {
    pub fn dlopen(path: *const c_char, mode: c_int) -> *mut c_void;
    pub fn dlsym(handle: *mut c_void, name: *const c_char) -> *mut c_void;
    pub fn dlerror() -> *const c_char;
    pub fn dladdr(address: *const c_void, info: *mut LoadedAt) -> c_int;
    pub fn getpid() -> c_int;
    fn getenv(name: *const c_char) -> *const c_char;
    fn atoi(text: *const c_char) -> c_int;
    pub fn socket(domain: c_int, kind: c_int, protocol: c_int) -> c_int;
    pub fn bind(socket: c_int, address: *const c_void, length: u32) -> c_int;
    pub fn listen(socket: c_int, backlog: c_int) -> c_int;
    pub fn accept(socket: c_int, address: *mut c_void, length: *mut u32) -> c_int;
    fn read(descriptor: c_int, buffer: *mut c_void, count: usize) -> isize;
    fn write(descriptor: c_int, buffer: *const c_void, count: usize) -> isize;
    pub fn close(descriptor: c_int) -> c_int;
    #[cfg(target_vendor = "apple")]
    pub fn unlink(path: *const c_char) -> c_int;
    pub fn poll(descriptors: *mut Polled, count: c_uint, milliseconds: c_int) -> c_int;
    fn pthread_create(thread: *mut usize, attributes: *const c_void, run: extern "C" fn(*mut c_void) -> *mut c_void, argument: *mut c_void) -> c_int;
    fn pthread_mutex_init(mutex: *mut c_void, attributes: *const c_void) -> c_int;
    fn pthread_mutex_lock(mutex: *mut c_void) -> c_int;
    fn pthread_mutex_unlock(mutex: *mut c_void) -> c_int;
    fn pthread_cond_init(condition: *mut c_void, attributes: *const c_void) -> c_int;
    fn pthread_cond_wait(condition: *mut c_void, mutex: *mut c_void) -> c_int;
    fn pthread_cond_broadcast(condition: *mut c_void) -> c_int;
    fn clock_gettime(clock: c_int, moment: *mut Moment) -> c_int;
    #[cfg(target_os = "android")]
    fn __android_log_write(priority: c_int, tag: *const c_char, text: *const c_char) -> c_int;
}

/// The heap, the C library's, and the end of a panic: the app's at once, nothing unwound into the runtime.
#[cfg(not(test))]
mod heap {
    use core::alloc::{GlobalAlloc, Layout};
    use core::ffi::{c_int, c_void};

    unsafe extern "C" {
        fn malloc(size: usize) -> *mut c_void;
        fn calloc(count: usize, size: usize) -> *mut c_void;
        fn realloc(memory: *mut c_void, size: usize) -> *mut c_void;
        fn posix_memalign(memory: *mut *mut c_void, alignment: usize, size: usize) -> c_int;
        fn free(memory: *mut c_void);
        fn abort() -> !;
    }

    /// The most a block from malloc is aligned to on every device.
    const MALLOC_ALIGNS: usize = 16;

    struct Heap;

    unsafe impl GlobalAlloc for Heap {
        unsafe fn alloc(&self, layout: Layout) -> *mut u8 {
            if layout.align() <= MALLOC_ALIGNS {
                return unsafe { malloc(layout.size()) } as *mut u8;
            }
            let mut memory: *mut c_void = core::ptr::null_mut();
            if unsafe { posix_memalign(&mut memory, layout.align(), layout.size()) } == 0 { memory as *mut u8 } else { core::ptr::null_mut() }
        }

        unsafe fn alloc_zeroed(&self, layout: Layout) -> *mut u8 {
            if layout.align() <= MALLOC_ALIGNS {
                return unsafe { calloc(1, layout.size()) } as *mut u8;
            }
            let memory = unsafe { self.alloc(layout) };
            if !memory.is_null() {
                unsafe { core::ptr::write_bytes(memory, 0, layout.size()) };
            }
            memory
        }

        unsafe fn realloc(&self, memory: *mut u8, layout: Layout, size: usize) -> *mut u8 {
            if layout.align() <= MALLOC_ALIGNS {
                return unsafe { realloc(memory as *mut c_void, size) } as *mut u8;
            }
            let moved = unsafe { self.alloc(Layout::from_size_align_unchecked(size, layout.align())) };
            if !moved.is_null() {
                unsafe {
                    core::ptr::copy_nonoverlapping(memory, moved, layout.size().min(size));
                    self.dealloc(memory, layout);
                }
            }
            moved
        }

        unsafe fn dealloc(&self, memory: *mut u8, _layout: Layout) {
            unsafe { free(memory as *mut c_void) };
        }
    }

    #[global_allocator]
    static HEAP: Heap = Heap;

    #[panic_handler]
    fn panicked(_: &core::panic::PanicInfo<'_>) -> ! {
        unsafe { abort() }
    }
}

pub const POLL_IN: i16 = 1;
pub const RTLD_NOW: c_int = 2;
#[cfg(target_os = "android")]
pub const RTLD_NOLOAD: c_int = 4;
#[cfg(not(target_os = "android"))]
pub const RTLD_NOLOAD: c_int = 0x10;
/// Every image loaded, for dlsym.
#[cfg(target_os = "android")]
pub const RTLD_DEFAULT: *mut c_void = core::ptr::null_mut();
#[cfg(not(target_os = "android"))]
pub const RTLD_DEFAULT: *mut c_void = -2isize as *mut c_void;
#[cfg(target_os = "android")]
const CLOCK_MONOTONIC: c_int = 1;
#[cfg(not(target_os = "android"))]
const CLOCK_MONOTONIC: c_int = 6;

/// The variable's value, where the environment names one.
pub fn variable(name: &CStr) -> Option<&'static CStr> {
    let value = unsafe { getenv(name.as_ptr()) };
    if value.is_null() { None } else { Some(unsafe { CStr::from_ptr(value) }) }
}

/// The number a variable's value starts with, as C reads it (0 where it starts with none).
pub fn number(value: &CStr) -> c_int {
    unsafe { atoi(value.as_ptr()) }
}

/// The monotonic clock now, in milliseconds.
pub fn now_ms() -> i64 {
    let mut now = Moment { seconds: 0, nanoseconds: 0 };
    unsafe { clock_gettime(CLOCK_MONOTONIC, &mut now) };
    now.seconds * 1000 + now.nanoseconds / 1_000_000
}

/// Whether all of `buffer` was read from the descriptor before it ended or failed.
pub fn read_all(descriptor: c_int, buffer: &mut [u8]) -> bool {
    let mut at = 0;
    while at < buffer.len() {
        let read = unsafe { read(descriptor, buffer[at..].as_mut_ptr() as *mut c_void, buffer.len() - at) };
        if read <= 0 {
            return false;
        }
        at += read as usize;
    }
    true
}

/// Whether all of `bytes` was written to the descriptor before it failed.
pub fn write_all(descriptor: c_int, bytes: &[u8]) -> bool {
    let mut at = 0;
    while at < bytes.len() {
        let written = unsafe { write(descriptor, bytes[at..].as_ptr() as *const c_void, bytes.len() - at) };
        if written <= 0 {
            return false;
        }
        at += written as usize;
    }
    true
}

/// Starts `run` on a thread of its own, never joined.
pub fn spawn(run: extern "C" fn(*mut c_void) -> *mut c_void) {
    let mut thread = 0usize;
    unsafe { pthread_create(&mut thread, core::ptr::null(), run, core::ptr::null_mut()) };
}

/// Room for each system's pthread_mutex_t or pthread_cond_t, made ready by its init: Darwin's zeroed are not.
#[repr(C, align(8))]
struct Native(UnsafeCell<[u64; 8]>);

unsafe impl Sync for Native {}

impl Native {
    const fn new() -> Native {
        Native(UnsafeCell::new([0; 8]))
    }

    fn at(&self) -> *mut c_void {
        self.0.get() as *mut c_void
    }
}

/// A mutex, made ready once before any thread takes it.
pub struct Lock(Native);

/// A lock held until dropped.
pub struct Held<'a>(&'a Lock);

impl Lock {
    pub const fn new() -> Lock {
        Lock(Native::new())
    }

    pub fn ready(&self) {
        unsafe { pthread_mutex_init(self.0.at(), core::ptr::null()) };
    }

    pub fn hold(&self) -> Held<'_> {
        unsafe { pthread_mutex_lock(self.0.at()) };
        Held(self)
    }
}

impl Drop for Held<'_> {
    fn drop(&mut self) {
        unsafe { pthread_mutex_unlock((self.0).0.at()) };
    }
}

/// A condition threads wait on under a lock, made ready once before any waits.
pub struct Signal(Native);

impl Signal {
    pub const fn new() -> Signal {
        Signal(Native::new())
    }

    pub fn ready(&self) {
        unsafe { pthread_cond_init(self.0.at(), core::ptr::null()) };
    }

    /// Lets go of the held lock until woken, then holds it again.
    pub fn wait(&self, held: &Held<'_>) {
        unsafe { pthread_cond_wait(self.0.at(), (held.0).0.at()) };
    }

    pub fn wake_all(&self) {
        unsafe { pthread_cond_broadcast(self.0.at()) };
    }
}

/// Words written into a Vec, for the log: never alloc's format!, whose prebuilt code unwinds, so would link an unwinder's
/// personality the relay has none of.
pub struct Words(pub Vec<u8>);

impl core::fmt::Write for Words {
    fn write_str(&mut self, text: &str) -> core::fmt::Result {
        self.0.extend_from_slice(text.as_bytes());
        Ok(())
    }
}

/// Writes one line to the log.
pub fn log_line(words: core::fmt::Arguments<'_>) {
    let mut line = Words(Vec::new());
    if core::fmt::write(&mut line, words).is_err() {
        return;
    }
    let mut line = line.0;
    #[cfg(target_os = "android")]
    {
        line.push(0);
        unsafe { __android_log_write(4, c"passenger-relay".as_ptr(), line.as_ptr() as *const c_char) };
    }
    #[cfg(not(target_os = "android"))]
    {
        line.push(b'\n');
        write_all(2, &line);
    }
}

macro_rules! log {
    ($($words:tt)*) => {
        $crate::system::log_line(format_args!($($words)*))
    };
}

pub(crate) use log;
