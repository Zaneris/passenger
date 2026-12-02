//! The stream between the relay and Passenger, as Passenger's RelayConnection reads and writes it. A frame is its length,
//! a request id (0 for what the relay says unasked) and its body, every number little-endian. Passenger asks for a call
//! (an object the relay handed out, a slot of its table and up to 11 arguments), says go, or lets go of objects; the relay
//! answers each call with its HRESULT and what the callee wrote, and says hello and each managed callback unasked.

use crate::com::{self, E_INVALIDARG, E_OUTOFMEMORY, E_POINTER, Hresult};
use alloc::alloc::{Layout, alloc_zeroed, dealloc};
use alloc::vec::Vec;
use core::ffi::c_void;

/// The longest frame either side sends.
pub const LONGEST_FRAME: u32 = 64 << 20;
pub const MOST_ARGUMENTS: usize = 11;

/// What a frame from Passenger asks, its body's first byte after the request id.
pub mod ask {
    pub const CALL: u8 = 1;
    pub const GO: u8 = 2;
    pub const RELEASE: u8 = 3;
    /// A client's first frame, the token after it.
    pub const TOKEN: u8 = 4;
}

/// What the relay says unasked, its body's first byte.
pub mod say {
    pub const HELLO: u8 = 0x80;
    pub const CALLBACK: u8 = 0x81;
}

/// A call's argument: a number, room the callee writes, bytes it reads, both, or room for the objects it hands back.
pub mod kind {
    pub const NUMBER: u8 = 0;
    pub const OUT: u8 = 1;
    pub const IN: u8 = 2;
    pub const IN_OUT: u8 = 3;
    pub const OBJECTS: u8 = 4;
}

/// A frame being written: room for its length and request id, then its body.
pub struct Frame(Vec<u8>);

impl Frame {
    pub fn new(id: u32) -> Frame {
        let mut bytes = Vec::with_capacity(64);
        bytes.extend_from_slice(&[0; 4]);
        bytes.extend_from_slice(&id.to_le_bytes());
        Frame(bytes)
    }

    pub fn u8(&mut self, value: u8) {
        self.0.push(value);
    }

    pub fn u32(&mut self, value: u32) {
        self.0.extend_from_slice(&value.to_le_bytes());
    }

    pub fn u64(&mut self, value: u64) {
        self.0.extend_from_slice(&value.to_le_bytes());
    }

    pub fn bytes(&mut self, value: &[u8]) {
        self.0.extend_from_slice(value);
    }

    /// The whole frame, its length written in.
    pub fn finished(mut self) -> Vec<u8> {
        let length = (self.0.len() - 4) as u32;
        self.0[..4].copy_from_slice(&length.to_le_bytes());
        self.0
    }
}

/// A frame's body read in turn, each read None once it runs past the end.
struct Reader<'a>(&'a [u8]);

impl<'a> Reader<'a> {
    fn take(&mut self, count: usize) -> Option<&'a [u8]> {
        if self.0.len() < count {
            return None;
        }
        let (taken, rest) = self.0.split_at(count);
        self.0 = rest;
        Some(taken)
    }

    fn u8(&mut self) -> Option<u8> {
        self.take(1).map(|bytes| bytes[0])
    }

    fn u32(&mut self) -> Option<u32> {
        self.take(4).and_then(|bytes| bytes.try_into().ok()).map(u32::from_le_bytes)
    }

    fn u64(&mut self) -> Option<u64> {
        self.take(8).and_then(|bytes| bytes.try_into().ok()).map(u64::from_le_bytes)
    }
}

/// Zeroed room for an argument, let go with the call, aligned as the C library's heap aligns any (a thread's context is
/// written into one).
struct Room {
    at: *mut u8,
    layout: Layout,
}

impl Room {
    fn zeroed(size: usize) -> Option<Room> {
        let layout = Layout::from_size_align(size.max(1), 16).ok()?;
        let at = unsafe { alloc_zeroed(layout) };
        if at.is_null() { None } else { Some(Room { at, layout }) }
    }

