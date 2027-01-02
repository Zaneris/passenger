//! What Microsoft's static C++ runtime gives a program or library published with native AOT, for x64 and Arm64, linked in its place by
//! the package Passenger.AotLinker (#3781). Everything else such a program asks for, Windows has.
//!
//! `new` and `delete`, the stack checks and the load configuration are ported from AotAnywhere's aotanywhere-msvc-glue.c, MIT:
//! Copyright (c) Michal Strehovsky (original PublishAotCross), Copyright (c) 2025-2026 Stuart Lang (AotAnywhere).
//! The start, thread-local storage, the stack's probe and the stack check while an exception passes are written from what .NET's own MIT libraries hold
//! (their unwind data and code) and what Microsoft documents, never from Microsoft's runtime.
#![no_std]
#![allow(non_snake_case, non_upper_case_globals, non_camel_case_types)]
use core::arch::{asm, global_asm};
use core::ffi::c_void;
use core::sync::atomic::{AtomicBool, AtomicU64, Ordering::{Relaxed, SeqCst}};

#[panic_handler]
fn stopped(_: &core::panic::PanicInfo) -> ! { fail_fast(7) }

type Init = Option<unsafe extern "C" fn()>;
type InitE = Option<unsafe extern "C" fn() -> i32>;
type TlsInit = Option<unsafe extern "C" fn(*mut c_void, u32, *mut c_void)>;
#[repr(C)] struct Onexit([*mut c_void; 3]);
unsafe extern "C" {
    fn abort() -> !;
    fn exit(code: i32) -> !;
    fn malloc(size: usize) -> *mut c_void;
    fn free(at: *mut c_void);
    fn _crt_atexit(f: Init) -> i32;
    fn _configure_wide_argv(mode: i32) -> i32;
    fn _initialize_wide_environment() -> i32;
    fn _initialize_onexit_table(t: *mut Onexit) -> i32;
    fn _register_onexit_function(t: *mut Onexit, f: Init) -> i32;
    fn _execute_onexit_table(t: *mut Onexit) -> i32;
    fn _set_app_type(kind: i32);
    fn _initterm(from: *const Init, to: *const Init);
    fn _initterm_e(from: *const InitE, to: *const InitE) -> i32;
    fn __p___argc() -> *mut i32;
    fn __p___wargv() -> *mut *mut *mut u16;
    fn SystemFunction036(at: *mut c_void, length: u32) -> u8;
    static __ImageBase: u8;
}

/// __fastfail: the system ends the process at once, whatever handlers it has, saying why.
fn fail_fast(why: u32) -> ! {
    #[cfg(target_arch = "x86_64")] unsafe { asm!("int 0x29", in("ecx") why, options(noreturn, nostack)) }
    #[cfg(target_arch = "aarch64")] unsafe { asm!("brk #0xF003", in("w0") why, options(noreturn, nostack)) }
}

// ---- what runs as the program or library starts, between the first and last of each kind
#[unsafe(link_section = ".CRT$XIA")] #[used] static xi_a: InitE = None;
#[unsafe(link_section = ".CRT$XIZ")] #[used] static xi_z: InitE = None;
#[unsafe(link_section = ".CRT$XCA")] #[used] static xc_a: Init = None;
#[unsafe(link_section = ".CRT$XCZ")] #[used] static xc_z: Init = None;
#[unsafe(link_section = ".CRT$XDA")] #[used] static xd_a: Init = None;
#[unsafe(link_section = ".CRT$XDZ")] #[used] static xd_z: Init = None;

static IS_LIBRARY: AtomicBool = AtomicBool::new(false);
static mut at_exit: Onexit = Onexit([core::ptr::null_mut(); 3]);

/// A program's start. A library has no wmain, and a program no DllMain: what is lacking is named for the linker, and never called.
mod program {
    use super::*;
    unsafe extern "C" { fn wmain(argc: i32, argv: *mut *mut u16) -> i32; }
    #[unsafe(no_mangle)]
    pub unsafe extern "C" fn wmainCRTStartup() -> u32 {
        unsafe {
            cookie_made();
            let base = &raw const __ImageBase;
            let subsystem = base.add(base.add(0x3c).cast::<u32>().read_unaligned() as usize + 24 + 68).cast::<u16>().read_unaligned();
            _set_app_type(if subsystem == 2 { 2 } else { 1 });
            if _configure_wide_argv(1) != 0 || _initialize_wide_environment() != 0 { exit(255); }
            if _initterm_e(&raw const xi_a, &raw const xi_z) != 0 { exit(255); }
            _initterm(&raw const xc_a, &raw const xc_z);
            exit(wmain(*__p___argc(), *__p___wargv()))
        }
    }
}

