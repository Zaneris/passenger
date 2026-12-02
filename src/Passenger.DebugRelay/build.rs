//! How the relay links where the target's own defaults are not enough. Android's, with no NDK: the C start and end of a
//! shared library and the C library's stubs from the CoreCLR runtime pack's folder ANDROID_RUNTIME_NATIVE names
//! (Passenger.DebugRelay.proj gives it, with the workload's linker), and what Android's loader asks of a library: its
//! name, 16 KB pages, GNU's hash, a build id and nothing left undefined. Apple's: the name the app carries it by.

fn main() {
    println!("cargo:rerun-if-env-changed=ANDROID_RUNTIME_NATIVE");
    match std::env::var("CARGO_CFG_TARGET_OS").as_deref() {
        Ok("android") => {
            let Ok(native) = std::env::var("ANDROID_RUNTIME_NATIVE") else {
                panic!("ANDROID_RUNTIME_NATIVE names no folder of the CoreCLR runtime pack's crtbegin_so.o and C library stubs");
            };
            println!("cargo:rustc-link-search=native={native}");
            println!("cargo:rustc-link-arg={native}/crtbegin_so.o");
            println!("cargo:rustc-link-arg={native}/crtend_so.o");
            for flag in ["-soname=libpassenger-debug.so", "-zmax-page-size=16384", "--hash-style=gnu", "--build-id", "--no-undefined"] {
                println!("cargo:rustc-link-arg={flag}");
            }
        }
        Ok("ios") => println!("cargo:rustc-link-arg=-Wl,-install_name,@rpath/libpassenger-debug.dylib"),
        _ => {}
    }
}