    fn bytes(&self, size: usize) -> &[u8] {
        unsafe { core::slice::from_raw_parts(self.at, size) }
    }
}

impl Drop for Room {
    fn drop(&mut self) {
        unsafe { dealloc(self.at, self.layout) };
    }
}

/// A call Passenger asked for, read whole and its rooms made, not yet made.
pub struct Call {
    object: u64,
    slot: u32,
    arguments: [u64; MOST_ARGUMENTS],
    count: usize,
    kinds: [u8; MOST_ARGUMENTS],
    /// Each argument's size as Passenger gave it: its bytes, or its count of objects.
    sizes: [u32; MOST_ARGUMENTS],
    rooms: [Option<Room>; MOST_ARGUMENTS],
}

/// The callee of every call: its object, then 11 arguments, each passed as a number or a pointer to its room.
type AnyMethod = unsafe extern "system" fn(*mut c_void, u64, u64, u64, u64, u64, u64, u64, u64, u64, u64, u64) -> Hresult;

impl Call {
    /// The call a frame's body asks for, after its request id and ask; refused unmade with an HRESULT where it runs past
    /// the frame, names no object, or would bring back more than a frame holds.
    pub fn read(body: &[u8]) -> Result<Call, Hresult> {
        if body.len() < 13 {
            return Err(E_INVALIDARG);
        }
        let mut reader = Reader(body);
        let object = reader.u64().ok_or(E_INVALIDARG)?;
        let slot = reader.u32().ok_or(E_INVALIDARG)?;
        let count = reader.u8().ok_or(E_INVALIDARG)? as usize;
        if object == 0 {
            return Err(E_POINTER);
        }
        if count > MOST_ARGUMENTS {
            return Err(E_INVALIDARG);
        }
        let mut call = Call { object, slot, arguments: [0; MOST_ARGUMENTS], count, kinds: [0; MOST_ARGUMENTS], sizes: [0; MOST_ARGUMENTS], rooms: Default::default() };
        // The answer's length: its HRESULT, then for each argument what comes back for it.
        let mut answer = 8u64;
        for i in 0..count {
            let kind = reader.u8().ok_or(E_INVALIDARG)?;
            call.kinds[i] = kind;
            if kind == kind::NUMBER {
                call.arguments[i] = reader.u64().ok_or(E_INVALIDARG)?;
                continue;
            }
            if kind > kind::OBJECTS {
                return Err(E_INVALIDARG);
            }
            let size = reader.u32().ok_or(E_INVALIDARG)?;
            call.sizes[i] = size;
            answer += match kind {
                kind::IN => 0,
                kind::OBJECTS => 4 + size as u64 * 16,
                _ => 4 + size as u64,
            };
            if answer > LONGEST_FRAME as u64 {
                return Err(E_INVALIDARG);
            }
            let bytes = if kind == kind::OBJECTS { size as usize * 8 } else { size as usize };
            let carried = if kind == kind::IN || kind == kind::IN_OUT { Some(reader.take(bytes).ok_or(E_INVALIDARG)?) } else { None };
            let room = Room::zeroed(bytes).ok_or(E_OUTOFMEMORY)?;
            if let Some(carried) = carried {
                unsafe { core::ptr::copy_nonoverlapping(carried.as_ptr(), room.at, bytes) };
            }
            call.arguments[i] = room.at as u64;
            call.rooms[i] = Some(room);
        }
        Ok(call)
    }

    /// Makes the call: the method at its slot of its object's table, with every argument.
    pub unsafe fn make(&self) -> Hresult {
        let object = self.object as *mut c_void;
        let method: AnyMethod = unsafe { com::slot(object, self.slot as usize) };
        let a = &self.arguments;
        unsafe { method(object, a[0], a[1], a[2], a[3], a[4], a[5], a[6], a[7], a[8], a[9], a[10]) }
    }

