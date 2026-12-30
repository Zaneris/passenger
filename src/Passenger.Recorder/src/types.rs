//! The types of a method's signature, its locals' and a field's, read as ECMA-335 II.23.2 writes them. A read is of the whole
//! signature or none: anything in one that isn't known here is None, so that the method it is of is left as it is, as a place read
//! wrong would have an object's address taken for a number, or a number for an address.

use crate::il::Gives;

/// How deep one type's may lie in another's, past any a compiler writes: the reading recurses.
const DEEPEST: usize = 64;

/// A compressed number, and its bytes.
pub fn number(bytes: &[u8]) -> Option<(u32, usize)> {
    match *bytes {
        [a, ..] if a & 0x80 == 0 => Some((a as u32, 1)),
        [a, b, ..] if a & 0xC0 == 0x80 => Some(((a as u32 & 0x3F) << 8 | b as u32, 2)),
        [a, b, c, d, ..] if a & 0xE0 == 0xC0 => Some(((a as u32 & 0x1F) << 24 | (b as u32) << 16 | (c as u32) << 8 | d as u32, 4)),
        _ => None,
    }
}

/// A type as its bytes begin with it: how many they are, what a value of it is, and the coded token of the class or struct it names, a
/// generic one's own.
#[derive(Clone, Copy, PartialEq, Eq, Debug)]
pub struct Type {
    pub size: usize,
    pub gives: Gives,
    pub named: Option<u32>,
    /// The parameter of the type's (false) or the method's it is, and its number.
    parameter: Option<(bool, u32)>,
}

pub fn type_of(bytes: &[u8]) -> Option<Type> {
    within(bytes, DEEPEST)
}

fn within(bytes: &[u8], deeper: usize) -> Option<Type> {
    let deeper = deeper.checked_sub(1)?;
    let plain = |size, gives| Some(Type { size, gives, named: None, parameter: None });
    match *bytes.first()? {
        0x01 => plain(1, Gives::Nothing),
        0x02..=0x0B | 0x18 | 0x19 => plain(1, Gives::Whole),
        0x0C | 0x0D => plain(1, Gives::Struct),
        0x0E | 0x1C => plain(1, Gives::Reference),
        // A pointer, a reference to a variable, and a typed one (TypedReference).
        0x0F => plain(1 + within(bytes.get(1..)?, deeper)?.size, Gives::Other),
        0x10 => {
            let of = within(bytes.get(1..)?, deeper)?;
            Some(Type { size: 1 + of.size, gives: referring(of.gives), named: None, parameter: of.parameter })
        }
        0x16 => plain(1, Gives::Other),
        kind @ (0x11 | 0x12) => {
            let (token, size) = number(bytes.get(1..)?)?;
            Some(Type { size: 1 + size, gives: if kind == 0x11 { Gives::Struct } else { Gives::Reference }, named: Some(token), parameter: None })
        }
        kind @ (0x13 | 0x1E) => {
            let (which, size) = number(bytes.get(1..)?)?;
            Some(Type { size: 1 + size, gives: Gives::Other, named: None, parameter: Some((kind == 0x1E, which)) })
        }
        0x14 => {
            // An array of more dimensions: its element, how many, then as many of their lengths and lowest places as it says.
            let mut at = 1 + within(bytes.get(1..)?, deeper)?.size;
            at += number(bytes.get(at..)?)?.1;
            for _ in 0..2 {
                let (count, size) = number(bytes.get(at..)?)?;
                at += size;
                for _ in 0..count {
                    at += number(bytes.get(at..)?)?.1;
                }
            }
            plain(at, Gives::Reference)
        }
        0x15 => {
            let kind = *bytes.get(1)?;
            let (token, size) = number(bytes.get(2..)?)?;
            let mut at = 2 + size;
            let (count, size) = number(bytes.get(at..)?)?;
            at += size;
            for _ in 0..count {
                at += within(bytes.get(at..)?, deeper)?.size;
            }
            let gives = match kind {
                0x11 => Gives::Struct,
                0x12 => Gives::Reference,
                _ => return None,
            };
            Some(Type { size: at, gives, named: Some(token), parameter: None })
        }
        0x1B => {
            // A pointer to a method: the method's whole signature.
            let (size, of) = shape_of(bytes.get(1..)?, deeper)?;
            let mut at = 1 + size;
            for _ in 0..of.parameters {
                at += within(bytes.get(at..)?, deeper)?.size;
            }
            plain(at, Gives::Other)
        }
        0x1D => plain(1 + within(bytes.get(1..)?, deeper)?.size, Gives::Reference),
        0x1F | 0x20 => {
            let size = 1 + number(bytes.get(1..)?)?.1;
            let of = within(bytes.get(size..)?, deeper)?;
            Some(Type { size: size + of.size, ..of })
        }
        // A local held in its place for a pointer.
        0x45 => {
            let of = within(bytes.get(1..)?, deeper)?;
            Some(Type { size: 1 + of.size, ..of })
        }
        _ => None,
    }
}

