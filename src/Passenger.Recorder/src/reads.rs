//! The proof of recording what a method's code reads (#3794), off unless the program's environment names PASSENGER_READS_PROOF: the
//! planned methods' IL is moved as they are compiled (il.rs), each value read is copied into its thread's own room, and
//! as the program ends what came is written to the file the variable names, which the proof's test reads.

use crate::il::{self, Gives, Tokens};
use crate::plans;
use crate::{CALLS, Hresult, S_OK, info, info_object, method};
use core::cell::Cell;
use core::ffi::c_void;
use core::sync::atomic::{AtomicU8, AtomicU64, Ordering};
use std::collections::HashMap;
use std::fmt::Write;
use std::sync::{Mutex, OnceLock};

const IMETADATAIMPORT: crate::Guid = crate::Guid(0x7DAC_8207, 0xD3AE, 0x4C75, [0x9B, 0x67, 0x92, 0x80, 0x1A, 0x49, 0x7D, 0x44]);

/// The slots of IMetaDataImport the proof calls.
mod import {
    pub const GET_TYPE_DEF_PROPS: usize = 12;
    pub const GET_TYPE_REF_PROPS: usize = 14;
    pub const GET_METHOD_PROPS: usize = 30;
    pub const GET_MEMBER_REF_PROPS: usize = 31;
    pub const GET_SIGNATURE: usize = 41;
    pub const GET_TYPE_SPEC: usize = 44;
    pub const GET_FIELD_PROPS: usize = 57;
}

/// Eight-byte words each thread keeps its reads in, a power of two; past them the oldest are written over.
const ROOM: usize = 1 << 18;
/// The most bytes copied of an object, and those of a struct on the stack.
const OBJECT: usize = 128;
const STRUCT: usize = 64;

struct Room {
    at: u64,
    thread: u64,
    words: Box<[u64; ROOM]>,
}

struct Place {
    token: u32,
    site: il::Site,
}

struct Module {
    import: usize,
    signature: Option<il::Signature>,
}

/// What the proof keeps: its file, whether each read is behind a byte, whether loops are laid twice, the reads' places, modules and moved methods.
pub struct Proof {
    path: String,
    guarded: bool,
    /// Whether loops are laid twice, and what each method's own word of wanting their reads is then.
    loops: Option<u8>,
    places: Mutex<Vec<Place>>,
    modules: Mutex<HashMap<usize, Module>>,
    moved: Mutex<HashMap<(usize, u32), Kept>>,
    rooms: Mutex<Vec<usize>>,
    said: Mutex<String>,
    /// Where each open call of a planned method stood at each throw: its depth, token and offset in the method's own IL, which
    /// the runtime maps the moved one's back to.
    throws: Mutex<Vec<(usize, u32, u32)>>,
    missed: AtomicU64,
}

struct Kept {
    /// Where the moved body lies, which tells whether the method's IL is still it: Hot Reload gives it another.
    body: usize,
    address: u32,
    map: Vec<(u32, u32)>,
}

pub static PROOF: OnceLock<Proof> = OnceLock::new();
/// 0 while no read is wanted, looked at before each where the proof asks for guarded reads.
static WANTED: AtomicU8 = AtomicU8::new(1);

thread_local! {
    static MINE: Cell<*mut Room> = const { Cell::new(core::ptr::null_mut()) };
}

/// Takes the proof's variable, before the program's code runs: `PATH`, or `PATH;guarded` or `PATH;off`, each read then
/// behind a byte that says whether it is wanted, 1 or 0; or `PATH;loops` or `PATH;loops off`, each loop that reads then laid
/// twice, its plain copy running while neither the recorder, as `loops` says, nor the debugger wants its reads.
pub fn start() -> bool {
    let Ok(said) = std::env::var("PASSENGER_READS_PROOF") else { return false };
    if cfg!(target_pointer_width = "32") {
        return false;
    }
    unsafe { std::env::remove_var("PASSENGER_READS_PROOF") };
    let (path, how) = said.split_once(';').unwrap_or((&said, ""));
    WANTED.store((how != "off") as u8, Ordering::Relaxed);
    PROOF
        .set(Proof {
            path: path.to_string(),
            guarded: matches!(how, "guarded" | "off"),
            loops: match how {
                "loops" => Some(1),
                "loops off" => Some(0),
                _ => None,
            },
            places: Mutex::default(),
            modules: Mutex::default(),
            moved: Mutex::default(),
            rooms: Mutex::default(),
            said: Mutex::default(),
            throws: Mutex::default(),
            missed: AtomicU64::new(0),
        })
        .is_ok()
}

