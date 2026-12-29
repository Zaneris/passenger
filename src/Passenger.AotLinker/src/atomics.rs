// Atomic operations of Arm64, by the names Microsoft documents for them: a full barrier each, so a fence after what Rust's ordering
// alone leaves free.
use core::ffi::c_void;
use core::sync::atomic::{AtomicI32, AtomicI64, AtomicPtr, Ordering::SeqCst, fence};
macro_rules! whole { ($e:expr) => {{ let was = $e; fence(SeqCst); was }} }
#[unsafe(no_mangle)] pub extern "C" fn _InterlockedAnd(p: &AtomicI32, v: i32) -> i32 { whole!(p.fetch_and(v, SeqCst)) }
#[unsafe(no_mangle)] pub extern "C" fn _InterlockedOr(p: &AtomicI32, v: i32) -> i32 { whole!(p.fetch_or(v, SeqCst)) }
#[unsafe(no_mangle)] pub extern "C" fn _InterlockedExchange(p: &AtomicI32, v: i32) -> i32 { whole!(p.swap(v, SeqCst)) }
#[unsafe(no_mangle)] pub extern "C" fn _InterlockedExchangeAdd(p: &AtomicI32, v: i32) -> i32 { whole!(p.fetch_add(v, SeqCst)) }
#[unsafe(no_mangle)] pub extern "C" fn _InterlockedIncrement(p: &AtomicI32) -> i32 { whole!(p.fetch_add(1, SeqCst).wrapping_add(1)) }
#[unsafe(no_mangle)] pub extern "C" fn _InterlockedDecrement(p: &AtomicI32) -> i32 { whole!(p.fetch_sub(1, SeqCst).wrapping_sub(1)) }
#[unsafe(no_mangle)] pub extern "C" fn _InterlockedCompareExchange(p: &AtomicI32, to: i32, was: i32) -> i32 { whole!(p.compare_exchange(was, to, SeqCst, SeqCst).unwrap_or_else(|x| x)) }
#[unsafe(no_mangle)] pub extern "C" fn _InterlockedIncrement64(p: &AtomicI64) -> i64 { whole!(p.fetch_add(1, SeqCst).wrapping_add(1)) }
#[unsafe(no_mangle)] pub extern "C" fn _InterlockedDecrement64(p: &AtomicI64) -> i64 { whole!(p.fetch_sub(1, SeqCst).wrapping_sub(1)) }
#[unsafe(no_mangle)] pub extern "C" fn _InterlockedExchange64(p: &AtomicI64, v: i64) -> i64 { whole!(p.swap(v, SeqCst)) }
#[unsafe(no_mangle)] pub extern "C" fn _InterlockedExchangeAdd64(p: &AtomicI64, v: i64) -> i64 { whole!(p.fetch_add(v, SeqCst)) }
#[unsafe(no_mangle)] pub extern "C" fn _InterlockedCompareExchange64(p: &AtomicI64, to: i64, was: i64) -> i64 { whole!(p.compare_exchange(was, to, SeqCst, SeqCst).unwrap_or_else(|x| x)) }
#[unsafe(no_mangle)] pub extern "C" fn _InterlockedExchangePointer(p: &AtomicPtr<c_void>, v: *mut c_void) -> *mut c_void { whole!(p.swap(v, SeqCst)) }
#[unsafe(no_mangle)] pub extern "C" fn _InterlockedCompareExchangePointer(p: &AtomicPtr<c_void>, to: *mut c_void, was: *mut c_void) -> *mut c_void { whole!(p.compare_exchange(was, to, SeqCst, SeqCst).unwrap_or_else(|x| x)) }

/// Sixteen bytes, by the documentation of _InterlockedCompareExchange128: 1 and the new pair written where both halves are as expected,
/// else 0; what was there goes to `expected` either way. Sixteen-byte alignment is the caller's. A pair that differs is written back as it
/// was: only a pair whose store succeeds was read whole on every Arm64 processor.
#[unsafe(no_mangle)] pub unsafe extern "C" fn _InterlockedCompareExchange128(at: *mut i64, high: i64, low: i64, expected: *mut i64) -> u8 {
    let (was_low, was_high, same): (i64, i64, u32);
    unsafe {
        core::arch::asm!(
            "2: ldaxp {wl}, {wh}, [{at}]",
            "cmp {wl}, {el}",
            "ccmp {wh}, {eh}, #0, eq",
            "csel {nl}, {l}, {wl}, eq",
            "csel {nh}, {h}, {wh}, eq",
            "stlxp {t:w}, {nl}, {nh}, [{at}]",
            "cbnz {t:w}, 2b",
            "cset {same:w}, eq",
            at = in(reg) at, l = in(reg) low, h = in(reg) high, el = in(reg) expected.read(), eh = in(reg) expected.add(1).read(),
            wl = out(reg) was_low, wh = out(reg) was_high, nl = out(reg) _, nh = out(reg) _, t = out(reg) _, same = lateout(reg) same,
            options(nostack));
        fence(SeqCst);
        expected.write(was_low); expected.add(1).write(was_high);
    }
    same as u8
}
