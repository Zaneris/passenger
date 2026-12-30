//! What the program's own code reads, handed to the recorder (#3794), so that the debugger works out from it which lines a call
//! came to and what its locals held at each: a planned method's IL is moved once, as it is first compiled (il.rs), and each value
//! handed over is copied into the region's ring of reads (kept.rs). The object a hand is given stays where it lies: it runs in the
//! mode no collection begins in.

use crate::finds::{Called, Field};
use crate::il::{self, Gives, Tokens};
use crate::kept;
use crate::layout::header;
use crate::plans;
use crate::platform;
use crate::region::Region;
use crate::threads::Slot;
use crate::types::{self, Type};
use crate::{CALLS, Hresult, S_OK, info, info_object, method};
use core::cell::{Cell, RefCell};
use core::ffi::c_void;
use core::sync::atomic::{AtomicU8, Ordering};
use std::collections::{HashMap, HashSet};
use std::sync::{Mutex, OnceLock, RwLock};

const IMETADATAIMPORT: crate::Guid = crate::Guid(0x7DAC_8207, 0xD3AE, 0x4C75, [0x9B, 0x67, 0x92, 0x80, 0x1A, 0x49, 0x7D, 0x44]);

/// The slots of IMetaDataImport called.
mod import {
    pub const GET_TYPE_DEF_PROPS: usize = 12;
    pub const GET_TYPE_REF_PROPS: usize = 14;
    pub const GET_METHOD_PROPS: usize = 30;
    pub const GET_MEMBER_REF_PROPS: usize = 31;
    pub const GET_SIGNATURE: usize = 41;
    pub const GET_TYPE_SPEC: usize = 44;
    pub const GET_FIELD_PROPS: usize = 57;
    pub const GET_NESTED_CLASS_PROPS: usize = 62;
}

/// The most bytes copied of an object, and those of a struct on the stack.
const OBJECT: usize = 128;
const STRUCT: usize = 64;
const MACHINE: usize = 1024;
/// The least page a system has.
const PAGE: usize = 1 << 12;
/// How far to each side of a local a frame's memory is copied.
const FRAME: usize = 1536;

struct Module {
    import: usize,
    signature: Option<il::Signature>,
    /// What each token met so far was found to be: a call, a field, the locals of a method's signature (each what it holds, and
    /// whether it is a lambda's object).
    calls: RefCell<HashMap<u32, Option<Called>>>,
    fields: RefCell<HashMap<u32, Option<Field>>>,
    kinds: RefCell<HashMap<u32, Option<Vec<(Gives, bool)>>>>,
    /// What the arguments of the method being moved are.
    taken: RefCell<Option<(u32, Option<Vec<Gives>>)>>,
    /// The method whose IL is being moved.
    of: u32,
}

/// What moving the program's code keeps: whether its loops begin in their plain copies, how many sites are given out, the modules
/// met and the methods moved.
pub struct Moving {
    plain: bool,
    sites: Mutex<usize>,
    modules: Mutex<HashMap<usize, Module>>,
    moved: Mutex<HashMap<(usize, u32), Kept>>,
    /// The modules met with no plan.
    unplanned: RwLock<HashSet<usize>>,
}

struct Kept {
    /// Where the moved body lies, which tells whether the method's IL is still it: Hot Reload gives it another.
    body: usize,
    /// Where each of its instructions went, each pair by how far it lies from the one before: another instantiation of it is told too.
    map: Box<[u8]>,
    count: usize,
}

/// A map's pairs in as few bytes as hold how far each lies from the one before it.
fn packed(map: &[(u32, u32)]) -> Box<[u8]> {
    let mut bytes = Vec::with_capacity(map.len() * 2 + 8);
    let mut before = (0u32, 0u32);
    for &(old, new) in map {
        for step in [old.wrapping_sub(before.0) as i32, new.wrapping_sub(before.1) as i32] {
            // The sign lowest, seven bits a byte.
            let mut left = (step << 1 ^ step >> 31) as u32;
            while left > 0x7F {
                bytes.push(left as u8 | 0x80);
                left >>= 7;
            }
            bytes.push(left as u8);
        }
        before = (old, new);
    }
    bytes.into_boxed_slice()
}

fn unpacked(bytes: &[u8]) -> impl Iterator<Item = (u32, u32)> {
    let (mut at, mut last) = (0, (0u32, 0u32));
    core::iter::from_fn(move || {
        let mut step = || {
            let (mut value, mut shift) = (0u32, 0);
            loop {
                let byte = *bytes.get(at)?;
                at += 1;
                value |= ((byte & 0x7F) as u32) << shift;
                shift += 7;
                if byte & 0x80 == 0 {
                    return Some(value >> 1 ^ (value & 1).wrapping_neg());
                }
            }
        };
        let (old, new) = (step()?, step()?);
        last = (last.0.wrapping_add(old), last.1.wrapping_add(new));
        Some(last)
    })
}

pub static MOVING: OnceLock<Moving> = OnceLock::new();

/// The byte that isn't 0 from an exception's unwind entering a method of the person's until a finally or a handler of one has said its
/// locals: in the region, as moved code reads it by its address, which has to lie apart from the code (`platform::apart`).
fn thrown() -> Option<&'static AtomicU8> {
    CALLS.get()?.region.atomic8(header::THROWN)
}

/// An exception going through a method of the person's.
pub fn thrown_through() {
    if let Some(thrown) = thrown() {
        thrown.store(1, Ordering::Relaxed);
    }
}

/// Whether what the program's code reads is handed over, asked before any of it runs: wherever the region has a ring for the reads,
/// which the debugger makes where it records, but where PASSENGER_READS is `none`; where it is `plain`, a test's, the loops begin in
/// their plain copies.
pub fn start(region: Region, major: u16) -> bool {
    let said = std::env::var("PASSENGER_READS").ok();
    if said.is_some() {
        unsafe { std::env::remove_var("PASSENGER_READS") };
    }
    if cfg!(target_pointer_width = "32") || major < 9 || said.as_deref() == Some("none") || !kept::start(region) {
        return false;
    }
    let plain = said.as_deref() == Some("plain");
    MOVING.set(Moving { plain, sites: Mutex::default(), modules: Mutex::default(), moved: Mutex::default(), unplanned: RwLock::default() }).is_ok()
}

