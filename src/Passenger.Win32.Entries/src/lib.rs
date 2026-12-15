//! The functions of Windows' libraries that Passenger.Win32 answers, each exported by its own name: a P/Invoke that names
//! one finds it here, and it jumps to the managed answer whose address the table holds, its arguments as they came. The
//! names come from the built answers (Passenger.WinFormsPatch writes them where PASSENGER_WIN32_ENTRIES says), in the order
//! the answers fill the table in.

#![no_std]

use core::arch::naked_asm;

// The library every one of Apple's systems loads another with.
#[cfg(target_vendor = "apple")]
#[link(name = "System")]
unsafe extern "C" {}

/// Nothing here panics; a library of core alone has to say what one would do.
#[panic_handler]
fn panic(_: &core::panic::PanicInfo) -> ! {
    loop {}
}

macro_rules! entries {
    ($count:literal: $($at:literal $name:ident)*) => {
        static mut TABLE: [usize; $count] = [0; $count];

        /// The table, for answers of as many functions as it has room for; null for any other, built apart from these.
        ///
        /// # Safety
        /// The caller fills it before any function here is called, and never after.
        #[unsafe(no_mangle)]
        pub unsafe extern "C" fn passenger_win32_table(count: i32) -> *mut usize {
            if count == $count { (&raw mut TABLE).cast() } else { core::ptr::null_mut() }
        }

        $(
            /// # Safety
            /// Called as Windows' own function of this name is.
            #[unsafe(naked)]
            #[unsafe(no_mangle)]
            pub unsafe extern "C" fn $name() {
                jump!($at)
            }
        )*
    };
}

#[cfg(all(target_arch = "aarch64", target_vendor = "apple"))]
macro_rules! jump {
    ($at:literal) => {
        naked_asm!(
            "adrp x16, {table}@PAGE + {at}",
            "ldr x16, [x16, {table}@PAGEOFF + {at}]",
            "br x16",
            table = sym TABLE,
            at = const $at * 8,
        )
    };
}

#[cfg(all(target_arch = "aarch64", not(target_vendor = "apple")))]
macro_rules! jump {
    ($at:literal) => {
        naked_asm!(
            "adrp x16, {table} + {at}",
            "ldr x16, [x16, :lo12:{table} + {at}]",
            "br x16",
            table = sym TABLE,
            at = const $at * 8,
        )
    };
}

#[cfg(target_arch = "x86_64")]
macro_rules! jump {
    ($at:literal) => {
        naked_asm!("jmp qword ptr [rip + {table} + {at}]", table = sym TABLE, at = const $at * 8)
    };
}

include!(env!("PASSENGER_WIN32_ENTRIES"));