    /// The answer to request `id` once the call was made: its HRESULT, then what the callee wrote in each room that
    /// comes back, each object it handed back with its identity.
    pub fn answer(&self, id: u32, made: Hresult) -> Vec<u8> {
        let mut frame = Frame::new(id);
        frame.u32(made as u32);
        for i in 0..self.count {
            let Some(room) = &self.rooms[i] else { continue };
            match self.kinds[i] {
                kind::OUT | kind::IN_OUT => {
                    frame.u32(self.sizes[i]);
                    frame.bytes(room.bytes(self.sizes[i] as usize));
                }
                kind::OBJECTS => {
                    frame.u32(self.sizes[i]);
                    // An enumerator that fails partway has handed out the objects before the failure.
                    for each in room.bytes(self.sizes[i] as usize * 8).chunks_exact(8) {
                        let pointer = u64::from_le_bytes([each[0], each[1], each[2], each[3], each[4], each[5], each[6], each[7]]);
                        frame.u64(pointer);
                        frame.u64(com::identity_of(pointer));
                    }
                }
                _ => {}
            }
        }
        frame.finished()
    }
}

/// An answer to request `id` that is its HRESULT alone: a call refused unmade, or go's.
pub fn alone(id: u32, hr: Hresult) -> Vec<u8> {
    let mut frame = Frame::new(id);
    frame.u32(hr as u32);
    frame.finished()
}

/// What the relay says first: the app's process, its ICorDebug and the callbacks' object.
pub fn hello(process: u32, cordebug: u64, callbacks: u64) -> Vec<u8> {
    let mut frame = Frame::new(0);
    frame.u8(say::HELLO);
    frame.u32(process);
    frame.u64(cordebug);
    frame.u64(callbacks);
    frame.finished()
}

/// A managed callback: its interface (1 to 4), its method's place, and each argument by `kinds`: o an object, which
/// Passenger keeps a reference to, with its identity; i a number; s a UTF-16 string; b bytes counted by the next argument.
pub fn callback(interface: u8, slot: u8, kinds: &[u8], arguments: &[u64; 7]) -> Vec<u8> {
    let mut frame = Frame::new(0);
    frame.u8(say::CALLBACK);
    frame.u8(interface);
    frame.u8(slot);
    frame.u8(kinds.len() as u8);
    for (i, kind) in kinds.iter().enumerate().take(arguments.len()) {
        let argument = arguments[i];
        match kind {
            b'o' => {
                if argument != 0 {
                    unsafe { com::add_ref(argument as *mut c_void) };
                }
                frame.u64(argument);
                frame.u64(com::identity_of(argument));
            }
            b'i' => frame.u64(argument),
            b's' => {
                let text = argument as *const u16;
                let mut length = 0usize;
                while !text.is_null() && unsafe { *text.add(length) } != 0 {
                    length += 1;
                }
                frame.u32(length as u32 * 2);
                if length > 0 {
                    frame.bytes(unsafe { core::slice::from_raw_parts(text as *const u8, length * 2) });
                }
            }
            b'b' => {
                let count = arguments.get(i + 1).map_or(0, |count| *count as u32);
                let bytes = argument as *const u8;
                if bytes.is_null() || count == 0 {
                    frame.u32(0);
                } else {
                    frame.u32(count);
                    frame.bytes(unsafe { core::slice::from_raw_parts(bytes, count as usize) });
                }
            }
            _ => {}
        }
    }
    frame.finished()
}

/// The length a client's first frame has where it gives `token`: its request id, the ask, the token.
pub fn token_frame_length(token: &[u8]) -> u32 {
    (4 + 1 + token.len()) as u32
}

/// Whether a client's first frame's body gives `token`: compared whole, whatever differs, so its time says nothing of
/// where.
pub fn gives_token(body: &[u8], token: &[u8]) -> bool {
    if body.len() != 4 + 1 + token.len() {
        return false;
    }
    let mut differs = body[4] ^ ask::TOKEN;
    for (given, kept) in body[5..].iter().zip(token) {
        differs |= given ^ kept;
    }
    differs == 0
}