/// Copies `count` words at `from` behind their site, those of one read never apart.
#[inline(always)]
unsafe fn keep(site: u32, count: usize, from: *const u64) {
    let slot = crate::SLOT.with(Cell::get);
    if slot > 1
        && let Some(kept) = kept::KEPT.get()
    {
        unsafe { kept.keep(Slot(slot), site, count, from) };
    }
}

thread_local! {
    /// Whether the thread went over to a loop's plain copy only to say its locals as it comes back.
    static AT_ONCE: Cell<bool> = const { Cell::new(false) };
    static SITE: Cell<u32> = const { Cell::new(0) };
}

/// A site handed over before its value, where the module has no method of two.
unsafe extern "C" fn hand_site(site: u64) {
    SITE.with(|cell| cell.set(site as u32));
}

unsafe extern "C" fn whole_after(value: u64) {
    unsafe { hand_whole(value, SITE.with(Cell::get)) }
}

unsafe extern "C" fn reference_after(object: *const u64) {
    unsafe { hand_reference(object, SITE.with(Cell::get)) }
}

unsafe extern "C" fn struct_after(value: *const u64) {
    unsafe { hand_struct(value, SITE.with(Cell::get)) }
}

unsafe extern "C" fn near_after(place: *const u8) {
    unsafe { hand_near(place, SITE.with(Cell::get)) }
}

unsafe extern "C" fn far_after(place: *const u8) {
    unsafe { hand_far(place, SITE.with(Cell::get)) }
}

unsafe extern "C" fn mark_after(value: u64) {
    unsafe { hand_mark(value, SITE.with(Cell::get)) }
}

/// The code gone over from a loop's copy that hands its reads over to its plain one (0), or come back, or a handler begun: the
/// address of one of the frame's locals, its number above it, by which the debugger finds them all in the frame's memory,
/// copied around it; 1 where the frame has none. With it, whether the loop came back at once, no turn run there.
unsafe extern "C" fn hand_mark(value: u64, site: u32) {
    if value == 0 {
        if let Some(kept) = kept::KEPT.get() {
            AT_ONCE.with(|cell| cell.set(kept.left(site)));
        }
        return;
    }
    // A loop's own come back says nothing of a finally; one said for another thread's leaves this one's unknown, never wrong.
    if let Some(thrown) = thrown() {
        thrown.store(0, Ordering::Relaxed);
    }
    let mut said = [0u64; 3 + 2 * FRAME / 8];
    let address = value & ((1 << 48) - 1);
    let (from, to) = if value == 1 { (0, 0) } else { platform::stack_around(address as usize, FRAME) };
    let copied = if platform::copy_readable(from as *const u8, unsafe { said.as_mut_ptr().add(3) } as *mut u8, to - from) { (to - from) / 8 } else { 0 };
    said[..3].copy_from_slice(&[AT_ONCE.with(|cell| cell.replace(false)) as u64 | value >> 48 << 8, address, from as u64]);
    unsafe { keep(site, 3 + copied, said.as_ptr()) }
}

/// A state machine, as much of it as a run's own record copies and more.
unsafe extern "C" fn hand_machine(object: *const u64, site: u32) {
    unsafe { hand_object::<MACHINE>(object, site) }
}

unsafe extern "C" fn machine_after(object: *const u64) {
    unsafe { hand_machine(object, SITE.with(Cell::get)) }
}

unsafe extern "C" fn hand_whole(value: u64, site: u32) {
    unsafe { keep(site, 1, &value) }
}

/// An object read: its address, then its first bytes, its type's own word among them; nothing for null.
unsafe extern "C" fn hand_reference(object: *const u64, site: u32) {
    unsafe { hand_object::<OBJECT>(object, site) }
}

unsafe fn hand_object<const MOST: usize>(object: *const u64, site: u32) {
    unsafe {
        if object.is_null() {
            return keep(site, 0, object);
        }
        // Read off the object as the runtime's own GetSize does, versions 8 to 11 alike: its type's flags, then its base size.
        let table = *object as usize & !7;
        let flags = *(table as *const u32);
        let base = *((table + 4) as *const u32) as usize;
        let elements = if flags & 0x8000_0000 != 0 { *(object.add(1) as *const u32) as usize * (flags & 0xFFFF) as usize } else { 0 };
        // Past the header, which lies before the object's address.
        let words = (base + elements).saturating_sub(8).min(MOST).div_ceil(8);
        let mut copied = [object as u64; 1 + MACHINE / 8];
        core::ptr::copy_nonoverlapping(object, copied.as_mut_ptr().add(1), words);
        keep(site, 1 + words, copied.as_ptr())
    }
}

unsafe extern "C" fn hand_struct(value: *const u64, site: u32) {
    unsafe {
        if PAGE - (value as usize & (PAGE - 1)) >= STRUCT {
            return keep(site, STRUCT / 8, value);
        }
        let (copied, words) = over_a_page(value);
        keep(site, words, copied.as_ptr())
    }
}

/// A struct's first bytes where they go on past the page they begin in, which a small one at an object's end may lie at: past it, only what
/// can be read. With how many whole words those are, no more being known.
unsafe fn over_a_page(value: *const u64) -> ([u64; STRUCT / 8], usize) {
    let mut copied = [0u64; STRUCT / 8];
    if platform::copy_readable(value as *const u8, copied.as_mut_ptr() as *mut u8, STRUCT) {
        return (copied, STRUCT / 8);
    }
    let words = (PAGE - (value as usize & (PAGE - 1))) / 8;
    unsafe { core::ptr::copy_nonoverlapping(value as *const u8, copied.as_mut_ptr() as *mut u8, 8 * words) };
    (copied, words)
}

unsafe extern "C" fn hand_near(place: *const u8, site: u32) {
    unsafe { hand_place::<8>(place, site) }
}

unsafe extern "C" fn hand_far(place: *const u8, site: u32) {
    unsafe { hand_place::<STRUCT>(place, site) }
}

