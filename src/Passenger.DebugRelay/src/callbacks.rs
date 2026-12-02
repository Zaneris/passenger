//! The managed callbacks the runtime makes into the relay, each handed to Passenger with its arguments, or, while no
//! Passenger is there (and in a relay debugging its own app), logged and the app let go on.

use crate::com::{self, Guid, Hresult, IUNKNOWN, Method, Object, S_OK, method};
use crate::{link, wire};
use core::ffi::c_void;

/// ICorDebugManagedCallback, then 2, 3 and 4.
const INTERFACES: [Guid; 4] = [
    Guid(0x3D6F_5F60, 0x7538, 0x11D3, [0x8D, 0x5B, 0x00, 0x10, 0x4B, 0x35, 0xE7, 0xEF]),
    Guid(0x250E_5EEA, 0xDB5C, 0x4C76, [0xB6, 0xF3, 0x8C, 0x46, 0xF1, 0x2E, 0x32, 0x03]),
    Guid(0x264E_A0FC, 0x2591, 0x49AA, [0x86, 0x8E, 0x83, 0x5E, 0x65, 0x15, 0x32, 0x3F]),
    Guid(0x3229_11AE, 0x16A5, 0x49BA, [0x84, 0xA3, 0xED, 0x69, 0x67, 0x81, 0x38, 0xA3]),
];

/// Each callback's argument kinds (wire::callback's), by its interface and its place among the interface's methods.
const KINDS: [&[&[u8]]; 4] = [
    &[
        b"ooo", b"oooi", b"oo", b"ooi", b"ooo", b"ooo", b"o", b"o", b"oo", b"oo", b"oo", b"oo", b"oo", b"oo", b"oii", b"ooiss", b"ooiiss", b"oo", b"oo", b"oo",
        b"oo", b"o", b"oo", b"ooo", b"oooi", b"oooi",
    ],
    &[b"ooooi", b"ois", b"oi", b"oi", b"oooiii", b"ooii", b"ooo", b"ooo"],
    &[b"oo"],
    &[b"o", b"o", b"oobi"],
];

/// ICorDebugManagedCallback's ExitProcess, after which there is no process to go on.
const EXIT_PROCESS: usize = 7;
/// ICorDebugController's Continue.
const CONTINUE: usize = 4;

/// Each callback: its arguments as the runtime passes them, at most seven beside the object.
unsafe extern "system" fn forward<const INTERFACE: usize, const SLOT: usize>(_this: *mut c_void, a1: u64, a2: u64, a3: u64, a4: u64, a5: u64, a6: u64, a7: u64) -> Hresult {
    called(INTERFACE, SLOT, [a1, a2, a3, a4, a5, a6, a7])
}

fn called(interface: usize, slot: usize, arguments: [u64; 7]) -> Hresult {
    if link::local() || !link::open() {
        crate::system::log!("callback {}.{}", interface + 1, slot);
        go_on(interface, slot, &arguments);
        return S_OK;
    }
    link::send(&wire::callback(interface as u8 + 1, slot as u8, KINDS[interface][slot], &arguments));
    S_OK
}

/// Lets the app go on after a callback no one hears: Continue on the callback's controller, its first argument but
/// ICorDebugManagedCallback3's, whose first is its app domain's.
fn go_on(interface: usize, slot: usize, arguments: &[u64; 7]) {
    if interface == 0 && slot == EXIT_PROCESS {
        return;
    }
    let controller = (if interface == 2 { arguments[1] } else { arguments[0] }) as *mut c_void;
    if controller.is_null() {
        return;
    }
    unsafe {
        let resume: unsafe extern "system" fn(*mut c_void, i32) -> Hresult = com::slot(controller, CONTINUE);
        resume(controller, 0);
    }
}

/// Every interface's object asked for, from any of them.
unsafe extern "system" fn query(_this: *mut c_void, iid: *const Guid, out: *mut *mut c_void) -> Hresult {
    if iid.is_null() || out.is_null() {
        return com::E_POINTER;
    }
    let asked = unsafe { *iid };
    let found = if asked == IUNKNOWN { Some(0) } else { INTERFACES.iter().position(|interface| *interface == asked) };
    unsafe { *out = found.map_or(core::ptr::null_mut(), |i| OBJECTS[i].address()) };
    if found.is_some() { S_OK } else { com::E_NOINTERFACE }
}

macro_rules! table {
    ($interface:literal; $($slot:literal)*) => {
        [method!(query), method!(com::one), method!(com::one), $(method!(forward::<$interface, $slot>)),*]
    };
}

static TABLE_1: [Method; 3 + 26] = table!(0; 0 1 2 3 4 5 6 7 8 9 10 11 12 13 14 15 16 17 18 19 20 21 22 23 24 25);
static TABLE_2: [Method; 3 + 8] = table!(1; 0 1 2 3 4 5 6 7);
static TABLE_3: [Method; 3 + 1] = table!(2; 0);
static TABLE_4: [Method; 3 + 3] = table!(3; 0 1 2);

/// The object of each callback interface, the first the handler the runtime is given.
pub static OBJECTS: [Object; 4] = [
    Object { table: TABLE_1.as_ptr() },
    Object { table: TABLE_2.as_ptr() },
    Object { table: TABLE_3.as_ptr() },
    Object { table: TABLE_4.as_ptr() },
];

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn every_callback_has_its_kinds_and_a_method() {
        let tables = [TABLE_1.len(), TABLE_2.len(), TABLE_3.len(), TABLE_4.len()];
        for (interface, kinds) in KINDS.iter().enumerate() {
            assert_eq!(tables[interface], 3 + kinds.len(), "interface {} has a method without its kinds", interface + 1);
            for kind in kinds.iter() {
                assert!(kind.len() <= 7 && kind.iter().all(|k| b"oisb".contains(k)), "{} is no callback's kinds", String::from_utf8_lossy(kind));
            }
        }
    }

    #[test]
    fn each_interface_is_answered_by_its_own_object() {
        for (i, interface) in INTERFACES.iter().enumerate() {
            let mut out = core::ptr::null_mut();
            assert_eq!(unsafe { query(OBJECTS[0].address(), interface, &mut out) }, S_OK);
            assert_eq!(out, OBJECTS[i].address(), "ICorDebugManagedCallback{} is not its own object", i + 1);
        }
        let mut out = core::ptr::null_mut();
        assert_eq!(unsafe { query(OBJECTS[3].address(), &IUNKNOWN, &mut out) }, S_OK);
        assert_eq!(out, OBJECTS[0].address(), "IUnknown is not the handler's");
        assert_eq!(unsafe { query(OBJECTS[0].address(), &com::ICORDEBUG, &mut out) }, com::E_NOINTERFACE);
        assert!(out.is_null());
    }
}
