//! The relay's one connection to Passenger: listened for as the app starts, taken from the first client that gives the
//! session's token, then served on a thread of its own, each frame Passenger sends answered in turn, while callbacks are
//! sent from the runtime's threads beside it.

use crate::com::{self, S_OK};
use crate::system::{self, Held, Lock, Polled, Signal, log};
use crate::wire::{self, Call, LONGEST_FRAME, ask};
use alloc::vec;
use alloc::vec::Vec;
use core::ffi::{CStr, c_int, c_void};
use core::sync::atomic::{AtomicBool, AtomicI32, Ordering};

static CONNECTION: AtomicI32 = AtomicI32::new(-1);
static WRITING: Lock = Lock::new();
static STATE: Lock = Lock::new();
static WOKEN: Signal = Signal::new();
static GO: AtomicBool = AtomicBool::new(false);
static LOCAL: AtomicBool = AtomicBool::new(false);

/// Makes the locks ready, once, before any thread takes them.
pub fn ready(local: bool) {
    WRITING.ready();
    STATE.ready();
    WOKEN.ready();
    LOCAL.store(local, Ordering::Relaxed);
}

/// Whether the relay debugs its own app, Passenger nowhere.
pub fn local() -> bool {
    LOCAL.load(Ordering::Relaxed)
}

pub fn open() -> bool {
    CONNECTION.load(Ordering::Relaxed) >= 0
}

/// Sends a whole frame, nothing of another written between its bytes; nothing once the connection ended.
pub fn send(frame: &[u8]) {
    let _held = WRITING.hold();
    let connection = CONNECTION.load(Ordering::Relaxed);
    if connection >= 0 {
        system::write_all(connection, frame);
    }
}

fn go() {
    let _held = STATE.hold();
    GO.store(true, Ordering::Relaxed);
    WOKEN.wake_all();
}

/// Holds the calling thread (the runtime's, starting) until Passenger said go or its connection ended.
pub fn wait_to_go() {
    let held: Held<'_> = STATE.hold();
    while !GO.load(Ordering::Relaxed) {
        WOKEN.wait(&held);
    }
}

/// Starts serving Passenger's frames on a thread of their own.
pub fn serve() {
    system::spawn(serving);
}

extern "C" fn serving(_unused: *mut c_void) -> *mut c_void {
    let connection = CONNECTION.load(Ordering::Relaxed);
    loop {
        let mut length = [0u8; 4];
        if !system::read_all(connection, &mut length) {
            break;
        }
        let length = u32::from_le_bytes(length);
        if !(5..=LONGEST_FRAME).contains(&length) {
            break;
        }
        let mut body = vec![0u8; length as usize];
        if !system::read_all(connection, &mut body) {
            break;
        }
        let id = u32::from_le_bytes([body[0], body[1], body[2], body[3]]);
        match body[4] {
            ask::CALL => match Call::read(&body[5..]) {
                Ok(call) => {
                    let made = unsafe { call.make() };
                    send(&call.answer(id, made));
                }
                Err(why) => send(&wire::alone(id, why)),
            },
            ask::GO => {
                send(&wire::alone(id, S_OK));
                go();
            }
            // Objects Passenger let go of, each one reference, answered with nothing.
            ask::RELEASE => {
                for each in wire::released(&body[5..]).filter(|each| *each != 0) {
                    unsafe { com::release(each as *mut c_void) };
                }
            }
            _ => {}
        }
    }
    log!("Passenger's connection ended");
    {
        let _held = WRITING.hold();
        unsafe { system::close(connection) };
        CONNECTION.store(-1, Ordering::Relaxed);
    }
    go();
    core::ptr::null_mut()
}