/// What a call returned a reference to, in the method a step over goes through alone, as asking the system of each costs too much for
/// any other: nothing for one to nothing, and not said where it can't be read.
unsafe fn hand_place<const MOST: usize>(place: *const u8, site: u32) {
    if !kept::KEPT.get().is_some_and(|kept| kept.steps(site)) {
        return;
    }
    let mut copied = [0u64; STRUCT / 8];
    let words = if place.is_null() { 0 } else { place_words::<MOST>(place, &mut copied) };
    if place.is_null() || words > 0 {
        unsafe { keep(site, words, copied.as_ptr()) }
    }
}

/// Copies up to `MOST` bytes at `place`, those of its page alone where the next can't be read: how many words, none where nothing can.
/// Through the system each time, never remembering what it could read: a reference may point past the end of what it is of, where
/// nothing keeps the memory, and the next moment there may be none.
fn place_words<const MOST: usize>(place: *const u8, into: &mut [u64; STRUCT / 8]) -> usize {
    let here = PAGE - place as usize % PAGE;
    let to = into.as_mut_ptr() as *mut u8;
    let length = if platform::copy_readable(place, to, MOST) {
        MOST
    } else if here < MOST && platform::copy_readable(place, to, here) {
        here
    } else {
        return 0;
    };
    length.div_ceil(8)
}

/// Whether a method's signature can hand a read over, and how well: a this and an int best, no value of a struct's or a
/// fraction's in it, as those take registers of their own.
fn suits(token: u32, signature: &[u8]) -> Option<(u32, il::Signature)> {
    let shape = types::shape(signature).filter(|shape| signature[0] == 0x20 && shape.parameters <= 1)?;
    let returns = match shape.returned.gives {
        Gives::Nothing => false,
        Gives::Whole | Gives::Reference => true,
        _ => return None,
    };
    let worth = match signature.get(shape.first..)? {
        [] => 100,
        [0x08 | 0x09] => 0,
        // A native integer's place takes the site's number too; a long's or a reference's makes the program invalid.
        [0x18 | 0x19] => 10,
        _ => return None,
    };
    Some((worth + returns as u32, il::Signature { token, two: shape.parameters == 1, returns }))
}

impl Module {
    fn over(import: usize) -> Module {
        Module { import, signature: None, calls: RefCell::default(), fields: RefCell::default(), kinds: RefCell::default(), taken: RefCell::default(), of: 0 }
    }

    fn new(info: *mut c_void, id: usize) -> Module {
        let mut import: *mut c_void = core::ptr::null_mut();
        unsafe {
            let ask: unsafe extern "system" fn(*mut c_void, usize, u32, *const crate::Guid, *mut *mut c_void) -> Hresult = method(info, info::GET_MODULE_METADATA);
            if ask(info, id, 0, &IMETADATAIMPORT, &mut import) != S_OK || import.is_null() {
                return Module::over(0);
            }
        }
        let mut module = Module::over(import as usize);
        module.signature = module.borrowed();
        module
    }

    /// What an argument of the method being moved holds, a this the runtime's own to follow; None past its last, or of a signature not
    /// understood.
    fn argument(&self, index: u16) -> Option<Gives> {
        let mut taken = self.taken.borrow_mut();
        if taken.as_ref().is_none_or(|(of, _)| *of != self.of) {
            let kinds = self.method(self.of).and_then(|signature| types::shape(signature).map(|shape| (signature, shape))).and_then(|(signature, shape)| {
                let this = shape.this.then_some(Some(Gives::Other));
                this.into_iter().chain(types::parameters(signature, &shape).map(|each| each.map(|each| each.gives))).collect::<Option<Vec<Gives>>>()
            });
            *taken = Some((self.of, kinds));
        }
        taken.as_ref()?.1.as_ref()?.get(index as usize).copied()
    }

    /// The module's method whose signature hands reads over best, the first of the best.
    fn borrowed(&self) -> Option<il::Signature> {
        let mut best: Option<(u32, il::Signature)> = None;
        for token in 0x0600_0001.. {
            let Some(signature) = self.method(token) else { break };
            if let Some(found) = suits(token, signature)
                && best.is_none_or(|(worth, _)| found.0 < worth)
            {
                best = Some(found);
                if found.0 == 0 {
                    break;
                }
            }
        }
        best.map(|(_, signature)| signature)
    }

    fn member(&self, token: u32) -> Option<Member> {
        let (mut parent, mut length, mut signature, mut size) = (0u32, 0u32, core::ptr::null::<u8>(), 0u32);
        let import = self.import as *mut c_void;
        unsafe {
            let ask: unsafe extern "system" fn(*mut c_void, u32, *mut u32, *mut u16, u32, *mut u32, *mut *const u8, *mut u32) -> Hresult = method(import, import::GET_MEMBER_REF_PROPS);
            (ask(import, token, &mut parent, core::ptr::null_mut(), 0, &mut length, &mut signature, &mut size) >= 0 && !signature.is_null())
                .then(|| Member { parent, signature: core::slice::from_raw_parts(signature, size as usize) })
        }
    }

