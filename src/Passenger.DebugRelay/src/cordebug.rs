//! The runtime's own ICorDebug for this process, made through the DBI beside the runtime, and, debugging its own app,
//! attached to it here.

use crate::callbacks;
use crate::com::{self, E_FAIL, Hresult, ICORDEBUG};
use crate::system::{self, LoadedAt, log};
use alloc::boxed::Box;
use alloc::vec::Vec;
use core::ffi::{CStr, c_char, c_int, c_void};
use core::sync::atomic::{AtomicPtr, Ordering};

#[cfg(target_os = "android")]
mod names {
    pub const RUNTIME: &core::ffi::CStr = c"libcoreclr.so";
    pub const DBI: &core::ffi::CStr = c"libmscordbi.so";
    pub const DAC: &[u8] = b"libmscordaccore.so";
}

#[cfg(not(target_os = "android"))]
mod names {
    pub const RUNTIME: &core::ffi::CStr = c"libcoreclr.dylib";
    pub const DBI: &core::ffi::CStr = c"libmscordbi.dylib";
    pub const DAC: &[u8] = b"libmscordaccore.dylib";
}

static CORDEBUG: AtomicPtr<c_void> = AtomicPtr::new(core::ptr::null_mut());

/// ICorDebug's Initialize, SetManagedHandler and DebugActiveProcess.
const INITIALIZE: usize = 3;
const SET_MANAGED_HANDLER: usize = 5;
const DEBUG_ACTIVE_PROCESS: usize = 8;
const DLL_PROCESS_ATTACH: u32 = 1;
/// CorDebugVersion_4_0.
const DEBUGGER_VERSION: c_int = 4;

pub fn cordebug() -> *mut c_void {
    CORDEBUG.load(Ordering::Relaxed)
}

/// The DAC's path beside the DBI's, in UTF-16 as the DBI takes paths: each byte of the DBI's folder as a unit, up to 1,000
/// of them, then the DAC's name, ended by a 0.
pub fn dac_path(dbi: &[u8], dac: &[u8]) -> Vec<u16> {
    let folder = dbi.iter().rposition(|byte| *byte == b'/').map_or(0, |slash| slash + 1);
    let mut path: Vec<u16> = dbi[..folder].iter().take(1000).map(|byte| *byte as u16).collect();
    let room = 1020 - path.len();
    path.extend(dac.iter().take(room).map(|byte| *byte as u16));
    path.push(0);
    path
}

fn said(text: *const c_char) -> &'static str {
    if text.is_null() { "" } else { unsafe { CStr::from_ptr(text) }.to_str().unwrap_or("?") }
}