/// Whether a client's first frame, read within a few seconds, gives `token`.
fn gives_token(client: c_int, token: &[u8]) -> bool {
    let mut polled = Polled { descriptor: client, events: system::POLL_IN, returned: 0 };
    let mut length = [0u8; 4];
    if unsafe { system::poll(&mut polled, 1, 5000) } <= 0 || !system::read_all(client, &mut length) {
        return false;
    }
    if u32::from_le_bytes(length) != wire::token_frame_length(token) {
        return false;
    }
    let mut body = vec![0u8; wire::token_frame_length(token) as usize];
    system::read_all(client, &mut body) && wire::gives_token(&body, token)
}

/// Waits up to `wait_ms` for Passenger, taking the first client that gives PASSENGER_DEBUG_TOKEN, where the environment
/// names one: any other is closed unheard. Whether Passenger came.
pub fn wait_for_passenger(wait_ms: c_int) -> bool {
    let (listener, said) = listen();
    let said = core::str::from_utf8(&said).unwrap_or("?");
    if listener < 0 {
        log!("listen on {} failed", said);
        return false;
    }
    let token = system::variable(c"PASSENGER_DEBUG_TOKEN").map(CStr::to_bytes).filter(|token| !token.is_empty());
    log!("waiting {} ms for Passenger on {}", wait_ms, said);
    let end = system::now_ms() + wait_ms as i64;
    loop {
        let left = end - system::now_ms();
        let mut polled = Polled { descriptor: listener, events: system::POLL_IN, returned: 0 };
        if left <= 0 || unsafe { system::poll(&mut polled, 1, left as c_int) } <= 0 {
            log!("Passenger did not come");
            unsafe { system::close(listener) };
            return false;
        }
        let client = unsafe { system::accept(listener, core::ptr::null_mut(), core::ptr::null_mut()) };
        if client < 0 {
            continue;
        }
        if let Some(token) = token
            && !gives_token(client, token)
        {
            log!("a client without the session's token was turned away");
            unsafe { system::close(client) };
            continue;
        }
        CONNECTION.store(client, Ordering::Relaxed);
        unsafe { system::close(listener) };
        return true;
    }
}

const AF_UNIX: c_int = 1;
#[cfg(any(test, target_vendor = "apple"))]
const AF_INET: c_int = 2;
const SOCK_STREAM: c_int = 1;

/// Listens on a socket bound to `address`, `length` of its bytes; -1 where it cannot.
fn listen_at<T>(domain: c_int, address: &T, length: u32) -> c_int {
    unsafe {
        let listener = system::socket(domain, SOCK_STREAM, 0);
        if listener < 0 {
            return -1;
        }
        if system::bind(listener, address as *const T as *const c_void, length) < 0 || system::listen(listener, 1) < 0 {
            system::close(listener);
            return -1;
        }
        listener
    }
}

/// A Unix socket's address on Apple's systems: its length, its family, its path.
#[cfg(any(test, target_vendor = "apple"))]
#[repr(C)]
struct PathAddress {
    length: u8,
    family: u8,
    path: [u8; 104],
}

/// The address of a Unix socket at `path`; None where the path is too long for one.
#[cfg(any(test, target_vendor = "apple"))]
fn path_address(path: &[u8]) -> Option<PathAddress> {
    let mut address = PathAddress { length: core::mem::size_of::<PathAddress>() as u8, family: AF_UNIX as u8, path: [0; 104] };
    address.path.get_mut(..path.len()).filter(|_| path.len() < 104)?.copy_from_slice(path);
    Some(address)
}

/// An IPv4 address on Apple's systems: its length, its family, its port and address in network order.
#[cfg(any(test, target_vendor = "apple"))]
#[repr(C)]
struct LoopbackAddress {
    length: u8,
    family: u8,
    port: u16,
    address: u32,
    zero: [u8; 8],
}

/// 127.0.0.1 at the port, its bytes swapped as the network orders them.
#[cfg(any(test, target_vendor = "apple"))]
fn loopback_address(port: c_int) -> LoopbackAddress {
    LoopbackAddress {
        length: core::mem::size_of::<LoopbackAddress>() as u8,
        family: AF_INET as u8,
        port: ((port >> 8) | ((port & 0xff) << 8)) as u16,
        address: u32::from_ne_bytes([127, 0, 0, 1]),
        zero: [0; 8],
    }
}