    /// Where the module says a method's IL lies, which a Hot Reload update moves.
    fn method(&self, token: u32) -> Option<&'static [u8]> {
        self.described(token).map(|(signature, _, _)| signature)
    }

    fn method_name(&self, token: u32) -> String {
        let (mut class, mut name, mut length) = (0u32, [0u16; 32], 0u32);
        let import = self.import as *mut c_void;
        unsafe {
            let ask: unsafe extern "system" fn(*mut c_void, u32, *mut u32, *mut u16, u32, *mut u32, *mut u32, *mut *const u8, *mut u32, *mut u32, *mut u32) -> Hresult =
                method(import, import::GET_METHOD_PROPS);
            ask(import, token, &mut class, name.as_mut_ptr(), name.len() as u32, &mut length, core::ptr::null_mut(), core::ptr::null_mut(), core::ptr::null_mut(), core::ptr::null_mut(), core::ptr::null_mut());
        }
        String::from_utf16_lossy(&name[..(length as usize).saturating_sub(1).min(name.len() - 1)])
    }

    /// The type a method is of.
    fn owner(&self, token: u32) -> Option<u32> {
        self.described(token).map(|(_, _, class)| class)
    }

    fn described(&self, token: u32) -> Option<(&'static [u8], u32, u32)> {
        let (mut class, mut length, mut flags, mut signature, mut size, mut address, mut implementation) = (0u32, 0u32, 0u32, core::ptr::null::<u8>(), 0u32, 0u32, 0u32);
        let import = self.import as *mut c_void;
        unsafe {
            let ask: unsafe extern "system" fn(*mut c_void, u32, *mut u32, *mut u16, u32, *mut u32, *mut u32, *mut *const u8, *mut u32, *mut u32, *mut u32) -> Hresult =
                method(import, import::GET_METHOD_PROPS);
            (ask(import, token, &mut class, core::ptr::null_mut(), 0, &mut length, &mut flags, &mut signature, &mut size, &mut address, &mut implementation) >= 0
                && !signature.is_null())
            .then(|| (core::slice::from_raw_parts(signature, size as usize), address, class))
        }
    }

    /// A type of the module's own: its name and flags.
    fn type_name(&self, token: u32) -> String {
        let (mut name, mut length, mut flags, mut base) = ([0u16; 256], 0u32, 0u32, 0u32);
        let import = self.import as *mut c_void;
        unsafe {
            let ask: unsafe extern "system" fn(*mut c_void, u32, *mut u16, u32, *mut u32, *mut u32, *mut u32) -> Hresult = method(import, import::GET_TYPE_DEF_PROPS);
            ask(import, token, name.as_mut_ptr(), name.len() as u32, &mut length, &mut flags, &mut base);
        }
        String::from_utf16_lossy(&name[..(length as usize).saturating_sub(1).min(255)])
    }

    /// How a field of the module's own is known, and its signature.
    fn field_of(&self, token: u32) -> Option<(&'static [u8], bool, bool, bool)> {
        let (mut class, mut name, mut length, mut flags, mut signature, mut size) = (0u32, [0u16; 256], 0u32, 0u32, core::ptr::null::<u8>(), 0u32);
        let (mut kind, mut value, mut characters) = (0u32, core::ptr::null::<u8>(), 0u32);
        let import = self.import as *mut c_void;
        type Ask = unsafe extern "system" fn(*mut c_void, u32, *mut u32, *mut u16, u32, *mut u32, *mut u32, *mut *const u8, *mut u32, *mut u32, *mut *const u8, *mut u32) -> Hresult;
        let read = unsafe {
            let ask: Ask = method(import, import::GET_FIELD_PROPS);
            ask(import, token, &mut class, name.as_mut_ptr(), name.len() as u32, &mut length, &mut flags, &mut signature, &mut size, &mut kind, &mut value, &mut characters) >= 0
        };
        if !read || signature.is_null() {
            return None;
        }
        // The compiler's own are a person's nowhere.
        let named = String::from_utf16_lossy(&name[..(length as usize).saturating_sub(1).min(255)]);
        let made = named.starts_with('<') && !named.ends_with(">k__BackingField");
        let own = is_state_machine(&self.type_name(class));
        let cached = made && flags & 0x10 != 0 && named.contains("__");
        Some((unsafe { core::slice::from_raw_parts(signature, size as usize) }, own, made || flags & 0x20 != 0, cached))
    }

    /// Whether a type of the module's own is a struct, by what it derives from.
    fn is_struct(&self, token: u32) -> bool {
        let (mut length, mut flags, mut base) = (0u32, 0u32, 0u32);
        let import = self.import as *mut c_void;
        unsafe {
            let ask: unsafe extern "system" fn(*mut c_void, u32, *mut u16, u32, *mut u32, *mut u32, *mut u32) -> Hresult = method(import, import::GET_TYPE_DEF_PROPS);
            ask(import, token, core::ptr::null_mut(), 0, &mut length, &mut flags, &mut base);
        }
        self.library_type(base).is_some_and(|name| name == "System.ValueType")
    }

    fn type_spec(&self, token: u32) -> Option<&'static [u8]> {
        self.signature_at(import::GET_TYPE_SPEC, token)
    }

    /// The signature a token of its own names: a type's, or a method's locals'.
    fn signature_at(&self, slot: usize, token: u32) -> Option<&'static [u8]> {
        let (mut signature, mut size) = (core::ptr::null::<u8>(), 0u32);
        let import = self.import as *mut c_void;
        unsafe {
            let ask: unsafe extern "system" fn(*mut c_void, u32, *mut *const u8, *mut u32) -> Hresult = method(import, slot);
            (ask(import, token, &mut signature, &mut size) >= 0 && !signature.is_null()).then(|| core::slice::from_raw_parts(signature, size as usize))
        }
    }

    /// Whether a library's method is an async method's own machinery, whose value no person sees: its builder's, an awaiter got.
    fn machinery(&self, token: u32, parent: u32) -> bool {
        self.library_type(parent).is_some_and(|owner| owner.contains("MethodBuilder") || matches!(self.member_name(token).as_str(), "GetAwaiter" | "ConfigureAwait"))
    }

    /// The name of the library type a member's parent is, a generic one's definition's; None for another parent.
    fn library_type(&self, parent: u32) -> Option<String> {
        let token = if parent >> 24 == 0x1B {
            // A TypeDefOrRef coded index, whose two lowest bits say which.
            let coded = self.type_spec(parent).and_then(types::type_of)?.named?;
            if coded & 3 == 1 { 0x0100_0000 | coded >> 2 } else { return None }
        } else {
            parent
        };
        if token >> 24 != 0x01 {
            return None;
        }
        let (mut scope, mut name, mut length) = (0u32, [0u16; 96], 0u32);
        let import = self.import as *mut c_void;
        unsafe {
            let ask: unsafe extern "system" fn(*mut c_void, u32, *mut u32, *mut u16, u32, *mut u32) -> Hresult = method(import, import::GET_TYPE_REF_PROPS);
            ask(import, token, &mut scope, name.as_mut_ptr(), name.len() as u32, &mut length);
        }
        Some(String::from_utf16_lossy(&name[..(length as usize).saturating_sub(1).min(name.len() - 1)]))
    }

    fn member_name(&self, token: u32) -> String {
        let (mut name, mut length) = ([0u16; 64], 0u32);
        let import = self.import as *mut c_void;
        unsafe {
            let ask: unsafe extern "system" fn(*mut c_void, u32, *mut u32, *mut u16, u32, *mut u32, *mut *const u8, *mut u32) -> Hresult = method(import, import::GET_MEMBER_REF_PROPS);
            ask(import, token, core::ptr::null_mut(), name.as_mut_ptr(), name.len() as u32, &mut length, core::ptr::null_mut(), core::ptr::null_mut());
        }
        String::from_utf16_lossy(&name[..(length as usize).saturating_sub(1).min(name.len() - 1)])
    }

    /// The type arguments a member's parent gives its type, none where it is no generic one's; None where they aren't understood.
    fn arguments(&self, parent: u32) -> Option<Option<Vec<Type>>> {
        if parent >> 24 != 0x1B {
            return Some(None);
        }
        let signature = self.type_spec(parent)?;
        types::type_of(signature).filter(|of| of.size == signature.len())?;
        if signature[0] != 0x15 {
            return Some(None);
        }
        types::arguments(signature.get(2 + types::number(signature.get(2..)?)?.1..)?).map(Some)
    }
}