/// What a reference to a variable of the kind is.
fn referring(to: Gives) -> Gives {
    if matches!(to, Gives::Whole | Gives::Reference) { Gives::Near } else { Gives::Far }
}

/// What a method takes and returns.
#[derive(Clone, Copy, PartialEq, Eq, Debug)]
pub struct Shape {
    pub this: bool,
    pub generic: bool,
    pub parameters: u32,
    pub returned: Type,
    /// Where its parameters begin.
    pub first: usize,
}

/// A method's signature, but for one of a varying number of arguments, or whose this is among those it writes.
pub fn shape(signature: &[u8]) -> Option<Shape> {
    let (_, shape) = shape_of(signature, DEEPEST)?;
    parameters(signature, &shape).all(|each| each.is_some()).then_some(shape)
}

fn shape_of(signature: &[u8], deeper: usize) -> Option<(usize, Shape)> {
    let kind = *signature.first()?;
    // The default call, or in a pointer an unmanaged one: neither a varying number of arguments nor a property's, a field's or locals'.
    if kind & 0x40 != 0 || !matches!(kind & 0x0F, 0..=4 | 9) {
        return None;
    }
    let mut at = 1;
    if kind & 0x10 != 0 {
        at += number(signature.get(at..)?)?.1;
    }
    let (count, size) = number(signature.get(at..)?)?;
    at += size;
    let returned = within(signature.get(at..)?, deeper)?;
    at += returned.size;
    Some((at, Shape { this: kind & 0x20 != 0, generic: kind & 0x10 != 0, parameters: count, returned, first: at }))
}

/// Each of a method's parameters, None and no more from one not understood.
pub fn parameters<'a>(signature: &'a [u8], shape: &Shape) -> impl Iterator<Item = Option<Type>> + 'a {
    list(signature, shape.first, shape.parameters)
}

/// `count` types from `at` on.
fn list(bytes: &[u8], at: usize, count: u32) -> impl Iterator<Item = Option<Type>> + '_ {
    let (mut at, mut left) = (at, count);
    core::iter::from_fn(move || {
        left = left.checked_sub(1)?;
        let read = bytes.get(at..).and_then(type_of).filter(|read| read.gives != Gives::Nothing);
        match read {
            Some(read) => at += read.size,
            None => left = 0,
        }
        Some(read)
    })
}

/// A method's locals.
pub fn locals(signature: &[u8]) -> Option<Vec<Type>> {
    if *signature.first()? != 0x07 {
        return None;
    }
    let (count, size) = number(signature.get(1..)?)?;
    list(signature, 1 + size, count).collect()
}

/// A field's type.
pub fn field(signature: &[u8]) -> Option<Type> {
    (*signature.first()? == 0x06).then(|| type_of(signature.get(1..)?)).flatten().filter(|read| read.gives != Gives::Nothing)
}