/// The socket PASSENGER_DEBUG_SOCKET names where it is a path (a Mac Catalyst app's, its sandbox taking a listener only
/// in its own container; whatever a dead start left at it taken away first), else TCP on the loopback at
/// PASSENGER_DEBUG_PORT: a simulator shares the Mac's network and usbmux reaches a device's ports. With what it is, said.
#[cfg(target_vendor = "apple")]
fn listen() -> (c_int, Vec<u8>) {
    if let Some(path) = system::variable(c"PASSENGER_DEBUG_SOCKET").filter(|path| path.to_bytes().first() == Some(&b'/')) {
        let said = path.to_bytes().to_vec();
        let Some(address) = path_address(path.to_bytes()) else { return (-1, said) };
        unsafe { system::unlink(path.as_ptr()) };
        return (listen_at(AF_UNIX, &address, core::mem::size_of::<PathAddress>() as u32), said);
    }
    let port = system::variable(c"PASSENGER_DEBUG_PORT").map_or(5599, system::number);
    let address = loopback_address(port);
    let mut said = system::Words(Vec::new());
    let _ = core::fmt::write(&mut said, format_args!("127.0.0.1:{port}"));
    (listen_at(AF_INET, &address, core::mem::size_of::<LoopbackAddress>() as u32), said.0)
}

/// An abstract Unix socket's address on Android: its family, then a 0 and its name, no file.
#[cfg(any(test, target_os = "android"))]
#[repr(C)]
struct AbstractAddress {
    family: u16,
    path: [u8; 108],
}

/// The abstract address named `name`, at most 100 bytes of it, with the length it binds by.
#[cfg(any(test, target_os = "android"))]
fn abstract_address(name: &[u8]) -> (AbstractAddress, u32) {
    let name = &name[..name.len().min(100)];
    let mut address = AbstractAddress { family: AF_UNIX as u16, path: [0; 108] };
    address.path[1..1 + name.len()].copy_from_slice(name);
    (address, (2 + 1 + name.len()) as u32)
}

/// Android's: an abstract socket PASSENGER_DEBUG_SOCKET names, which adb forward tcp:N localabstract:NAME reaches.
#[cfg(target_os = "android")]
fn listen() -> (c_int, Vec<u8>) {
    let name = system::variable(c"PASSENGER_DEBUG_SOCKET").map(CStr::to_bytes).filter(|name| !name.is_empty()).unwrap_or(b"passenger-debug");
    let (address, length) = abstract_address(name);
    (listen_at(AF_UNIX, &address, length), [b"@", name].concat())
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn a_catalyst_apps_socket_takes_a_path_shorter_than_its_room() {
        let address = path_address(b"/tmp/passenger/debug").expect("a short path was refused");
        assert_eq!((address.length, address.family), (106, 1));
        assert_eq!(&address.path[..21], b"/tmp/passenger/debug\0");
        assert!(path_address(&[b'a'; 103]).is_some(), "a path of 103 bytes was refused");
        assert!(path_address(&[b'a'; 104]).is_none(), "a path with no room for its end was taken");
    }

    #[test]
    fn a_simulators_socket_is_the_loopbacks_at_its_port_in_network_order() {
        let address = loopback_address(51141);
        let bytes: [u8; 16] = unsafe { core::mem::transmute(address) };
        assert_eq!(bytes, [16, 2, 0xC7, 0xC5, 127, 0, 0, 1, 0, 0, 0, 0, 0, 0, 0, 0]);
    }

    #[test]
    fn an_android_apps_socket_is_abstract_and_its_name_at_most_100_bytes() {
        let (address, length) = abstract_address(b"passenger-debug-7");
        assert_eq!((address.family, length), (1, 20));
        assert_eq!(&address.path[..19], b"\0passenger-debug-7\0");
        let (_, length) = abstract_address(&[b'n'; 120]);
        assert_eq!(length, 103, "a long name was not cut at 100 bytes");
    }
}
