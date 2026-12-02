//! The runtime's objects as the relay reaches them: a method by its slot in an object's table, and an object's identity.

use core::ffi::c_void;

pub type Hresult = i32;
pub const S_OK: Hresult = 0;
pub const E_FAIL: Hresult = 0x8000_4005u32 as i32;
pub const E_NOINTERFACE: Hresult = 0x8000_4002u32 as i32;
pub const E_POINTER: Hresult = 0x8000_4003u32 as i32;
pub const E_INVALIDARG: Hresult = 0x8007_0057u32 as i32;
pub const E_OUTOFMEMORY: Hresult = 0x8007_000Eu32 as i32;

#[repr(C)]
#[derive(PartialEq, Eq, Clone, Copy)]
pub struct Guid(pub u32, pub u16, pub u16, pub [u8; 8]);

pub const IUNKNOWN: Guid = Guid(0, 0, 0, [0xC0, 0, 0, 0, 0, 0, 0, 0x46]);
pub const ICLASSFACTORY: Guid = Guid(1, 0, 0, [0xC0, 0, 0, 0, 0, 0, 0, 0x46]);
pub const ICORDEBUG: Guid = Guid(0x3D6F_5F61, 0x7538, 0x11D3, [0x8D, 0x5B, 0x00, 0x10, 0x4B, 0x35, 0xE7, 0xEF]);

/// A method in an object's table, as its address.
pub type Method = unsafe extern "system" fn();

macro_rules! method {
    ($f:expr) => {
        unsafe { core::mem::transmute::<*const (), $crate::com::Method>($f as *const ()) }
    };
}

pub(crate) use method;

/// An object the relay makes itself: its table of methods, and nothing the runtime reads beside it.
#[repr(C)]
pub struct Object {
    pub table: *const Method,
}

unsafe impl Sync for Object {}

impl Object {
    pub fn address(&self) -> *mut c_void {
        self as *const Object as *mut c_void
    }
}

/// The method at `slot` of a COM object's table.
pub unsafe fn slot<F: Copy>(object: *mut c_void, slot: usize) -> F {
    unsafe {
        let table = *(object as *const *const usize);
        core::mem::transmute_copy::<usize, F>(&*table.add(slot))
    }
}

pub unsafe fn add_ref(object: *mut c_void) {
    let add: unsafe extern "system" fn(*mut c_void) -> u32 = unsafe { slot(object, 1) };
    unsafe { add(object) };
}

pub unsafe fn release(object: *mut c_void) {
    let release: unsafe extern "system" fn(*mut c_void) -> u32 = unsafe { slot(object, 2) };
    unsafe { release(object) };
}

pub unsafe fn query(object: *mut c_void, iid: &Guid, out: *mut *mut c_void) -> Hresult {
    let query: unsafe extern "system" fn(*mut c_void, *const Guid, *mut *mut c_void) -> Hresult = unsafe { slot(object, 0) };
    unsafe { query(object, iid, out) }
}

/// An interface's identity, its IUnknown, by which Passenger knows two pointers for one object; 0 for none. The
/// reference the query took is let go at once, so the identity is only a name.
pub fn identity_of(pointer: u64) -> u64 {
    let object = pointer as *mut c_void;
    let mut unknown: *mut c_void = core::ptr::null_mut();
    if object.is_null() || unsafe { query(object, &IUNKNOWN, &mut unknown) } < 0 || unknown.is_null() {
        return 0;
    }
    unsafe { release(unknown) };
    unknown as u64
}

/// Whether the interface the runtime asks for is one of `answered`, out set to `this` if so and to null if not.
pub unsafe fn answer(this: *mut c_void, iid: *const Guid, out: *mut *mut c_void, answered: &[Guid]) -> Hresult {
    if iid.is_null() || out.is_null() {
        return E_POINTER;
    }
    let asked = unsafe { *iid };
    let answers = answered.contains(&asked);
    unsafe { *out = if answers { this } else { core::ptr::null_mut() } };
    if answers { S_OK } else { E_NOINTERFACE }
}

/// AddRef and Release of an object the relay makes, which lives as long as the app.
pub unsafe extern "system" fn one(_this: *mut c_void) -> u32 {
    1
}

/// Each method the relay answers with nothing to do.
pub unsafe extern "system" fn nothing(_this: *mut c_void) -> Hresult {
    S_OK
}