/// The objects a release's body (after its request id and ask) lets go of, as many as it names and the frame carries.
pub fn released(body: &[u8]) -> impl Iterator<Item = u64> + '_ {
    let mut reader = Reader(body);
    let count = reader.u32().unwrap_or(0) as usize;
    reader.0.chunks_exact(8).take(count).map(|each| u64::from_le_bytes([each[0], each[1], each[2], each[3], each[4], each[5], each[6], each[7]]))
}

#[cfg(test)]
pub mod tests {
    use super::*;
    use crate::com::{Guid, IUNKNOWN, Method, Object, S_OK, method};
    use core::sync::atomic::{AtomicU32, AtomicU64, Ordering};

    /// An object of the runtime's, as a test makes one: its identity is the object itself, its references counted, and
    /// its slot 3 writes what a call of it is checked by.
    #[repr(C)]
    pub struct Fake {
        object: Object,
        pub references: AtomicU32,
        pub called: AtomicU64,
    }

    unsafe extern "system" fn fake_query(this: *mut c_void, iid: *const Guid, out: *mut *mut c_void) -> Hresult {
        if unsafe { *iid } != IUNKNOWN {
            return com::E_NOINTERFACE;
        }
        unsafe { fake_add_ref(this) };
        unsafe { *out = this };
        S_OK
    }

    unsafe extern "system" fn fake_add_ref(this: *mut c_void) -> u32 {
        unsafe { &*(this as *const Fake) }.references.fetch_add(1, Ordering::Relaxed) + 1
    }

    unsafe extern "system" fn fake_release(this: *mut c_void) -> u32 {
        unsafe { &*(this as *const Fake) }.references.fetch_sub(1, Ordering::Relaxed) - 1
    }

    /// Slot 3: fills its first argument's 4 bytes of room with 0x0D0C0B0A, sums its in-out room's bytes into its first
    /// byte, hands back the object its fourth argument names into its third's room, and returns its fifth argument.
    unsafe extern "system" fn fake_call(this: *mut c_void, out: u64, in_out: u64, objects: u64, handed: u64, returned: u64, _: u64, _: u64, _: u64, _: u64, _: u64, _: u64) -> Hresult {
        unsafe {
            (&*(this as *const Fake)).called.fetch_add(1, Ordering::Relaxed);
            (out as *mut u32).write_unaligned(0x0D0C_0B0A);
            let room = in_out as *mut u8;
            let sum = (0..3).map(|i| *room.add(i)).fold(0u8, u8::wrapping_add);
            *room = sum;
            (objects as *mut u64).write_unaligned(handed);
        }
        returned as Hresult
    }

    static FAKE_TABLE: [Method; 4] = [method!(fake_query), method!(fake_add_ref), method!(fake_release), method!(fake_call)];

    pub fn fake() -> Fake {
        Fake { object: Object { table: FAKE_TABLE.as_ptr() }, references: AtomicU32::new(1), called: AtomicU64::new(0) }
    }

    impl Fake {
        pub fn address(&self) -> u64 {
            self as *const Fake as u64
        }
    }

    /// A call's body as Passenger's RelayConnection.Call writes it, after its request id and ask.
    fn asked(object: u64, slot: u32, arguments: &[(u8, u64, &[u8])]) -> Vec<u8> {
        let mut body = Vec::new();
        body.extend_from_slice(&object.to_le_bytes());
        body.extend_from_slice(&slot.to_le_bytes());
        body.push(arguments.len() as u8);
        for (kind, value, bytes) in arguments {
            body.push(*kind);
            if *kind == kind::NUMBER {
                body.extend_from_slice(&value.to_le_bytes());
                continue;
            }
            body.extend_from_slice(&(*value as u32).to_le_bytes());
            body.extend_from_slice(bytes);
        }
        body
    }

