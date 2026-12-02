//! Passenger's debug relay. Loaded into a .NET app on a device as its runtime's profiler (DllGetClassObject), it makes
//! the runtime's own ICorDebug for this process and carries its calls and callbacks to Passenger over one stream
//! (wire.rs): a call of any method of an object it handed out, and the other way each managed callback with its
//! arguments. It knows nothing of ICorDebug's methods beyond the callbacks' argument kinds, so the engine stays in
//! Passenger. Built on core and alloc alone, over the C library (system.rs), alike on every device.
#![cfg_attr(not(test), no_std)]

extern crate alloc;

mod callbacks;
mod com;
mod cordebug;
mod link;
mod system;
mod wire;

use com::{Guid, Hresult, ICLASSFACTORY, IUNKNOWN, Method, Object, S_OK, method};
use core::ffi::c_void;

/// What the profiler is asked for as: ICorProfilerCallback and ICorProfilerCallback2.
const PROFILER_INTERFACES: [Guid; 3] = [
    IUNKNOWN,
    Guid(0x176F_BED1, 0xA55C, 0x4796, [0x98, 0xCA, 0xA9, 0xDA, 0x0E, 0xF8, 0x83, 0xE7]),
    Guid(0x8A8C_C829, 0xCCF2, 0x49FE, [0xBB, 0xAE, 0x0F, 0x02, 0x22, 0x28, 0x07, 0x1A]),
];

/// ICorProfilerCallback2's methods and room beyond them, each answered with nothing to do but Initialize.
const PROFILER_METHODS: usize = 160;
const INITIALIZE: usize = 3;

/// The relay starting as the runtime starts its profiler: ICorDebug made, then Passenger waited for, and the runtime
/// held until Passenger attached and said go, so no module loads before its breakpoints. PASSENGER_DEBUG_LOCAL=1
/// debugs the app from inside instead. Whatever fails, the app goes on undebugged.
fn start() -> Hresult {
    let local = system::variable(c"PASSENGER_DEBUG_LOCAL").is_some_and(|local| local.to_bytes().first() == Some(&b'1'));
    link::ready(local);
    let wait_ms = system::variable(c"PASSENGER_DEBUG_WAIT_MS").map_or(60000, system::number);
    if cordebug::create() < 0 {
        return S_OK;
    }
    if local {
        cordebug::attach_locally();
        return S_OK;
    }
    if !link::wait_for_passenger(wait_ms) {
        return S_OK;
    }
    link::send(&wire::hello(unsafe { system::getpid() } as u32, cordebug::cordebug() as u64, callbacks::OBJECTS[0].address() as u64));
    link::serve();
    link::wait_to_go();
    system::log!("startup goes on");
    S_OK
}

unsafe extern "system" fn initialize(_this: *mut c_void, _info: *mut c_void) -> Hresult {
    start()
}

unsafe extern "system" fn query_profiler(this: *mut c_void, iid: *const Guid, out: *mut *mut c_void) -> Hresult {
    unsafe { com::answer(this, iid, out, &PROFILER_INTERFACES) }
}

unsafe extern "system" fn query_factory(this: *mut c_void, iid: *const Guid, out: *mut *mut c_void) -> Hresult {
    unsafe { com::answer(this, iid, out, &[IUNKNOWN, ICLASSFACTORY]) }
}

unsafe extern "system" fn create_instance(_this: *mut c_void, _outer: *mut c_void, iid: *const Guid, out: *mut *mut c_void) -> Hresult {
    unsafe { query_profiler(PROFILER.address(), iid, out) }
}

static PROFILER_TABLE: [Method; PROFILER_METHODS] = {
    let mut table = [method!(com::nothing); PROFILER_METHODS];
    table[0] = method!(query_profiler);
    table[1] = method!(com::one);
    table[2] = method!(com::one);
    table[INITIALIZE] = method!(initialize);
    table
};

static FACTORY_TABLE: [Method; 5] = [method!(query_factory), method!(com::one), method!(com::one), method!(create_instance), method!(com::nothing)];

static PROFILER: Object = Object { table: PROFILER_TABLE.as_ptr() };
static FACTORY: Object = Object { table: FACTORY_TABLE.as_ptr() };

/// The runtime's way in: the factory of the profiler, whatever class it is asked as.
///
/// # Safety
/// `iid` and `out` are null or the runtime's, an interface's id to read and a place to write.
#[unsafe(no_mangle)]
pub unsafe extern "system" fn DllGetClassObject(_class: *const Guid, iid: *const Guid, out: *mut *mut c_void) -> Hresult {
    unsafe { query_factory(FACTORY.address(), iid, out) }
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn the_factory_makes_the_profiler_the_runtime_asks_for() {
        let mut factory = core::ptr::null_mut();
        assert_eq!(unsafe { DllGetClassObject(core::ptr::null(), &ICLASSFACTORY, &mut factory) }, S_OK);
        assert_eq!(factory, FACTORY.address());
        let create: unsafe extern "system" fn(*mut c_void, *mut c_void, *const Guid, *mut *mut c_void) -> Hresult = unsafe { com::slot(factory, 3) };
        let mut profiler = core::ptr::null_mut();
        assert_eq!(unsafe { create(factory, core::ptr::null_mut(), &PROFILER_INTERFACES[2], &mut profiler) }, S_OK);
        assert_eq!(profiler, PROFILER.address(), "ICorProfilerCallback2 was not the profiler");
        let newer = Guid(0x4FD2_ED52, 0x7731, 0x4B8D, [0x94, 0x69, 0x03, 0xD2, 0xCC, 0x30, 0x86, 0xC5]);
        assert_eq!(unsafe { create(factory, core::ptr::null_mut(), &newer, &mut profiler) }, com::E_NOINTERFACE, "a callback the relay lacks was answered");
        assert!(profiler.is_null());
    }
}