/// Makes the runtime's ICorDebug for this process; whether it was made, as an HRESULT.
pub fn create() -> Hresult {
    unsafe {
        let dbi = system::dlopen(names::DBI.as_ptr(), system::RTLD_NOW);
        if dbi.is_null() {
            log!("dlopen {}: {}", said(names::DBI.as_ptr()), said(system::dlerror()));
            return E_FAIL;
        }
        // The DBI starts its platform layer and its transport in DllMain, which only a PAL loader calls.
        let entry = system::dlsym(dbi, c"DllMain".as_ptr());
        let make = system::dlsym(dbi, c"CoreCLRCreateCordbObject3".as_ptr());
        let runtime = system::dlopen(names::RUNTIME.as_ptr(), system::RTLD_NOW | system::RTLD_NOLOAD);
        // A runtime linked into the executable (iOS's static linking) is found among everything loaded.
        let runtime_symbol = system::dlsym(if runtime.is_null() { system::RTLD_DEFAULT } else { runtime }, c"coreclr_initialize".as_ptr());
        let mut runtime_at = LoadedAt { file: core::ptr::null(), base: core::ptr::null_mut(), symbol: core::ptr::null(), address: core::ptr::null_mut() };
        let mut dbi_at = LoadedAt { file: core::ptr::null(), base: core::ptr::null_mut(), symbol: core::ptr::null(), address: core::ptr::null_mut() };
        if entry.is_null() || make.is_null() || runtime_symbol.is_null() || system::dladdr(runtime_symbol, &mut runtime_at) == 0 || system::dladdr(make, &mut dbi_at) == 0 {
            log!("no DBI entry points or runtime");
            return E_FAIL;
        }
        let entry: unsafe extern "C" fn(*mut c_void, u32, *mut c_void) -> c_int = core::mem::transmute(entry);
        if entry(dbi, DLL_PROCESS_ATTACH, core::ptr::null_mut()) == 0 {
            log!("the DBI's DllMain failed");
            return E_FAIL;
        }
        // Kept for the app's life, as the DBI may hold on to it.
        let dac: &'static [u16] = Box::leak(dac_path(if dbi_at.file.is_null() { b"" } else { CStr::from_ptr(dbi_at.file).to_bytes() }, names::DAC).into_boxed_slice());
        let make: unsafe extern "C" fn(c_int, u32, *const u16, *const u16, *mut c_void, *mut *mut c_void) -> Hresult = core::mem::transmute(make);
        let mut unknown: *mut c_void = core::ptr::null_mut();
        let made = make(DEBUGGER_VERSION, system::getpid() as u32, core::ptr::null(), dac.as_ptr(), runtime_at.base, &mut unknown);
        if made < 0 || unknown.is_null() {
            log!("CoreCLRCreateCordbObject3: {:#x}", made as u32);
            return if made < 0 { made } else { E_FAIL };
        }
        let mut cordebug: *mut c_void = core::ptr::null_mut();
        let found = com::query(unknown, &ICORDEBUG, &mut cordebug);
        CORDEBUG.store(cordebug, Ordering::Relaxed);
        log!("ICorDebug for pid {}: {:#x} (runtime at {:p}, DBI {})", system::getpid(), found as u32, runtime_at.base, said(dbi_at.file));
        found
    }
}

/// Debugs the app from inside, the callbacks logged and let go on: a check of the relay with no Passenger.
pub fn attach_locally() {
    let cordebug = cordebug();
    unsafe {
        let initialize: unsafe extern "system" fn(*mut c_void) -> Hresult = com::slot(cordebug, INITIALIZE);
        log!("Initialize: {:#x}", initialize(cordebug) as u32);
        let handle: unsafe extern "system" fn(*mut c_void, *mut c_void) -> Hresult = com::slot(cordebug, SET_MANAGED_HANDLER);
        log!("SetManagedHandler: {:#x}", handle(cordebug, callbacks::OBJECTS[0].address()) as u32);
        let mut process: *mut c_void = core::ptr::null_mut();
        let attach: unsafe extern "system" fn(*mut c_void, u32, c_int, *mut *mut c_void) -> Hresult = com::slot(cordebug, DEBUG_ACTIVE_PROCESS);
        log!("DebugActiveProcess: {:#x}", attach(cordebug, system::getpid() as u32, 0, &mut process) as u32);
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn the_dac_is_named_beside_the_dbi_in_utf16() {
        let path = dac_path(b"/data/app/lib/arm64/libmscordbi.so", b"libmscordaccore.so");
        assert_eq!(String::from_utf16(&path[..path.len() - 1]).unwrap(), "/data/app/lib/arm64/libmscordaccore.so");
        assert_eq!(path.last(), Some(&0), "the path does not end in a 0");
        assert_eq!(dac_path(b"libmscordbi.so", b"dac"), [b'd' as u16, b'a' as u16, b'c' as u16, 0], "a DBI with no folder");
    }

    #[test]
    fn a_long_folder_is_cut_to_fit_its_room() {
        let folder = [b'f'; 1500];
        let path = dac_path(&[&folder[..], b"/libmscordbi.so"].concat(), &[b'd'; 40]);
        assert_eq!(path.len(), 1021, "the folder and name took more than their rooms");
        assert_eq!((path[999], path[1000], path[1019], path[1020]), (b'f' as u16, b'd' as u16, b'd' as u16, 0));
    }
}