    fn le32(bytes: &[u8], at: usize) -> u32 {
        u32::from_le_bytes(bytes[at..at + 4].try_into().unwrap())
    }

    fn le64(bytes: &[u8], at: usize) -> u64 {
        u64::from_le_bytes(bytes[at..at + 8].try_into().unwrap())
    }

    #[test]
    fn a_call_is_made_with_its_rooms_and_answers_what_the_callee_wrote() {
        let object = fake();
        let handed = fake();
        let body = asked(object.address(), 3, &[(kind::OUT, 4, &[]), (kind::IN_OUT, 3, &[1, 2, 3]), (kind::OBJECTS, 1, &[]), (kind::NUMBER, handed.address(), &[]), (kind::NUMBER, 7, &[])]);
        let call = Call::read(&body).unwrap_or_else(|why| panic!("refused {why:#x}"));
        let made = unsafe { call.make() };
        let answer = call.answer(42, made);
        assert_eq!(object.called.load(Ordering::Relaxed), 1, "the callee was not called once");
        assert_eq!(le32(&answer, 0) as usize, answer.len() - 4, "the frame's length is not the rest of the frame");
        assert_eq!((le32(&answer, 4), le32(&answer, 8)), (42, 7), "the answer is not to its request, with the callee's HRESULT");
        assert_eq!((le32(&answer, 12), &answer[16..20]), (4, &[0x0A, 0x0B, 0x0C, 0x0D][..]), "the out room is not what the callee wrote");
        assert_eq!((le32(&answer, 20), &answer[24..27]), (3, &[6, 2, 3][..]), "the in-out room is not what the callee made of it");
        assert_eq!((le32(&answer, 27), le64(&answer, 31), le64(&answer, 39)), (1, handed.address(), handed.address()), "the object handed back is not with its identity");
        assert_eq!(answer.len(), 47, "the answer carries more than its rooms");
        assert_eq!(handed.references.load(Ordering::Relaxed), 1, "reading an identity kept a reference");
    }

    #[test]
    fn a_call_running_past_its_frame_or_naming_no_object_is_refused_unmade() {
        let object = fake();
        let address = object.address();
        let cases: [(&str, Vec<u8>, Hresult); 7] = [
            ("shorter than its object, slot and count", asked(address, 3, &[])[..12].to_vec(), E_INVALIDARG),
            ("no object", asked(0, 3, &[]), E_POINTER),
            ("more than 11 arguments", { let mut body = asked(address, 3, &[]); body[12] = 12; body }, E_INVALIDARG),
            ("fewer arguments than it counts", { let mut body = asked(address, 3, &[(kind::NUMBER, 1, &[])]); body[12] = 2; body }, E_INVALIDARG),
            ("a number cut short", asked(address, 3, &[(kind::NUMBER, 1, &[])])[..20].to_vec(), E_INVALIDARG),
            ("an unknown kind", asked(address, 3, &[(5, 1, &[])]), E_INVALIDARG),
            ("bytes in shorter than they say", asked(address, 3, &[(kind::IN, 4, &[1, 2, 3])]), E_INVALIDARG),
        ];
        for (case, body, expected) in cases {
            assert_eq!(Call::read(&body).err(), Some(expected), "{case} was not refused as it should be");
        }
        assert_eq!(object.called.load(Ordering::Relaxed), 0, "a refused call was made");
    }

    #[test]
    fn a_call_whose_answer_would_be_longer_than_a_frame_is_refused() {
        let object = fake();
        let room = LONGEST_FRAME / 2;
        assert!(Call::read(&asked(object.address(), 3, &[(kind::OUT, room as u64, &[])])).is_ok(), "half a frame of room was refused");
        let twice = asked(object.address(), 3, &[(kind::OUT, room as u64, &[]), (kind::OUT, room as u64, &[])]);
        assert_eq!(Call::read(&twice).err(), Some(E_INVALIDARG), "two halves of a frame of room were taken");
        let objects = asked(object.address(), 3, &[(kind::OBJECTS, (LONGEST_FRAME / 16) as u64, &[])]);
        assert_eq!(Call::read(&objects).err(), Some(E_INVALIDARG), "room for a frame's worth of objects was taken");
    }