struct Member {
    parent: u32,
    signature: &'static [u8],
}

/// Whether the compiler named a type the class of what lambdas take of their method.
fn is_closure(name: &str) -> bool {
    name.starts_with("<>c__DisplayClass") || name.starts_with("_Closure$__")
}

/// Whether the compiler named a type a state machine's: "<Name>d__4", or Visual Basic's.
fn is_state_machine(name: &str) -> bool {
    name.starts_with('<') && name.contains(">d__") || name.starts_with("VB$StateMachine_")
}

impl Module {
    fn called(&self, token: u32) -> Option<Called> {
        let (method, given) = if token >> 24 == 0x2B { self.instantiated(token).map(|(method, given)| (method, Some(given)))? } else { (token, None) };
        if method >> 24 == 0x06 {
            let shape = types::shape(self.method(method)?)?;
            return Some(Called { pops: shape.parameters as usize + shape.this as usize, gives: shape.returned.given(None, given.as_deref())?, writes: true, keeps: false, unseen: false,
                ends: self.method_name(method).starts_with("<>m__Finally") });
        }
        let member = (method >> 24 == 0x0A).then(|| self.member(method)).flatten()?;
        let shape = types::shape(member.signature)?;
        let gives = shape.returned.given(self.arguments(member.parent)?.as_deref(), given.as_deref())?;
        let unseen = self.machinery(method, member.parent);
        let owner = self.library_type(member.parent);
        let writes = !unseen && !owner.as_ref().is_some_and(|owner| owner.contains("Awaiter"));
        let keeps = shape.this && owner.is_some_and(|owner| crate::layout::KEEPS.split(' ').any(|keeps| keeps == owner)) && self.member_name(method) != ".ctor";
        Some(Called { pops: shape.parameters as usize + shape.this as usize, gives, writes, keeps, unseen, ends: false })
    }

    fn fielded(&self, token: u32) -> Option<Field> {
        if token >> 24 == 0x04 {
            let (signature, own, fixed, cached) = self.field_of(token)?;
            let gives = types::field(signature)?.gives;
            return Some(if cached { Field::Cached } else if own { Field::Own(gives) } else if fixed { Field::Kept(gives) } else { Field::Read(gives) });
        }
        let member = (token >> 24 == 0x0A).then(|| self.member(token)).flatten()?;
        let gives = types::field(member.signature)?.given(self.arguments(member.parent)?.as_deref(), None)?;
        // A generic type's of the module's own: its state machine's where that is what it is.
        let own = (member.parent >> 24 == 0x1B).then(|| self.type_spec(member.parent)).flatten().and_then(types::type_of).and_then(|of| of.named).filter(|coded| coded & 3 == 0);
        Some(if own.is_some_and(|coded| is_state_machine(&self.type_name(0x0200_0000 | coded >> 2))) { Field::Own(gives) } else { Field::Read(gives) })
    }

    /// A method's locals by their signature, each what it holds and whether it is a lambda's object.
    fn locals_of(&self, signature: u32) -> Option<Vec<(Gives, bool)>> {
        if signature == 0 {
            return Some(Vec::new());
        }
        let known = |local: Type| {
            // A class of the module's own, or a library's struct, by the coded index's two lowest bits.
            let closure = local.gives == Gives::Reference && local.named.is_some_and(|coded| coded & 3 == 0 && is_closure(&self.type_name(0x0200_0000 | coded >> 2)));
            // A string being made in parts and a list's place are the compiler's own, written at every call.
            let made = local.gives == Gives::Struct
                && local.named.filter(|coded| coded & 3 == 1).and_then(|coded| self.library_type(0x0100_0000 | coded >> 2))
                    .is_some_and(|name| name == "Enumerator" || name.ends_with("InterpolatedStringHandler"));
            (if made { Gives::Other } else { local.gives }, closure)
        };
        Some(types::locals(self.signature_at(import::GET_SIGNATURE, signature)?)?.into_iter().map(known).collect())
    }

    fn with_locals<T>(&self, signature: u32, take: impl FnOnce(&[(Gives, bool)]) -> T) -> Option<T> {
        let mut kinds = self.kinds.borrow_mut();
        // One method's at a time: no two share a signature worth keeping.
        if !kinds.contains_key(&signature) {
            kinds.clear();
            kinds.insert(signature, self.locals_of(signature));
        }
        kinds[&signature].as_deref().map(take)
    }
}

impl Tokens for Module {
    fn call(&self, token: u32) -> Option<Called> {
        if let Some(&known) = self.calls.borrow().get(&token) {
            return known;
        }
        let called = self.called(token);
        self.calls.borrow_mut().insert(token, called);
        called
    }