mod library {
    use super::*;
    unsafe extern "system" { fn DllMain(module: *mut c_void, reason: u32, reserved: *mut c_void) -> i32; }
    #[unsafe(no_mangle)]
    pub unsafe extern "system" fn _DllMainCRTStartup(module: *mut c_void, reason: u32, reserved: *mut c_void) -> i32 {
        unsafe {
            if reason == 1 {
                cookie_made();
                IS_LIBRARY.store(true, SeqCst);
                if _initialize_onexit_table(&raw mut at_exit) != 0 || _initterm_e(&raw const xi_a, &raw const xi_z) != 0 { return 0; }
                _initterm(&raw const xc_a, &raw const xc_z);
            }
            let said = DllMain(module, reason, reserved);
            if reason == 0 || (reason == 1 && said == 0) {
                // The process is ending where reserved is given: nothing of ours is safe to run then.
                if reserved.is_null() || reason == 1 { _execute_onexit_table(&raw mut at_exit); }
            }
            said
        }
    }
}

#[unsafe(no_mangle)] pub unsafe extern "C" fn atexit(f: Init) -> i32 {
    unsafe { if IS_LIBRARY.load(Relaxed) { _register_onexit_function(&raw mut at_exit, f) } else { _crt_atexit(f) } }
}

// ---- the stack cookie
const FIRST: u64 = 0x0000_2B99_2DDF_A232;
#[unsafe(no_mangle)] pub static __security_cookie: AtomicU64 = AtomicU64::new(FIRST);
#[unsafe(no_mangle)] pub static __security_cookie_complement: AtomicU64 = AtomicU64::new(!FIRST);

#[inline(always)]
unsafe fn cookie_made() {
    // The loader makes one too, as the load configuration names it.
    if __security_cookie.load(Relaxed) != FIRST { __security_cookie_complement.store(!__security_cookie.load(Relaxed), SeqCst); return; }
    let mut cookie = 0u64;
    if unsafe { SystemFunction036((&raw mut cookie).cast(), 8) } == 0 { fail_fast(7) }
    cookie &= 0x0000_FFFF_FFFF_FFFF;
    if cookie == 0 || cookie == FIRST { cookie = FIRST ^ 0x5A5A; }
    __security_cookie.store(cookie, SeqCst);
    __security_cookie_complement.store(!cookie, SeqCst);
}

/// What the system hands a frame's handler of an exception passing, as winnt.h documents it (DISPATCHER_CONTEXT), its first fields on both processors.
#[repr(C)] pub struct Dispatcher { control_pc: u64, image_base: u64, function_entry: *const u32, establisher_frame: u64, target: u64, context: *mut c_void, handler: *mut c_void, handler_data: *const i32 }

/// Whether a frame's cookie is whole, as an exception passes it: the frame's own end, which checks it, is never reached then.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn __GSHandlerCheck(_: *mut c_void, establisher: u64, _: *mut c_void, d: &Dispatcher) -> i32 {
    #[cfg(not(feature = "unchecked"))] unsafe { frame_checked(establisher, d, d.handler_data) }
    #[cfg(feature = "unchecked")] let _ = (establisher, d);
    1
}

/// The same for a frame with handlers of its own, whose data come first: a count of scopes, four words each, then the cookie's place.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn __GSHandlerCheck_SEH(record: *mut c_void, establisher: u64, context: *mut c_void, d: &Dispatcher) -> i32 {
    unsafe extern "C" { fn __C_specific_handler(r: *mut c_void, e: u64, c: *mut c_void, d: &Dispatcher) -> i32; }
    unsafe {
        frame_checked(establisher, d, d.handler_data.add(1 + 4 * *d.handler_data as usize));
        __C_specific_handler(record, establisher, context, d)
    }
}

#[cfg(target_arch = "x86_64")]
unsafe fn frame_checked(establisher: u64, d: &Dispatcher, data: *const i32) {
    unsafe {
        let word = *data;
        let base = if word & 4 != 0 { (establisher as i64 + *data.add(1) as i64) & -(*data.add(2) as i64) } else { establisher as i64 };
        let held = ((base + (word & !7) as i64) as *const u64).read_unaligned();
        // The unwind information's fourth byte: the frame register, and how far it stands above the frame in sixteens.
        let unwind = (d.image_base + *d.function_entry.add(2) as u64) as *const u8;
        let register = *unwind.add(3);
        let mixed = if register & 15 != 0 { establisher + (register & 0xF0) as u64 } else { establisher };
        if held ^ mixed != __security_cookie.load(Relaxed) { fail_fast(2) }
    }
}

