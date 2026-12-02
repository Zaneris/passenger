//! On Windows the recorder's factory is exported as DllGetClassObject, the name the runtime asks for, marked private as
//! the linker asks of that name, which no import library is to carry.

fn main() {
    if std::env::var("CARGO_CFG_TARGET_OS").as_deref() == Ok("windows") {
        println!("cargo:rustc-cdylib-link-arg=/EXPORT:DllGetClassObject=passenger_recorder_class_object,PRIVATE");
    }
}