    fn made(&self, token: u32) -> Option<Called> {
        let called = self.call(token)?;
        // Its this is what it makes; which it is, a struct or an object, only the local it is stored in tells.
        // A state machine is no value of a person's.
        let machine = token >> 24 == 0x06 && self.owner(token).is_some_and(|class| is_state_machine(&self.type_name(class)));
        Some(Called { pops: called.pops.checked_sub(1)?, gives: Gives::Other, keeps: false, unseen: machine, ..called })
    }

    fn field(&self, token: u32) -> Option<Field> {
        if let Some(&known) = self.fields.borrow().get(&token) {
            return known;
        }
        let field = self.fielded(token);
        self.fields.borrow_mut().insert(token, field);
        field
    }

    fn element(&self, token: u32) -> Option<Gives> {
        match token >> 24 {
            0x1B => types::type_of(self.type_spec(token)?).map(|of| of.gives),
            // Which of the two one named alone is, its own module says: not known, neither is it handed over.
            0x01 | 0x02 => Some(Gives::Struct),
            _ => None,
        }
    }

    fn locals(&self, locals: u32) -> Option<u16> {
        self.with_locals(locals, |kinds| u16::try_from(kinds.len()).ok().filter(|&count| count < il::ARGUMENT)).flatten()
    }

    fn local(&self, locals: u32, index: u16) -> Option<Gives> {
        if index & il::ARGUMENT != 0 {
            return self.argument(index & !il::ARGUMENT);
        }
        self.with_locals(locals, |kinds| kinds.get(index as usize).map(|&(gives, _)| gives)).flatten()
    }

    fn machine(&self) -> bool {
        // An optimized build's is a struct, whose this is no object.
        self.owner(self.of).is_some_and(|class| is_state_machine(&self.type_name(class)) && !self.is_struct(class))
    }

    fn generic(&self) -> bool {
        // A compiler writes how many types a type takes in its name; one that doesn't has its frames' places not told.
        let Some((signature, _, mut class)) = self.described(self.of) else { return false };
        if signature.first().is_some_and(|kind| kind & 0x10 != 0) {
            return true;
        }
        let import = self.import as *mut c_void;
        for _ in 0..16 {
            if self.type_name(class).contains('`') {
                return true;
            }
            let mut outer = 0u32;
            let nested = unsafe {
                let ask: unsafe extern "system" fn(*mut c_void, u32, *mut u32) -> Hresult = method(import, import::GET_NESTED_CLASS_PROPS);
                ask(import, class, &mut outer)
            };
            if nested < 0 || outer & 0x00FF_FFFF == 0 {
                break;
            }
            class = outer;
        }
        false
    }

    fn closure(&self, locals: u32, variable: u16) -> bool {
        variable & il::ARGUMENT == 0 && self.with_locals(locals, |kinds| kinds.get(variable as usize).is_some_and(|&(_, closure)| closure)) == Some(true)
    }
}

impl Module {
    /// The method a generic method's call is of, and its type arguments: read by IMetaDataImport2.
    fn instantiated(&self, token: u32) -> Option<(u32, Vec<Type>)> {
        const IMPORT2: crate::Guid = crate::Guid(0xFCE5_EFA0, 0x8BBA, 0x4F8E, [0xA0, 0x36, 0x8F, 0x20, 0x22, 0xB0, 0x84, 0x66]);
        const GET_METHOD_SPEC_PROPS: usize = 67;
        let import = self.import as *mut c_void;
        let mut second: *mut c_void = core::ptr::null_mut();
        let (mut parent, mut signature, mut size) = (0u32, core::ptr::null::<u8>(), 0u32);
        unsafe {
            let query: unsafe extern "system" fn(*mut c_void, *const crate::Guid, *mut *mut c_void) -> Hresult = method(import, 0);
            if query(import, &IMPORT2, &mut second) != S_OK || second.is_null() {
                return None;
            }
            let ask: unsafe extern "system" fn(*mut c_void, u32, *mut u32, *mut *const u8, *mut u32) -> Hresult = method(second, GET_METHOD_SPEC_PROPS);
            let read = ask(second, token, &mut parent, &mut signature, &mut size) >= 0 && !signature.is_null() && size > 1;
            let release: unsafe extern "system" fn(*mut c_void) -> u32 = method(second, 2);
            release(second);
            let given = read.then(|| core::slice::from_raw_parts(signature, size as usize)).filter(|given| given[0] == 0x0A)?;
            types::arguments(&given[1..]).map(|given| (parent, given))
        }
    }
}

// A loop's look reads both bytes at once.
const _: () = assert!(crate::layout::plan::PINNED == crate::layout::plan::WANTED + 1);

#[repr(C)]
struct Mapped {
    old: u32,
    new: u32,
    accurate: i32,
}

/// The longest code of an update whose every place is told to be its own.
const LONGEST_UPDATE: u32 = 1 << 14;

/// Tells the runtime where each of the `count` instructions of a function's code went.
unsafe fn tell(info: *mut c_void, function_id: usize, count: usize, places: impl Iterator<Item = (u32, u32)>) {
    unsafe {
        let mut entries: Vec<Mapped> = places.take(count).map(|(old, new)| Mapped { old, new, accurate: 1 }).collect();
        let told: unsafe extern "system" fn(*mut c_void, usize, i32, u32, *mut Mapped) -> Hresult = method(info, info::SET_IL_MAP);
        // The runtime copies it (from .NET 9, before which no code is moved).
        told(info, function_id, 1, entries.len() as u32, entries.as_mut_ptr());
    }
}

/// A module unloading: another may be given its id, planned or not.
pub fn unloaded(module_id: usize) {
    if let Some(moving) = MOVING.get() {
        if let Ok(mut unplanned) = moving.unplanned.write() {
            unplanned.remove(&module_id);
        }
        if let Ok(mut modules) = moving.modules.lock() {
            modules.remove(&module_id);
        }
        if let Ok(mut moved) = moving.moved.lock() {
            moved.retain(|&(module, _), _| module != module_id);
        }
    }
}