/// Whether each loop that reads is laid twice, which the debugger follows its breakpoints into.
pub fn lays_loops_twice() -> bool {
    PROOF.get().is_some_and(|proof| proof.loops.is_some())
}

#[cold]
fn room() -> *mut Room {
    let words = vec![0u64; ROOM].into_boxed_slice().try_into().ok();
    let Some(words) = words else { return core::ptr::null_mut() };
    let mut thread = 0usize;
    let info = info_object();
    unsafe {
        let current: unsafe extern "system" fn(*mut c_void, *mut usize) -> Hresult = method(info, info::GET_CURRENT_THREAD_ID);
        current(info, &mut thread);
    }
    let made = Box::into_raw(Box::new(Room { at: 0, thread: thread as u64, words }));
    if let Some(proof) = PROOF.get()
        && let Ok(mut rooms) = proof.rooms.lock()
    {
        rooms.push(made as usize);
    }
    MINE.with(|cell| cell.set(made));
    made
}

/// Copies `count` words at `from` behind their site, those of one read never apart.
#[inline(always)]
unsafe fn keep(site: u32, count: usize, from: *const u64) {
    unsafe {
        let mut mine = MINE.with(Cell::get);
        if mine.is_null() {
            mine = room();
            if mine.is_null() {
                return;
            }
        }
        let room = &mut *mine;
        let mut at = room.at as usize & (ROOM - 1);
        if at + count + 1 > ROOM {
            room.words[at] = 0;
            room.at += (ROOM - at) as u64;
            at = 0;
        }
        let to = room.words.as_mut_ptr().add(at);
        *to = site as u64 | (count as u64) << 32;
        for k in 0..count {
            *to.add(1 + k) = from.add(k).read_unaligned();
        }
        room.at += 1 + count as u64;
    }
}

thread_local! {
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

unsafe extern "C" fn hand_whole(value: u64, site: u32) {
    unsafe { keep(site, 1, &value) }
}

/// An object read: its address and its first bytes, its type's own word among them.
unsafe extern "C" fn hand_reference(object: *const u64, site: u32) {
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
        let size = (base + elements).saturating_sub(8).min(OBJECT);
        keep(site, size.div_ceil(8), object)
    }
}

unsafe extern "C" fn hand_struct(value: *const u64, site: u32) {
    unsafe { keep(site, STRUCT / 8, value) }
}

/// Whether a method's signature can hand a read over, and how well: a this and an int best, no value of a struct's or a
/// fraction's in it, as those take registers of their own.
fn suits(token: u32, signature: &[u8]) -> Option<(u32, il::Signature)> {
    if signature.len() < 3 || signature[0] != 0x20 || signature[1] > 1 {
        return None;
    }
    let returns = match gives(&signature[2..], None, None) {
        Gives::Nothing => false,
        Gives::Whole | Gives::Reference => true,
        _ => return None,
    };
    if signature[1] == 0 {
        return Some((100 + returns as u32, il::Signature { token, two: false, returns }));
    }
    let value = signature.get(2 + length(&signature[2..])..)?;
    let worth = match value.first()? {
        0x08 | 0x09 => 0,
        // A native integer's place takes the site's number too; a long's or a reference's makes the program invalid.
        0x18 | 0x19 => 10,
        _ => return None,
    };
    Some((worth + returns as u32, il::Signature { token, two: true, returns }))
}

impl Module {
    fn new(info: *mut c_void, id: usize) -> Module {
        let mut import: *mut c_void = core::ptr::null_mut();
        unsafe {
            let ask: unsafe extern "system" fn(*mut c_void, usize, u32, *const crate::Guid, *mut *mut c_void) -> Hresult = method(info, info::GET_MODULE_METADATA);
            if ask(info, id, 0, &IMETADATAIMPORT, &mut import) != S_OK || import.is_null() {
                return Module { import: 0, signature: None };
            }
        }
        let mut module = Module { import: import as usize, signature: None };
        module.signature = (1..0x0100_0000u32).map(|row| 0x0600_0000 | row).map_while(|token| module.method(token).map(|s| (token, s))).filter_map(|(token, s)| suits(token, s)).min_by_key(|(worth, _)| *worth).map(|(_, s)| s);
        module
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
    fn address(&self, token: u32) -> u32 {
        self.described(token).map_or(0, |(_, address)| address)
    }

    fn method(&self, token: u32) -> Option<&'static [u8]> {
        self.described(token).map(|(signature, _)| signature)
    }