/// A generic type's or method's arguments, from where their count stands.
pub fn arguments(bytes: &[u8]) -> Option<Vec<Type>> {
    let (count, size) = number(bytes)?;
    list(bytes, size, count).collect()
}

impl Type {
    /// What a value of the type is where its type's or its method's parameters are given those; None where one isn't among them.
    pub fn given(&self, class: Option<&[Type]>, method: Option<&[Type]>) -> Option<Gives> {
        let Some((of_method, which)) = self.parameter else { return Some(self.gives) };
        // A parameter given another of the code around it isn't known.
        let given = match if of_method { method } else { class } {
            Some(given) => given.get(which as usize)?.gives,
            None => Gives::Other,
        };
        Some(if matches!(self.gives, Gives::Near | Gives::Far) { referring(given) } else { given })
    }
}

/// What a method's signature returns and takes, what locals' hold, or a field's holds.
fn kinds(signature: &[u8]) -> Option<Vec<Gives>> {
    let types = match *signature.first()? {
        0x06 => vec![field(signature)?],
        0x07 => locals(signature)?,
        _ => {
            let shape = shape(signature)?;
            core::iter::once(Some(shape.returned)).chain(parameters(signature, &shape)).collect::<Option<_>>()?
        }
    };
    Some(types.iter().map(|each| each.gives).collect())
}