    #[test]
    fn a_refusal_is_its_hresult_alone() {
        assert_eq!(alone(9, E_POINTER), [8, 0, 0, 0, 9, 0, 0, 0, 0x03, 0x40, 0x00, 0x80]);
    }

    #[test]
    fn the_hello_names_the_process_its_cordebug_and_the_callbacks() {
        let hello = hello(0x0102_0304, 0x1111, 0x2222);
        assert_eq!(hello.len(), 4 + 4 + 21);
        assert_eq!((le32(&hello, 0), le32(&hello, 4), hello[8], le32(&hello, 9), le64(&hello, 13), le64(&hello, 21)), (25, 0, 0x80, 0x0102_0304, 0x1111, 0x2222));
    }

    #[test]
    fn a_callback_carries_its_objects_numbers_strings_and_bytes() {
        let thread = fake();
        let name: Vec<u16> = "Ab".encode_utf16().chain([0]).collect();
        let data = [9u8, 8, 7];
        let said = callback(4, 2, b"osbi", &[thread.address(), name.as_ptr() as u64, data.as_ptr() as u64, 3, 0, 0, 0]);
        let mut expected = vec![0x81, 4, 2, 4];
        expected.extend_from_slice(&thread.address().to_le_bytes());
        expected.extend_from_slice(&thread.address().to_le_bytes());
        expected.extend_from_slice(&[4, 0, 0, 0, b'A', 0, b'b', 0]);
        expected.extend_from_slice(&[3, 0, 0, 0, 9, 8, 7]);
        expected.extend_from_slice(&3u64.to_le_bytes());
        assert_eq!(&said[8..], &expected[..], "the callback's body is not as Passenger reads it");
        assert_eq!((le32(&said, 0) as usize, le32(&said, 4)), (said.len() - 4, 0), "the callback's frame is not unasked");
        assert_eq!(thread.references.load(Ordering::Relaxed), 2, "Passenger was not given a reference to the callback's object");
    }

    #[test]
    fn a_null_object_or_string_is_sent_as_none() {
        let said = callback(1, 6, b"os", &[0, 0, 0, 0, 0, 0, 0]);
        assert_eq!(&said[8..], &[0x81, 1, 6, 2, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0][..]);
    }

    #[test]
    fn only_the_whole_token_is_taken() {
        let given = |ask: u8, token: &[u8]| -> Vec<u8> { [&[1, 0, 0, 0, ask][..], token].concat() };
        assert_eq!(token_frame_length(b"secret"), 11);
        assert!(gives_token(&given(4, b"secret"), b"secret"), "the token was turned away");
        assert!(!gives_token(&given(4, b"secreT"), b"secret"), "a token differing in its last byte was taken");
        assert!(!gives_token(&given(1, b"secret"), b"secret"), "a token not asked as one was taken");
        assert!(!gives_token(&given(4, b"secre"), b"secret"), "a token cut short was taken");
        assert!(!gives_token(&given(4, b"secrets"), b"secret"), "a longer token was taken");
    }

    #[test]
    fn a_release_lets_go_of_no_more_than_its_frame_carries() {
        let mut body = 3u32.to_le_bytes().to_vec();
        body.extend_from_slice(&0x10u64.to_le_bytes());
        body.extend_from_slice(&0x20u64.to_le_bytes());
        assert_eq!(released(&body).collect::<Vec<u64>>(), [0x10, 0x20], "a release counting more than it carries");
        body[0] = 1;
        assert_eq!(released(&body).collect::<Vec<u64>>(), [0x10], "a release counting fewer than it carries");
        assert_eq!(released(&[2, 0]).count(), 0, "a release cut short of its count");
    }
}