/// An update's code about to be compiled, on .NET 11, which has it as another version of the method's.
pub unsafe extern "system" fn compiling_update(_this: *mut c_void, function_id: usize, _version: usize, _safe: i32) -> Hresult {
    unsafe { compiles(function_id, true) }
}

/// A method about to be compiled.
pub unsafe extern "system" fn compiling(_this: *mut c_void, function_id: usize, _safe: i32) -> Hresult {
    unsafe { compiles(function_id, false) }
}

/// Moves a planned method's IL, once for all its instantiations, and tells the runtime where each instruction went, which it asks of
/// each function; of an update's code, that all of it is where it was.
unsafe fn compiles(function_id: usize, update: bool) -> Hresult {
    let (Some(moving), Some(calls)) = (MOVING.get(), CALLS.get()) else { return S_OK };
    let info = info_object();
    let (mut class_id, mut module_id, mut token, mut base, mut name_length, mut assembly) = (0usize, 0usize, 0u32, 0usize, 0u32, 0usize);
    unsafe {
        let described: unsafe extern "system" fn(*mut c_void, usize, *mut usize, *mut usize, *mut u32) -> Hresult = method(info, info::GET_FUNCTION_INFO);
        if described(info, function_id, &mut class_id, &mut module_id, &mut token) != S_OK {
            return S_OK;
        }
        // Most methods compiled are of modules never planned, a person's being so before any of its code runs.
        if moving.unplanned.read().is_ok_and(|unplanned| unplanned.contains(&module_id)) {
            return S_OK;
        }
        let module: unsafe extern "system" fn(*mut c_void, usize, *mut usize, u32, *mut u32, *mut u16, *mut usize) -> Hresult = method(info, info::GET_MODULE_INFO);
        if module(info, module_id, &mut base, 0, &mut name_length, core::ptr::null_mut(), &mut assembly) != S_OK {
            return S_OK;
        }
        let Some(planned) = plans::plan_of(calls.region, module_id as u64, base as u64, token) else {
            if !plans::is_planned(calls.region, base as u64)
                && let Ok(mut unplanned) = moving.unplanned.write()
            {
                unplanned.insert(module_id);
            }
            return S_OK;
        };
        let flags = planned.plan + crate::layout::plan::FLAGS;
        if calls.region.u8(flags) & crate::layout::plan_flags::TURN != 0 {
            return S_OK;
        }
        let is_untold = calls.region.u8(flags) & crate::layout::plan_flags::UNTOLD != 0;
        let untold = || plans::untold(calls.region, planned.plan);
        let told = calls.region.u8(planned.plan + crate::layout::plan::WANTED);
        if told == crate::layout::told::NOTHING {
            return S_OK;
        }
        let (Ok(mut modules), Ok(mut moved)) = (moving.modules.lock(), moving.moved.lock()) else { return S_OK };
        let module = modules.entry(module_id).or_insert_with(|| Module::new(info, module_id));
        let (mut header, mut size) = (core::ptr::null::<u8>(), 0u32);
        let read: unsafe extern "system" fn(*mut c_void, usize, u32, *mut *const u8, *mut u32) -> Hresult = method(info, info::GET_IL);
        if read(info, module_id, token, &mut header, &mut size) != S_OK || header.is_null() {
            return S_OK;
        }
        module.of = token;
        let kept = moved.get(&(module_id, token));
        if is_untold && (update || kept.is_none_or(|kept| kept.body != header as usize)) {
            if kept.is_some() {
                // An update's code, which the runtime would place by the map the code before it was given.
                tell(info, function_id, LONGEST_UPDATE as usize, (0..LONGEST_UPDATE).map(|offset| (offset, offset)));
            }
            return S_OK;
        }
        if kept.is_none_or(|kept| kept.body != header as usize) {
            moved.remove(&(module_id, token));
            let Some(signature) = module.signature else {
                untold();
                return S_OK;
            };
            let Ok(mut sites) = moving.sites.lock() else { return S_OK };
            let into = il::Into {
                signature,
                functions: if signature.two {
                    [hand_whole as *const () as u64, hand_reference as *const () as u64, hand_struct as *const () as u64, hand_mark as *const () as u64, hand_machine as *const () as u64, hand_near as *const () as u64, hand_far as *const () as u64]
                } else {
                    [whole_after as *const () as u64, reference_after as *const () as u64, struct_after as *const () as u64, mark_after as *const () as u64, machine_after as *const () as u64, near_after as *const () as u64, far_after as *const () as u64]
                },
                site: hand_site as *const () as u64,
                state: calls.region.at(planned.plan + crate::layout::plan::WANTED) as u64,
                unnamed: told == crate::layout::told::WAYS,
                thrown: calls.region.at(header::THROWN) as u64,
            };
            let made = match il::moved(core::slice::from_raw_parts(header, size as usize), &*module, &into, *sites as u32) {
                il::Moved::Made(made) => made,
                il::Moved::Told => return S_OK,
                il::Moved::Untold => {
                    untold();
                    return S_OK;
                }
            };
            let mut allocator: *mut c_void = core::ptr::null_mut();
            let get: unsafe extern "system" fn(*mut c_void, usize, *mut *mut c_void) -> Hresult = method(info, info::GET_IL_ALLOCATOR);
            if get(info, module_id, &mut allocator) != S_OK || allocator.is_null() {
                return S_OK;
            }
            let allocate: unsafe extern "system" fn(*mut c_void, u32) -> *mut u8 = method(allocator, 3);
            let room = allocate(allocator, made.body.len() as u32);
            let release: unsafe extern "system" fn(*mut c_void) -> u32 = method(allocator, 2);
            if room.is_null() {
                release(allocator);
                return S_OK;
            }
            core::ptr::copy_nonoverlapping(made.body.as_ptr(), room, made.body.len());
            release(allocator);
            let set: unsafe extern "system" fn(*mut c_void, usize, u32, *const u8) -> Hresult = method(info, info::SET_IL);
            calls.region.set_u8(planned.plan + crate::layout::plan::WANTED, !moving.plain as u8);
            if set(info, module_id, token, room) != S_OK {
                untold();
                return S_OK;
            }
            if let Some(kept) = kept::KEPT.get() {
                kept.sites(planned.plan, *sites, made.sites.iter().map(|site| site.offset << 2 | site.kind.said()));
            }
            *sites += made.sites.len();
            let twice = if made.twice { crate::layout::plan_flags::LOOPS_TWICE } else { 0 };
            plans::flag(calls.region, planned.plan, crate::layout::plan_flags::MOVED | twice);
            // The runtime may keep the body elsewhere than where it was given.
            read(info, module_id, token, &mut header, &mut size);
            moved.insert((module_id, token), Kept { body: header as usize, map: packed(&made.map), count: made.map.len() });
        }
        if let Some(kept) = moved.get(&(module_id, token)) {
            tell(info, function_id, kept.count, unpacked(&kept.map));
        }
    }
    S_OK
}