/// Reads a signature as methods are read before their code is moved, for a test that holds the reading of whole assemblies to another
/// reader's: each type's kind, by its place in `Gives`, into `into`, and how many there are; -1 for one not understood.
///
/// # Safety
/// `signature` is `length` bytes and `into` room for `most`.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn passenger_recorder_kinds(signature: *const u8, length: usize, into: *mut u8, most: usize) -> i32 {
    match kinds(unsafe { core::slice::from_raw_parts(signature, length) }) {
        Some(all) if all.len() <= most => {
            all.iter().enumerate().for_each(|(at, &gives)| unsafe { *into.add(at) = gives as u8 });
            all.len() as i32
        }
        _ => -1,
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    const NUMBER: u8 = 0x08;
    const TEXT: u8 = 0x0E;

    /// Each shape a type is written in, and what it is: what follows it is read from the right place only where its size is.
    #[test]
    fn each_shape_of_a_type_takes_its_own_bytes() {
        let shapes: &[(&[u8], Gives)] = &[
            (&[0x02], Gives::Whole), (&[0x0B], Gives::Whole), (&[0x18], Gives::Whole), (&[0x0C], Gives::Struct), (&[0x0D], Gives::Struct), (&[TEXT], Gives::Reference),
            (&[0x1C], Gives::Reference), (&[0x16], Gives::Other), (&[0x0F, 0x01], Gives::Other), (&[0x0F, 0x0F, NUMBER], Gives::Other), (&[0x10, TEXT], Gives::Near), (&[0x10, 0x0D], Gives::Far), (&[0x10, 0x13, 0x00], Gives::Far),
            (&[0x11, 0x81, 0x02], Gives::Struct), (&[0x12, 0xC0, 0x01, 0x02, 0x03], Gives::Reference), (&[0x13, 0x00], Gives::Other), (&[0x1E, 0x01], Gives::Other),
            (&[0x1D, 0x1D, TEXT], Gives::Reference), (&[0x45, 0x10, 0x05], Gives::Near), (&[0x45, TEXT], Gives::Reference), (&[0x1F, 0x05, 0x10, NUMBER], Gives::Near),
            // string[,] as C# writes it, and int[1..5, 3..] as others may.
            (&[0x14, TEXT, 2, 0, 2, 0, 0], Gives::Reference), (&[0x14, NUMBER, 2, 1, 5, 2, 2, 6], Gives::Reference), (&[0x14, 0x14, NUMBER, 2, 0, 0, 3, 0, 0], Gives::Reference),
            // Dictionary<int, string[,]> and a struct of a type parameter.
            (&[0x15, 0x12, 0x81, 0x05, 2, NUMBER, 0x14, TEXT, 2, 0, 0], Gives::Reference), (&[0x15, 0x11, 0x09, 1, 0x13, 0], Gives::Struct),
            // delegate*<int, string, void>, an unmanaged one with a modifier on what it returns, and one that takes another.
            (&[0x1B, 0x00, 2, 0x01, NUMBER, TEXT], Gives::Other), (&[0x1B, 0x09, 1, 0x20, 0x05, 0x01, 0x0F, 0x01], Gives::Other),
            (&[0x1B, 0x00, 1, NUMBER, 0x1B, 0x00, 1, 0x01, TEXT], Gives::Other),
        ];
        for &(bytes, gives) in shapes {
            let read = type_of(bytes).unwrap_or_else(|| panic!("{bytes:02x?} isn't understood"));
            assert_eq!((read.size, read.gives), (bytes.len(), gives), "{bytes:02x?} is read as another");
            // Among a method's locals, between two others, each has its own kind.
            let all = locals(&[&[0x07, 3, NUMBER][..], bytes, &[TEXT]].concat()).unwrap();
            assert_eq!(all.iter().map(|local| local.gives).collect::<Vec<_>>(), [Gives::Whole, gives, Gives::Reference], "what follows {bytes:02x?} is taken for another");
            for cut in 0..bytes.len() {
                assert!(type_of(&bytes[..cut]).is_none(), "{:02x?}, cut short, is read", &bytes[..cut]);
            }
        }
    }

    /// The runtime's own marks, a kind none has, an array of nothing's end, and a signature of another thing.
    #[test]
    fn what_is_not_known_of_a_signature_leaves_all_of_it_unread() {
        for bytes in [&[0x21u8, 1, 2, 3, 4, 5, 6, 7, 8][..], &[0x22], &[0x41], &[0x17], &[0x1A], &[0x3F], &[0x15, 0x08, 0x01, 0], &[0xE0]] {
            assert!(type_of(bytes).is_none(), "{bytes:02x?} is read");
            assert!(locals(&[&[0x07, 2, NUMBER][..], bytes].concat()).is_none(), "locals with {bytes:02x?} among them are read");
            assert!(shape(&[&[0x00, 1, 0x01][..], bytes].concat()).is_none(), "a method taking {bytes:02x?} is read");
        }
        // A varying number of arguments, a this written among them, a field's, and locals of nothing.
        assert!(shape(&[0x05, 0, 0x01]).is_none() && shape(&[0x60, 1, 0x01, 0x1C]).is_none() && shape(&[0x06, 0x08]).is_none() && locals(&[0x07, 1, 0x01]).is_none());
        // One in another as deep as a file is long.
        assert!(type_of(&[0x1D; 100_000]).is_none());
    }

    #[test]
    fn a_type_parameter_is_what_it_is_given_and_one_given_another_is_not_known() {
        let given = arguments(&[2, 0x14, TEXT, 2, 0, 0, NUMBER]).unwrap();
        let second = type_of(&[0x13, 1]).unwrap();
        assert!(second.given(Some(&given), None) == Some(Gives::Whole) && type_of(&[0x1E, 0]).unwrap().given(None, Some(&given)) == Some(Gives::Reference));
        assert!(second.given(None, Some(&given)) == Some(Gives::Other) && type_of(&[0x13, 2]).unwrap().given(Some(&given), None).is_none());
        assert_eq!(second.given(Some(&arguments(&[2, NUMBER, 0x1E, 0]).unwrap()), None), Some(Gives::Other));
        // A reference to one, as a span's indexer returns.
        let referring = type_of(&[0x10, 0x13, 1]).unwrap();
        assert_eq!([Some(&given[..]), None].map(|of| referring.given(of, None)), [Some(Gives::Near), Some(Gives::Far)]);
    }
}