#[cfg(target_arch = "aarch64")]
unsafe fn frame_checked(establisher: u64, _: &Dispatcher, data: *const i32) {
    unsafe {
        // __security_push_cookie wrote the stack pointer less the cookie, eight bytes above that stack pointer.
        let at = (establisher as i64 + (*data & !7) as i64) as u64;
        if (at as *const u64).read().wrapping_add(__security_cookie.load(Relaxed)) != at - 8 { fail_fast(2) }
    }
}

/// The start of what a program or library doesn't have (`wmain`, `DllMain`), by the linker's /alternatename.
#[unsafe(no_mangle)] pub extern "C" fn passenger_aot_absent() -> ! { fail_fast(7) }

// Three that an app's own code may bring itself, as C compiled with /Zl does the first: the linker takes these for `_fltused`, `_purecall`
// and `__chkstk` by its /alternatename, and only where nobody else has them.
#[unsafe(no_mangle)] pub static passenger_aot_fltused: i32 = 0x9875;
/// What a call of a function with no body comes to.
#[unsafe(no_mangle)] pub extern "C" fn passenger_aot_purecall() -> ! { unsafe { abort() } }
#[unsafe(no_mangle)] pub extern "C" fn __report_rangecheckfailure() -> ! { fail_fast(8) }

// ---- thread-local storage: each thread's own is made as it starts, or at its first use where it began before the library came
unsafe extern "C" { fn passenger_aot_tls_guard() -> *mut u8; }

#[unsafe(no_mangle)] pub unsafe extern "C" fn __dyn_tls_on_demand_init() {
    unsafe {
        let guard = passenger_aot_tls_guard();
        if guard.read() != 0 { return; }
        guard.write(1);
        let mut at = (&raw const xd_a).add(1);
        while at < &raw const xd_z { if let Some(f) = at.read_volatile() { f() } at = at.add(1); }
    }
}
#[unsafe(no_mangle)] pub unsafe extern "C" fn __dyn_tls_init(_: *mut c_void, reason: u32, _: *mut c_void) {
    if reason == 1 || reason == 2 { unsafe { __dyn_tls_on_demand_init() } }
}
#[unsafe(link_section = ".CRT$XLC")] #[used] static at_thread: TlsInit = Some(__dyn_tls_init);

