//! The godot-game scene's hold on the windowed Passenger it takes, by the process's id (game.py runs it):
//!   site-shots-window id PID        the number of the process's largest window on screen, which screencapture -l takes
//!   site-shots-window front PID     the process brought in front, its window over the others as it is taken
//! Exits 1 while the process shows no window, 2 on a malformed command line. CoreGraphics' window list and the
//! accessibility API are declared here.

use std::ffi::{c_char, c_void};
use std::process::ExitCode;

type CfType = *const c_void;

#[repr(C)]
#[derive(Default)]
struct Rect {
    x: f64,
    y: f64,
    width: f64,
    height: f64,
}

#[link(name = "CoreFoundation", kind = "framework")]
unsafe extern "C" {
    fn CFArrayGetCount(array: CfType) -> isize;
    fn CFArrayGetValueAtIndex(array: CfType, index: isize) -> CfType;
    fn CFDictionaryGetValue(dictionary: CfType, key: CfType) -> CfType;
    fn CFNumberGetValue(number: CfType, kind: isize, value: *mut c_void) -> u8;
    fn CFStringCreateWithCString(allocator: CfType, text: *const c_char, encoding: u32) -> CfType;
    fn CFRelease(object: CfType);
    static kCFBooleanTrue: CfType;
}

#[link(name = "CoreGraphics", kind = "framework")]
unsafe extern "C" {
    fn CGWindowListCopyWindowInfo(options: u32, relative_to: u32) -> CfType;
    fn CGRectMakeWithDictionaryRepresentation(dictionary: CfType, rect: *mut Rect) -> u8;
    static kCGWindowOwnerPID: CfType;
    static kCGWindowLayer: CfType;
    static kCGWindowBounds: CfType;
    static kCGWindowNumber: CfType;
}

#[link(name = "ApplicationServices", kind = "framework")]
unsafe extern "C" {
    fn AXUIElementCreateApplication(process: i32) -> CfType;
    fn AXUIElementSetAttributeValue(element: CfType, attribute: CfType, value: CfType) -> i32;
}

const ON_SCREEN_ONLY: u32 = 1 << 0;
const EXCLUDE_DESKTOP_ELEMENTS: u32 = 1 << 4;
const NUMBER_SINT64: isize = 4;
const UTF8: u32 = 0x0800_0100;

/// A number of a window's description, where it has one.
fn number(window: CfType, key: CfType) -> Option<i64> {
    let value = unsafe { CFDictionaryGetValue(window, key) };
    let mut read = 0i64;
    (!value.is_null() && unsafe { CFNumberGetValue(value, NUMBER_SINT64, &mut read as *mut i64 as *mut c_void) } != 0).then_some(read)
}

fn area(window: CfType) -> f64 {
    let bounds = unsafe { CFDictionaryGetValue(window, kCGWindowBounds) };
    let mut rect = Rect::default();
    if bounds.is_null() || unsafe { CGRectMakeWithDictionaryRepresentation(bounds, &mut rect) } == 0 {
        return 0.0;
    }
    rect.width * rect.height
}

/// The number of the process's largest window on screen in the normal layer, the first of equals.
fn largest_window(process: i32) -> Option<i64> {
    let listed = unsafe { CGWindowListCopyWindowInfo(ON_SCREEN_ONLY | EXCLUDE_DESKTOP_ELEMENTS, 0) };
    if listed.is_null() {
        return None;
    }
    let mut largest: Option<(f64, CfType)> = None;
    for i in 0..unsafe { CFArrayGetCount(listed) } {
        let window = unsafe { CFArrayGetValueAtIndex(listed, i) };
        if number(window, unsafe { kCGWindowOwnerPID }) != Some(process as i64) || number(window, unsafe { kCGWindowLayer }) != Some(0) {
            continue;
        }
        let size = area(window);
        if largest.is_none_or(|(most, _)| size > most) {
            largest = Some((size, window));
        }
    }
    let found = largest.and_then(|(_, window)| number(window, unsafe { kCGWindowNumber }));
    unsafe { CFRelease(listed) };
    found
}

/// Whether the process was brought in front.
fn bring_in_front(process: i32) -> bool {
    unsafe {
        let application = AXUIElementCreateApplication(process);
        let frontmost = CFStringCreateWithCString(std::ptr::null(), c"AXFrontmost".as_ptr(), UTF8);
        let done = !application.is_null() && !frontmost.is_null() && AXUIElementSetAttributeValue(application, frontmost, kCFBooleanTrue) == 0;
        for made in [frontmost, application] {
            if !made.is_null() {
                CFRelease(made);
            }
        }
        done
    }
}

fn main() -> ExitCode {
    let arguments: Vec<String> = std::env::args().collect();
    let Some(process) = arguments.get(2).and_then(|text| text.parse::<i32>().ok()) else {
        eprintln!("usage: site-shots-window id PID | front PID");
        return ExitCode::from(2);
    };
    match arguments[1].as_str() {
        "id" => match largest_window(process) {
            Some(window) => {
                println!("{window}");
                ExitCode::SUCCESS
            }
            None => ExitCode::from(1),
        },
        "front" => ExitCode::from(if bring_in_front(process) { 0 } else { 1 }),
        _ => ExitCode::from(2),
    }
}