    fn described(&self, token: u32) -> Option<(&'static [u8], u32)> {
        let (mut class, mut length, mut flags, mut signature, mut size, mut address, mut implementation) = (0u32, 0u32, 0u32, core::ptr::null::<u8>(), 0u32, 0u32, 0u32);
        let import = self.import as *mut c_void;
        unsafe {
            let ask: unsafe extern "system" fn(*mut c_void, u32, *mut u32, *mut u16, u32, *mut u32, *mut u32, *mut *const u8, *mut u32, *mut u32, *mut u32) -> Hresult =
                method(import, import::GET_METHOD_PROPS);
            (ask(import, token, &mut class, core::ptr::null_mut(), 0, &mut length, &mut flags, &mut signature, &mut size, &mut address, &mut implementation) >= 0
                && !signature.is_null())
            .then(|| (core::slice::from_raw_parts(signature, size as usize), address))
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

    /// A field of the module's own: its signature, None where its value can't change or the compiler named it or its type.
    fn field_of(&self, token: u32) -> Option<&'static [u8]> {
        let (mut class, mut name, mut length, mut flags, mut signature, mut size) = (0u32, [0u16; 256], 0u32, 0u32, core::ptr::null::<u8>(), 0u32);
        let (mut kind, mut value, mut characters) = (0u32, core::ptr::null::<u8>(), 0u32);
        let import = self.import as *mut c_void;
        type Ask = unsafe extern "system" fn(*mut c_void, u32, *mut u32, *mut u16, u32, *mut u32, *mut u32, *mut *const u8, *mut u32, *mut u32, *mut *const u8, *mut u32) -> Hresult;
        let read = unsafe {
            let ask: Ask = method(import, import::GET_FIELD_PROPS);
            ask(import, token, &mut class, name.as_mut_ptr(), name.len() as u32, &mut length, &mut flags, &mut signature, &mut size, &mut kind, &mut value, &mut characters) >= 0
        };
        if !read || signature.is_null() || flags & 0x20 != 0 || name[0] == b'<' as u16 && name[1] != b'>' as u16 || self.type_name(class).starts_with('<') {
            return None;
        }
        Some(unsafe { core::slice::from_raw_parts(signature, size as usize) })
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

    /// Whether what a library's method gives is worked out of what it is given: Math's all, and of a string's those that
    /// read its characters alone.
    fn works_out(&self, token: u32, parent: u32) -> bool {
        if parent >> 24 != 0x01 {
            return false;
        }
        let (mut scope, mut name, mut length) = (0u32, [0u16; 64], 0u32);
        let import = self.import as *mut c_void;
        unsafe {
            let ask: unsafe extern "system" fn(*mut c_void, u32, *mut u32, *mut u16, u32, *mut u32) -> Hresult = method(import, import::GET_TYPE_REF_PROPS);
            ask(import, parent, &mut scope, name.as_mut_ptr(), name.len() as u32, &mut length);
        }
        let text = |name: &[u16; 64], length: u32| String::from_utf16_lossy(&name[..(length as usize).saturating_sub(1).min(63)]);
        match text(&name, length).as_str() {
            "System.Math" => true,
            "System.String" => {
                unsafe {
                    let ask: unsafe extern "system" fn(*mut c_void, u32, *mut u32, *mut u16, u32, *mut u32, *mut *const u8, *mut u32) -> Hresult = method(import, import::GET_MEMBER_REF_PROPS);
                    ask(import, token, core::ptr::null_mut(), name.as_mut_ptr(), name.len() as u32, &mut length, core::ptr::null_mut(), core::ptr::null_mut());
                }
                matches!(text(&name, length).as_str(), "get_Length" | "get_Chars" | "op_Equality" | "op_Inequality" | "IsNullOrEmpty")
            }
            _ => false,
        }
    }

    /// The generic arguments a type's signature gives, from its start.
    fn arguments(&self, parent: u32) -> Option<&'static [u8]> {
        let signature = if parent >> 24 == 0x1B { self.type_spec(parent)? } else { return None };
        (signature.first() == Some(&0x15)).then(|| {
            let (_, size) = number(&signature[2..]);
            &signature[2 + size..]
        })
    }

    /// Whether a member's type is the module's own.
    fn owns(&self, parent: u32) -> bool {
        match parent >> 24 {
            0x02 | 0x06 => true,
            0x1B => self.type_spec(parent).is_some_and(|s| s.first() == Some(&0x15) && s.len() > 2 && number(&s[2..]).0 & 3 == 0),
            _ => false,
        }
    }
}

struct Member {
    parent: u32,
    signature: &'static [u8],
}

/// A compressed number of a signature, and its bytes.
fn number(bytes: &[u8]) -> (u32, usize) {
    match bytes {
        [a, ..] if a & 0x80 == 0 => (*a as u32, 1),
        [a, b, ..] if a & 0xC0 == 0x80 => (((*a as u32 & 0x3F) << 8) | *b as u32, 2),
        [a, b, c, d, ..] => (((*a as u32 & 0x1F) << 24) | (*b as u32) << 16 | (*c as u32) << 8 | *d as u32, 4),
        _ => (0, 1),
    }
}

/// The bytes a type takes in a signature.
fn length(bytes: &[u8]) -> usize {
    match bytes.first() {
        Some(0x0F | 0x10 | 0x1D | 0x45) => 1 + length(&bytes[1..]),
        Some(0x11 | 0x12 | 0x13 | 0x1E) => 1 + number(&bytes[1..]).1,
        Some(0x1F | 0x20) => {
            let size = 1 + number(&bytes[1..]).1;
            size + length(&bytes[size..])
        }
        Some(0x15) => {
            let mut at = 2 + number(&bytes[2..]).1;
            let (count, size) = number(&bytes[at..]);
            at += size;
            for _ in 0..count {
                at += length(&bytes[at.min(bytes.len())..]);
            }
            at
        }
        _ => 1,
    }
}

/// What a type of a signature is on the stack, its parameters those of `class` (a type's arguments) or `given` (a method's).
fn gives(bytes: &[u8], class: Option<&[u8]>, given: Option<&[u8]>) -> Gives {
    let nth = |arguments: Option<&[u8]>| {
        let arguments = arguments?;
        let (count, mut at) = number(arguments);
        let (wanted, _) = number(&bytes[1..]);
        for _ in 0..wanted.min(count) {
            at += length(arguments.get(at..)?);
        }
        arguments.get(at..).map(|a| gives(a, None, None))
    };
    match bytes.first() {
        Some(0x01) | None => Gives::Nothing,
        Some(0x02..=0x0B | 0x18 | 0x19) => Gives::Whole,
        Some(0x0C | 0x0D | 0x11) => Gives::Struct,
        Some(0x0E | 0x12 | 0x14 | 0x1C | 0x1D) => Gives::Reference,
        Some(0x15) => if bytes.get(1) == Some(&0x11) { Gives::Struct } else { Gives::Reference },
        Some(0x1F | 0x20) => gives(&bytes[1 + number(&bytes[1..]).1..], class, given),
        Some(0x13) => nth(class).unwrap_or(Gives::Other),
        Some(0x1E) => nth(given).unwrap_or(Gives::Other),
        _ => Gives::Other,
    }
}

/// A method's return type in its signature.
fn returned(signature: &[u8]) -> &[u8] {
    let mut at = 1;
    if signature[0] & 0x10 != 0 {
        at += number(&signature[at..]).1;
    }
    at += number(&signature[at..]).1;
    &signature[at..]
}

impl Tokens for Module {
    fn call(&self, token: u32) -> Gives {
        let (token, given) = if token >> 24 == 0x2B { return self.instantiated(token) } else { (token, None) };
        if token >> 24 != 0x0A {
            return Gives::Nothing;
        }
        let Some(member) = self.member(token) else { return Gives::Nothing };
        if self.owns(member.parent) || self.works_out(token, member.parent) {
            return Gives::Nothing;
        }
        gives(returned(member.signature), self.arguments(member.parent), given)
    }