#[cfg(test)]
mod tests {
    use super::*;

    /// A field of 16 bytes at the end of the last page that can be read: all of it is copied, and nothing read past it.
    #[cfg(unix)]
    #[test]
    fn a_struct_at_the_end_of_what_can_be_read_is_copied_to_there() {
        unsafe extern "C" {
            fn mmap(at: *mut c_void, length: usize, protection: i32, flags: i32, file: i32, offset: i64) -> *mut c_void;
            fn mprotect(at: *mut c_void, length: usize, protection: i32) -> i32;
        }
        // Past any system's page.
        const MOST: usize = 1 << 16;
        let private = if cfg!(target_os = "macos") { 0x1002 } else { 0x22 };
        unsafe {
            let at = mmap(core::ptr::null_mut(), 2 * MOST, 3, private, -1, 0);
            assert!(!at.is_null() && at as isize != -1 && mprotect(at.byte_add(MOST), MOST, 0) == 0);
            let field = at.byte_add(MOST - 16) as *mut u64;
            field.write(7);
            field.add(1).write(8);
            let (copied, words) = over_a_page(field);
            assert_eq!(copied[..words], [7, 8], "more is told of a struct than can be read, or less");
            // Where the next page can be read, all of it.
            let across = at.byte_add(PAGE - 16) as *mut u64;
            across.add(7).write(9);
            let (copied, words) = over_a_page(across);
            assert_eq!((copied[7], words), (9, 8));
        }
    }

    /// What a reference points to is copied as far as it can be read, and one no memory lies at is not read, nor is one into a page read
    /// before and given back since, or past the end of one.
    #[cfg(unix)]
    #[test]
    fn a_reference_is_read_only_where_something_lies() {
        unsafe extern "C" {
            fn mmap(at: *mut c_void, length: usize, protection: i32, flags: i32, file: i32, offset: i64) -> *mut c_void;
            fn mprotect(at: *mut c_void, length: usize, protection: i32) -> i32;
        }
        const MOST: usize = 1 << 16;
        let private = if cfg!(target_os = "macos") { 0x1002 } else { 0x22 };
        let mut into = [0u64; STRUCT / 8];
        unsafe {
            let at = mmap(core::ptr::null_mut(), 2 * MOST, 3, private, -1, 0) as *mut u8;
            assert!(!at.is_null() && at as isize != -1 && mprotect(at.byte_add(MOST) as *mut c_void, MOST, 0) == 0);
            for (from, bytes) in [(0, 16), (MOST - STRUCT, 16), (MOST - 24, 24), (MOST - 1, 1)] {
                at.byte_add(from).write(7);
                at.byte_add(from + bytes - 1).write(7);
                for _ in 0..2 {
                    into = [0; STRUCT / 8];
                    let words = place_words::<STRUCT>(at.byte_add(from), &mut into);
                    assert_eq!((words, into[0] as u8), ((MOST - from).min(STRUCT).div_ceil(8), 7), "what lies {from} bytes in is read as another");
                }
            }
            assert_eq!(place_words::<8>(at.byte_add(MOST - 1), &mut into), 1, "a byte a page ends with isn't read");
            for nowhere in [at.byte_add(MOST), at.byte_add(MOST + 40), core::ptr::without_provenance_mut(1), core::ptr::without_provenance_mut(0xFFF)] {
                assert_eq!((place_words::<8>(nowhere, &mut into), place_words::<STRUCT>(nowhere, &mut into)), (0, 0), "{nowhere:?}, where nothing lies, is read");
            }
            // Given back, but for its address, which another of the tests' threads might take.
            assert!(mprotect(at as *mut c_void, MOST, 0) == 0);
            for from in [0, 8, MOST - STRUCT, MOST - 1] {
                let gone = at.byte_add(from);
                assert_eq!((place_words::<8>(gone, &mut into), place_words::<STRUCT>(gone, &mut into)), (0, 0), "what lay {from} bytes in is read once it is given back");
            }
        }
    }

    /// A reference's place given a number is no valid program, so a module with no better method is handed over by a this alone.
    #[test]
    fn a_map_packed_is_the_map() {
        // A loop's plain copy goes back to its first instruction.
        let map = [(0, 0), (1, 9), (900, 70_000), (12, 70_030), (0x7FFF_FFFF, 0x7FFF_FFFF)];
        assert!(unpacked(&packed(&map)).eq(map) && packed(&map[..2]).len() == 4);
    }

    #[test]
    fn a_method_taking_a_reference_or_a_long_never_hands_a_site_over() {
        for value in [0x0A, 0x0B, 0x0E, 0x1C] {
            assert!(suits(1, &[0x20, 1, 0x01, value]).is_none(), "a method taking {value:#x} is taken");
        }
        assert!(suits(1, &[0x20, 1, 0x01, 0x12, 0x05]).is_none() && suits(1, &[0x20, 1, 0x01, 0x1D, 0x08]).is_none());
        let best = [&[0x20, 0, 0x01][..], &[0x20, 1, 0x01, 0x18], &[0x20, 1, 0x01, 0x08]].iter().filter_map(|s| suits(1, s)).min_by_key(|(worth, _)| *worth).unwrap();
        assert!(best.0 == 0 && best.1.two && suits(1, &[0x20, 0, 0x01]).is_some_and(|(_, s)| !s.two));
    }
}