#[cfg(target_arch = "x86_64")]
global_asm!(r#"
    .text
    .globl passenger_aot_tls_guard
    .p2align 4
passenger_aot_tls_guard:
    mov eax, dword ptr [rip + _tls_index]
    mov rcx, qword ptr gs:[0x58]
    mov rax, qword ptr [rcx + rax*8]
    lea rax, [rax + __tls_guard@SECREL32]
    ret
    // Called with the function's answer already in rax, so it touches rcx and the flags alone.
    .globl __security_check_cookie
    .p2align 4
__security_check_cookie:
    cmp rcx, qword ptr [rip + __security_cookie]
    jne 1f
    ret
1:  mov ecx, 2
    int 0x29
    // Before a frame of a page or more: rax holds its size, and nothing but r10, r11 and the flags may change. Windows grows a stack by a touch
    // of the page below its lowest, so each down to the frame's end is touched in turn; a frame larger than what is left meets the stack's end.
    .globl passenger_aot_chkstk
    .p2align 4
passenger_aot_chkstk:
    lea r11, [rsp + 8]
    sub r11, rax
    jae 1f
    xor r11d, r11d
1:  mov r10, qword ptr gs:[0x10]
    cmp r11, r10
    jae 3f
    and r11, -4096
2:  sub r10, 4096
    test byte ptr [r10], r10b
    cmp r10, r11
    ja 2b
3:  ret
    .p2align 4
passenger_aot_check_passes:
    ret
    .p2align 4
passenger_aot_dispatch_goes:
    jmp rax
"#);

#[cfg(target_arch = "aarch64")]
global_asm!(r#"
    .text
    .globl passenger_aot_tls_guard
    .p2align 2
passenger_aot_tls_guard:
    adrp x8, _tls_index
    ldr w8, [x8, :lo12:_tls_index]
    ldr x9, [x18, #0x58]
    ldr x9, [x9, x8, lsl #3]
    add x9, x9, :secrel_hi12:__tls_guard
    add x0, x9, :secrel_lo12:__tls_guard
    ret
    .globl __security_push_cookie
    .p2align 2
__security_push_cookie:
    sub sp, sp, #16
    adrp x17, __security_cookie
    ldr x17, [x17, :lo12:__security_cookie]
    sub x17, sp, x17
    str x17, [sp, #8]
    ret
    .globl __security_pop_cookie
    .p2align 2
__security_pop_cookie:
    adrp x17, __security_cookie
    ldr x16, [sp, #8]
    ldr x17, [x17, :lo12:__security_cookie]
    sub x16, sp, x16
    cmp x16, x17
    b.ne 1f
    add sp, sp, #16
    ret
1:  mov w0, #2
    brk #0xF003
    // As on x64: x15 holds the frame's size in sixteens, and nothing but x16, x17 and the flags may change.
    .globl passenger_aot_chkstk
    .p2align 2
passenger_aot_chkstk:
    subs x16, sp, x15, uxtx #4
    csel x16, xzr, x16, lo
    ldr x17, [x18, #0x10]
    cmp x16, x17
    b.hs 3f
    and x16, x16, #0xFFFFFFFFFFFFF000
2:  sub x17, x17, #4096
    ldrb wzr, [x17]
    cmp x17, x16
    b.hi 2b
3:  ret
    .p2align 2
passenger_aot_check_passes:
    ret
    .p2align 2
passenger_aot_dispatch_goes:
    br x9
"#);

global_asm!(r#"
    .section .00cfg,"dr"
    .globl __guard_check_icall_fptr
    .p2align 3
__guard_check_icall_fptr:
    .quad passenger_aot_check_passes
    .globl __guard_dispatch_icall_fptr
__guard_dispatch_icall_fptr:
    .quad passenger_aot_dispatch_goes

    .section .tls,"dw"
    .p2align 4
passenger_aot_tls_start:
    .quad 0
    .section .tls$,"dw"
    .globl __tls_guard
__tls_guard:
    .byte 0
    .section .tls$ZZZ,"dw"
passenger_aot_tls_end:
    .quad 0
    .section .CRT$XLA,"dr"
    .p2align 3
passenger_aot_xl_a:
    .quad 0
    .section .CRT$XLZ,"dr"
    .p2align 3
    .quad 0
    .bss
    .globl _tls_index
    .p2align 2
_tls_index:
    .zero 4
    .section .rdata$T,"dr"
    .globl _tls_used
    .p2align 3
_tls_used:
    .quad passenger_aot_tls_start
    .quad passenger_aot_tls_end
    .quad _tls_index
    .quad passenger_aot_xl_a + 8
    .long 0
    .long 0

    .section .rdata,"dr"
    .p2align 3
    .globl _load_config_used
_load_config_used:
    .long 0x140
    .zero 0x54
    .quad __security_cookie
    .zero 0x10
    .quad __guard_check_icall_fptr
    .quad __guard_dispatch_icall_fptr
    .quad __guard_fids_table
    .quad __guard_fids_count
    .long __guard_flags
    .zero 0xC
    .quad __guard_iat_table
    .quad __guard_iat_count
    .quad __guard_longjmp_table
    .quad __guard_longjmp_count
    .zero 0x48
    .quad __guard_eh_cont_table
    .quad __guard_eh_cont_count
    .zero 0x28
    .text
"#);

#[cfg(target_arch = "aarch64")]
mod atomics;

// ---- new and delete, by the names Microsoft's compiler gives them
unsafe fn made(size: usize) -> *mut c_void { unsafe { let at = malloc(size.max(1)); if at.is_null() { fail_fast(7) } at } }
#[unsafe(export_name = "??2@YAPEAX_K@Z")] pub unsafe extern "C" fn new(size: usize) -> *mut c_void { unsafe { made(size) } }
#[unsafe(export_name = "??_U@YAPEAX_K@Z")] pub unsafe extern "C" fn new_array(size: usize) -> *mut c_void { unsafe { made(size) } }
#[unsafe(export_name = "??2@YAPEAX_KAEBUnothrow_t@std@@@Z")] pub unsafe extern "C" fn new_or_null(size: usize, _: *const c_void) -> *mut c_void { unsafe { malloc(size.max(1)) } }
#[unsafe(export_name = "??_U@YAPEAX_KAEBUnothrow_t@std@@@Z")] pub unsafe extern "C" fn new_array_or_null(size: usize, _: *const c_void) -> *mut c_void { unsafe { malloc(size.max(1)) } }
#[unsafe(export_name = "??3@YAXPEAX@Z")] pub unsafe extern "C" fn delete(at: *mut c_void) { unsafe { free(at) } }
#[unsafe(export_name = "??3@YAXPEAX_K@Z")] pub unsafe extern "C" fn delete_sized(at: *mut c_void, _: usize) { unsafe { free(at) } }
#[unsafe(export_name = "??_V@YAXPEAX@Z")] pub unsafe extern "C" fn delete_array(at: *mut c_void) { unsafe { free(at) } }
#[unsafe(export_name = "??_V@YAXPEAX_K@Z")] pub unsafe extern "C" fn delete_array_sized(at: *mut c_void, _: usize) { unsafe { free(at) } }
#[unsafe(export_name = "?nothrow@std@@3Unothrow_t@1@B")] pub static nothrow: u8 = 0;