    fn field(&self, token: u32) -> Gives {
        match token >> 24 {
            0x04 => self.field_of(token).map_or(Gives::Nothing, |s| gives(&s[1..], None, None)),
            0x0A => self.member(token).filter(|m| !self.owns(m.parent)).map_or(Gives::Nothing, |m| gives(&m.signature[1..], self.arguments(m.parent), None)),
            _ => Gives::Nothing,
        }
    }

    fn element(&self, token: u32) -> Gives {
        if token >> 24 == 0x1B { self.type_spec(token).map_or(Gives::Other, |s| gives(s, None, None)) } else { Gives::Struct }
    }

    fn local(&self, locals: u32, index: u16) -> Gives {
        let Some(signature) = (locals != 0).then(|| self.signature_at(import::GET_SIGNATURE, locals)).flatten() else { return Gives::Other };
        let Some(types) = signature.get(1..) else { return Gives::Other };
        let (count, mut at) = number(types);
        for _ in 0..(index as u32).min(count) {
            at += length(types.get(at..).unwrap_or_default());
        }
        types.get(at..).map_or(Gives::Other, |local| gives(local, None, None))
    }
}

impl Module {
    /// A generic method's call, given its type arguments: read by IMetaDataImport2.
    fn instantiated(&self, token: u32) -> Gives {
        const IMPORT2: crate::Guid = crate::Guid(0xFCE5_EFA0, 0x8BBA, 0x4F8E, [0xA0, 0x36, 0x8F, 0x20, 0x22, 0xB0, 0x84, 0x66]);
        const GET_METHOD_SPEC_PROPS: usize = 67;
        let import = self.import as *mut c_void;
        let mut second: *mut c_void = core::ptr::null_mut();
        let (mut parent, mut signature, mut size) = (0u32, core::ptr::null::<u8>(), 0u32);
        unsafe {
            let query: unsafe extern "system" fn(*mut c_void, *const crate::Guid, *mut *mut c_void) -> Hresult = method(import, 0);
            if query(import, &IMPORT2, &mut second) != S_OK || second.is_null() {
                return Gives::Other;
            }
            let ask: unsafe extern "system" fn(*mut c_void, u32, *mut u32, *mut *const u8, *mut u32) -> Hresult = method(second, GET_METHOD_SPEC_PROPS);
            let read = ask(second, token, &mut parent, &mut signature, &mut size) >= 0 && !signature.is_null();
            let release: unsafe extern "system" fn(*mut c_void) -> u32 = method(second, 2);
            release(second);
            if !read {
                return Gives::Other;
            }
        }
        if parent >> 24 != 0x0A {
            return Gives::Nothing;
        }
        let given = unsafe { core::slice::from_raw_parts(signature.add(1), size as usize - 1) };
        let Some(member) = self.member(parent) else { return Gives::Other };
        if self.owns(member.parent) {
            return Gives::Nothing;
        }
        gives(returned(member.signature), self.arguments(member.parent), Some(given))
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

// What the runtime frees the map it is given with: the COM task allocator, malloc elsewhere.
#[cfg(windows)]
#[link(name = "ole32")]
unsafe extern "system" {
    #[link_name = "CoTaskMemAlloc"]
    fn allocated(size: usize) -> *mut c_void;
}

#[cfg(not(windows))]
unsafe extern "C" {
    #[link_name = "malloc"]
    fn allocated(size: usize) -> *mut c_void;
}

/// A method about to be compiled: a planned one's IL is moved, once for all its instantiations, and the runtime told
/// where each instruction went, which it asks of each function.
pub unsafe extern "system" fn compiling(_this: *mut c_void, function_id: usize, _safe: i32) -> Hresult {
    let (Some(proof), Some(calls)) = (PROOF.get(), CALLS.get()) else { return S_OK };
    let info = info_object();
    let (mut class_id, mut module_id, mut token, mut base, mut name_length, mut assembly) = (0usize, 0usize, 0u32, 0usize, 0u32, 0usize);
    unsafe {
        let described: unsafe extern "system" fn(*mut c_void, usize, *mut usize, *mut usize, *mut u32) -> Hresult = method(info, info::GET_FUNCTION_INFO);
        if described(info, function_id, &mut class_id, &mut module_id, &mut token) != S_OK {
            return S_OK;
        }
        let module: unsafe extern "system" fn(*mut c_void, usize, *mut usize, u32, *mut u32, *mut u16, *mut usize) -> Hresult = method(info, info::GET_MODULE_INFO);
        if module(info, module_id, &mut base, 0, &mut name_length, core::ptr::null_mut(), &mut assembly) != S_OK {
            return S_OK;
        }
        let Some(planned) = plans::plan_of(calls.region, module_id as u64, base as u64, token) else { return S_OK };
        if calls.region.u8(planned.plan + crate::layout::plan::FLAGS) & crate::layout::plan_flags::TURN != 0 {
            return S_OK;
        }
        let (Ok(mut modules), Ok(mut moved)) = (proof.modules.lock(), proof.moved.lock()) else { return S_OK };
        let module = modules.entry(module_id).or_insert_with(|| Module::new(info, module_id));
        let (mut header, mut size) = (core::ptr::null::<u8>(), 0u32);
        let read: unsafe extern "system" fn(*mut c_void, usize, u32, *mut *const u8, *mut u32) -> Hresult = method(info, info::GET_IL);
        if read(info, module_id, token, &mut header, &mut size) != S_OK || header.is_null() {
            return S_OK;
        }
        let address = module.address(token);
        if moved.get(&(module_id, token)).is_some_and(|kept| kept.body == header as usize && kept.address != address) {
            // .NET 11 runs an update as a version of the method's code apart, which it gives no profiler to change.
            return S_OK;
        }
        if moved.get(&(module_id, token)).is_none_or(|kept| kept.body != header as usize) {
            moved.remove(&(module_id, token));
            let Some(signature) = module.signature else { return S_OK };
            let Ok(mut places) = proof.places.lock() else { return S_OK };
            let into = il::Into {
                signature,
                functions: if signature.two {
                    [hand_whole as *const () as u64, hand_reference as *const () as u64, hand_struct as *const () as u64]
                } else {
                    [whole_after as *const () as u64, reference_after as *const () as u64, struct_after as *const () as u64]
                },
                site: hand_site as *const () as u64,
                wanted: if proof.guarded { &raw const WANTED as u64 } else { 0 },
                state: match proof.loops {
                    Some(wanted) => {
                        calls.region.set_u8(planned.plan + crate::layout::plan::WANTED, wanted);
                        calls.region.at(planned.plan + crate::layout::plan::WANTED) as u64
                    }
                    None => 0,
                },
            };
            let Some(made) = il::moved(core::slice::from_raw_parts(header, size as usize), module, &into, places.len() as u32) else { return S_OK };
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
            let hr = set(info, module_id, token, room);
            if hr != S_OK {
                note(proof, format_args!("refused {token:08x} {hr:08x}"));
                return S_OK;
            }
            places.extend(made.sites.iter().map(|&site| Place { token, site }));
            proof.missed.fetch_add(made.missed as u64, Ordering::Relaxed);
            let flags = planned.plan + crate::layout::plan::FLAGS;
            let twice = if made.twice { crate::layout::plan_flags::LOOPS_TWICE } else { 0 };
            calls.region.set_u8(flags, calls.region.u8(flags) | crate::layout::plan_flags::MOVED | twice);
            // The runtime may keep the body elsewhere than where it was given.
            read(info, module_id, token, &mut header, &mut size);
            moved.insert((module_id, token), Kept { body: header as usize, address, map: made.map });
        }
        if let Some(kept) = moved.get(&(module_id, token)) {
            let entries = allocated(kept.map.len() * core::mem::size_of::<Mapped>()) as *mut Mapped;
            if !entries.is_null() {
                for (n, &(old, new)) in kept.map.iter().enumerate() {
                    entries.add(n).write(Mapped { old, new, accurate: 1 });
                }
                let told: unsafe extern "system" fn(*mut c_void, usize, i32, u32, *mut Mapped) -> Hresult = method(info, info::SET_IL_MAP);
                let hr = told(info, function_id, 1, kept.map.len() as u32, entries);
                if hr != S_OK {
                    note(proof, format_args!("unmapped {token:08x} {hr:08x}"));
                }
            }
        }
    }
    S_OK
}

fn note(proof: &Proof, what: core::fmt::Arguments) {
    if let Ok(mut said) = proof.said.lock() {
        let _ = writeln!(said, "{what}");
    }
}

unsafe extern "system" fn frame(function_id: usize, ip: usize, _frame: usize, _size: u32, _context: *mut u8, into: *mut c_void) -> Hresult {
    let frames = unsafe { &mut *(into as *mut Vec<(usize, usize)>) };
    if function_id != 0 {
        frames.push((function_id, ip));
    }
    (frames.len() >= 64) as Hresult
}

/// An exception thrown: where each open call of a planned method stood, by the runtime's own walk of the thread's stack.
/// No collection or stop of the debugger's gets past this thread meanwhile, so it waits on no lock a thread compiling holds.
pub unsafe extern "system" fn thrown(_this: *mut c_void, _object: usize) -> Hresult {
    let (Some(proof), Some(calls)) = (PROOF.get(), CALLS.get()) else { return S_OK };
    let info = info_object();
    let mut frames: Vec<(usize, usize)> = Vec::with_capacity(64);
    unsafe {
        type Frame = unsafe extern "system" fn(usize, usize, usize, u32, *mut u8, *mut c_void) -> Hresult;
        let walk: unsafe extern "system" fn(*mut c_void, usize, Frame, u32, *mut c_void, *const u8, u32) -> Hresult = method(info, info::DO_STACK_SNAPSHOT);
        walk(info, 0, frame, 0, (&raw mut frames).cast(), core::ptr::null(), 0);
        for (depth, &(function_id, ip)) in frames.iter().enumerate() {
            if !calls.functions.hooks(function_id as u64) {
                continue;
            }
            let (mut class_id, mut module_id, mut token, mut start, mut size) = (0usize, 0usize, 0u32, 0usize, 0u32);
            let described: unsafe extern "system" fn(*mut c_void, usize, *mut usize, *mut usize, *mut u32) -> Hresult = method(info, info::GET_FUNCTION_INFO);
            described(info, function_id, &mut class_id, &mut module_id, &mut token);
            let code: unsafe extern "system" fn(*mut c_void, usize, *mut usize, *mut u32) -> Hresult = method(info, info::GET_CODE_INFO);
            code(info, function_id, &mut start, &mut size);
            let mut map = vec![[0u32; 3]; 4096];
            let mut count = 0u32;
            let asked: unsafe extern "system" fn(*mut c_void, usize, u32, *mut u32, *mut [u32; 3]) -> Hresult = method(info, info::GET_IL_TO_NATIVE_MAPPING);
            asked(info, function_id, map.len() as u32, &mut count, map.as_mut_ptr());
            // Every frame stands at the address its call returns to, one past the call.
            let native = (ip - start).saturating_sub(1) as u32;
            let at = map.iter().take(count as usize).filter(|m| m[0] < 0xFFFF_FF00 && m[1] <= native).max_by_key(|m| m[1]).map_or(u32::MAX, |m| m[0]);
            if let Ok(mut throws) = proof.throws.lock() {
                throws.push((depth, token, at));
            }
        }
    }
    S_OK
}

/// What came, written as the program ends: each thread's reads in turn.
pub fn end() {
    let Some(proof) = PROOF.get() else { return };
    let (Ok(places), Ok(rooms), Ok(modules), Ok(said)) = (proof.places.lock(), proof.rooms.lock(), proof.modules.lock(), proof.said.lock()) else { return };
    let mut out = said.clone();
    let _ = writeln!(out, "places {} missed {} modules {} without {}", places.len(), proof.missed.load(Ordering::Relaxed), modules.len(), modules.values().filter(|m| m.signature.is_none()).count());
    if let Ok(throws) = proof.throws.lock() {
        for &(depth, token, at) in throws.iter() {
            let _ = writeln!(out, "thrown {depth} {token:08x} {at}");
        }
    }
    for &room in rooms.iter() {
        let room = unsafe { &*(room as *const Room) };
        let _ = writeln!(out, "thread {:x} words {}", room.thread, room.at);
        if room.at as usize > ROOM {
            continue;
        }
        let mut at = 0usize;
        while at < room.at as usize {
            let (site, count) = (room.words[at] as u32 as usize, (room.words[at] >> 32) as usize);
            let Some(place) = places.get(site) else { break };
            let words = &room.words[at + 1..at + 1 + count];
            let _ = write!(out, "read {:08x} {} {:?}", place.token, place.site.offset, place.site.kind);
            for word in words {
                let _ = write!(out, " {word:x}");
            }
            out.push('\n');
            at += 1 + count;
        }
    }
    let _ = std::fs::write(&proof.path, out);
}

#[cfg(test)]
mod tests {
    use super::*;

    /// A reference's place given a number is no valid program, so a module with no better method is handed over by a this alone.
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
