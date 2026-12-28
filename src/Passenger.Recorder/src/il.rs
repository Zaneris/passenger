//! Moves a method's IL so that what its code reads and can't be worked out again (a library call's result, a field that
//! changes, an array's element) is handed to the recorder as it is read: bytes in, bytes out, asking nothing of the runtime.
//!
//! Nothing is added to the module's metadata, whose rows and heaps a Hot Reload update counts on from the file: a read is
//! handed over by a managed calli whose signature is a method's the module has already, one of a this and one value more,
//! the value read its this and the site that value, so it runs where no collection begins. A value no register takes (a struct, a
//! fraction) is handed by its local's address once it is stored, where the next instruction stores it.

/// How a value is handed over.
#[derive(Clone, Copy, PartialEq, Eq, Debug)]
pub enum Kind {
    Whole,
    Reference,
    Address,
}

/// What an instruction leaves on the stack, as its token's signature says.
#[derive(Clone, Copy, PartialEq, Eq, Debug)]
pub enum Gives {
    Nothing,
    Whole,
    Reference,
    Struct,
    Other,
}

/// What the rewriting asks of the module's metadata.
pub trait Tokens {
    /// What a call of `token` returns, `Nothing` where the recorder has it otherwise (a method of the person's own).
    fn call(&self, token: u32) -> Gives;
    /// What the field `token` holds, `Nothing` where its value can't change.
    fn field(&self, token: u32) -> Gives;
    /// What an element of type `token` is.
    fn element(&self, token: u32) -> Gives;
    /// What the method's local `index` holds, its locals' signature `locals`.
    fn local(&self, locals: u32, index: u16) -> Gives;
}

/// Where a handed value goes: a function for each kind, and the byte that is 0 while the method's reads aren't wanted.
#[derive(Clone, Copy)]
pub struct Into {
    pub signature: Signature,
    pub functions: [u64; 3],
    /// What takes a site before its value, where the signature is a this alone.
    pub site: u64,
    pub wanted: u64,
}

/// A method of the module's own whose signature the calls are made by.
#[derive(Clone, Copy, PartialEq, Eq, Debug)]
pub struct Signature {
    pub token: u32,
    /// Whether it takes a value beside its this.
    pub two: bool,
    /// Whether it returns something, which is popped.
    pub returns: bool,
}

/// A read's place: the offset of the instruction that read it, in the method's own IL, and how it is handed over.
#[derive(Clone, Copy, PartialEq, Eq, Debug)]
pub struct Site {
    pub offset: u32,
    pub kind: Kind,
}

/// A method's IL as moved: its whole body, where each of its instructions went, its reads, and how many reads it can't hand over.
pub struct Made {
    pub body: Vec<u8>,
    pub map: Vec<(u32, u32)>,
    pub sites: Vec<Site>,
    pub missed: u32,
}

const LDLOC: [u8; 2] = [0xFE, 0x0C];
const LDLOCA: [u8; 2] = [0xFE, 0x0D];
const SWITCH: u8 = 0x45;

/// The bytes of the operand after a one-byte opcode; None for a switch, whose own say.
fn operand(op: u8) -> usize {
    match op {
        0x0E..=0x13 | 0x1F | 0x2B..=0x37 | 0xDE => 1,
        0x20 | 0x22 | 0x27..=0x29 | 0x38..=0x44 | 0x6F..=0x75 | 0x79 | 0x7B..=0x81 | 0x8C | 0x8D | 0x8F | 0xA3..=0xA5 | 0xC2 | 0xC6 | 0xD0 | 0xDD => 4,
        0x21 | 0x23 => 8,
        _ => 0,
    }
}

/// The bytes of the operand after a two-byte opcode.
fn operand_two(op: u8) -> usize {
    match op {
        0x06 | 0x07 | 0x15 | 0x16 | 0x1C => 4,
        0x09..=0x0E => 2,
        0x12 | 0x19 => 1,
        _ => 0,
    }
}

#[derive(Clone, Copy)]
struct Instruction {
    offset: usize,
    size: usize,
    op: u8,
    two: bool,
}

fn word(code: &[u8], at: usize) -> Option<u32> {
    Some(u32::from_le_bytes(code.get(at..at + 4)?.try_into().ok()?))
}

fn instructions(code: &[u8]) -> Option<Vec<Instruction>> {
    let mut all = Vec::with_capacity(code.len() / 2);
    let mut at = 0;
    while at < code.len() {
        let two = code[at] == 0xFE;
        let op = if two { *code.get(at + 1)? } else { code[at] };
        let size = if two {
            2 + operand_two(op)
        } else if op == SWITCH {
            5 + 4 * word(code, at + 1)? as usize
        } else {
            1 + operand(op)
        };
        if at + size > code.len() {
            return None;
        }
        all.push(Instruction { offset: at, size, op, two });
        at += size;
    }
    Some(all)
}

impl Instruction {
    fn is_branch(&self) -> bool {
        !self.two && matches!(self.op, 0x2B..=0x44 | 0xDD | 0xDE)
    }

    fn targets(&self, code: &[u8]) -> Vec<i64> {
        let next = (self.offset + self.size) as i64;
        if self.two {
            return Vec::new();
        }
        match self.op {
            0x2B..=0x37 | 0xDE => vec![next + code[self.offset + 1] as i8 as i64],
            0x38..=0x44 | 0xDD => vec![next + word(code, self.offset + 1).unwrap_or(0) as i32 as i64],
            SWITCH => (0..(self.size - 5) / 4).map(|k| next + word(code, self.offset + 5 + 4 * k).unwrap_or(0) as i32 as i64).collect(),
            _ => Vec::new(),
        }
    }

    /// The local an instruction stores into, where it does.
    fn stores(&self, code: &[u8]) -> Option<u16> {
        match (self.two, self.op) {
            (false, 0x0A..=0x0D) => Some((self.op - 0x0A) as u16),
            (false, 0x13) => Some(code[self.offset + 1] as u16),
            (true, 0x0E) => Some(u16::from_le_bytes([code[self.offset + 2], code[self.offset + 3]])),
            _ => None,
        }
    }

    /// The local whose address an instruction takes, where it does.
    fn addresses(&self, code: &[u8]) -> Option<u16> {
        match (self.two, self.op) {
            (false, 0x12) => Some(code[self.offset + 1] as u16),
            (true, 0x0D) => Some(u16::from_le_bytes([code[self.offset + 2], code[self.offset + 3]])),
            _ => None,
        }
    }
}

struct Clause {
    flags: u32,
    from: u32,
    length: u32,
    handler: u32,
    handler_length: u32,
    class: u32,
}

fn clauses(body: &[u8], mut at: usize) -> Option<Vec<Clause>> {
    let mut all = Vec::new();
    loop {
        at = at.next_multiple_of(4);
        let kind = *body.get(at)?;
        if kind & 0x3F != 1 {
            return None;
        }
        let fat = kind & 0x40 != 0;
        let length = if fat { word(body, at)? as usize >> 8 } else { *body.get(at + 1)? as usize };
        let each = if fat { 24 } else { 12 };
        for c in 0..length.saturating_sub(4) / each {
            let of = body.get(at + 4 + c * each..at + 4 + (c + 1) * each)?;
            let read = |from: usize, bytes: usize| (0..bytes).fold(0u32, |value, k| value | (of[from + k] as u32) << (8 * k));
            all.push(if fat {
                Clause { flags: read(0, 4), from: read(4, 4), length: read(8, 4), handler: read(12, 4), handler_length: read(16, 4), class: read(20, 4) }
            } else {
                Clause { flags: read(0, 2), from: read(2, 2), length: read(4, 1), handler: read(5, 2), handler_length: read(7, 1), class: read(8, 4) }
            });
        }
        if kind & 0x80 == 0 {
            return Some(all);
        }
        at += length;
    }
}

/// A method's whole body with its reads handed over; None where it has none, or is no IL read here.
pub fn moved(body: &[u8], tokens: &dyn Tokens, into: &Into, first_site: u32) -> Option<Made> {
    let tiny = body.first()? & 3 == 2;
    let (code_at, code_size, flags, stack, locals) = if tiny {
        (1, (body[0] >> 2) as usize, 0x3003u16, 8u16, 0u32)
    } else {
        (12, word(body, 4)? as usize, u16::from_le_bytes([body[0], body[1]]), u16::from_le_bytes([body[2], body[3]]), word(body, 8)?)
    };
    let code = body.get(code_at..code_at + code_size)?;
    let all = instructions(code)?;
    let mut reached = vec![false; code_size + 1];
    for target in all.iter().flat_map(|i| i.targets(code)) {
        *reached.get_mut(usize::try_from(target).ok()?)? = true;
    }
    let handled = if !tiny && flags & 8 != 0 { clauses(body, code_at + code_size)? } else { Vec::new() };

    // What is put in after each instruction: how it is handed over, by which local, and the offset it is a read of.
    let mut after: Vec<Vec<(Kind, Option<u16>, u32)>> = vec![Vec::new(); all.len()];
    let mut missed = 0;
    for (n, i) in all.iter().enumerate() {
        let Some(next) = all.get(n + 1) else { break };
        if n > 0 && all[n - 1].two && all[n - 1].op == 0x14 {
            continue;
        }
        let token = word(code, i.offset + 1);
        let gives = match (i.two, i.op) {
            (false, 0x28 | 0x6F) => tokens.call(token?),
            (false, 0x7B | 0x7E) => tokens.field(token?),
            (false, 0xA3) => tokens.element(token?),
            (false, 0x90..=0x97) => Gives::Whole,
            (false, 0x98 | 0x99) => Gives::Struct,
            (false, 0x9A) => Gives::Reference,
            _ => continue,
        };
        // From the local the next instruction stores it in, where it does: nothing then lies on the stack as it is handed over.
        let stored = next.stores(code).filter(|_| !reached[next.offset] && n + 2 < all.len());
        let put = n + stored.is_some() as usize;
        match gives {
            Gives::Whole => after[put].push((Kind::Whole, stored, i.offset as u32)),
            Gives::Reference => after[put].push((Kind::Reference, stored, i.offset as u32)),
            Gives::Struct => match stored {
                Some(_) => after[put].push((Kind::Address, stored, i.offset as u32)),
                None => missed += 1,
            },
            Gives::Other => missed += 1,
            Gives::Nothing => {}
        }
        // What a library call wrote into the locals it was given by reference.
        if matches!(i.op, 0x28 | 0x6F) && gives != Gives::Nothing {
            for before in all[..n].iter().rev().take(8) {
                if !before.two && matches!(before.op, 0x28 | 0x29 | 0x6F | 0x73) || before.is_branch() || reached[before.offset + before.size] {
                    break;
                }
                if let Some(local) = before.addresses(code) {
                    match tokens.local(locals, local) {
                        Gives::Whole => after[put].push((Kind::Whole, Some(local), i.offset as u32)),
                        Gives::Reference => after[put].push((Kind::Reference, Some(local), i.offset as u32)),
                        Gives::Struct => after[put].push((Kind::Address, Some(local), i.offset as u32)),
                        Gives::Other | Gives::Nothing => missed += 1,
                    }
                }
            }
        }
    }
    let count: usize = after.iter().map(Vec::len).sum();
    if count == 0 {
        return None;
    }

    let mut sites = Vec::with_capacity(count);
    let mut made: Vec<u8> = Vec::with_capacity(code_size + count * 32);
    let mut places = vec![0u32; code_size + 1];
    let mut map = Vec::with_capacity(all.len());
    let mut fixes: Vec<(usize, usize, i64)> = Vec::new();
    for (n, i) in all.iter().enumerate() {
        places[i.offset] = made.len() as u32;
        map.push((i.offset as u32, made.len() as u32));
        let bytes = &code[i.offset..i.offset + i.size];
        if i.is_branch() {
            made.push(match i.op { 0x2B..=0x37 => i.op + 0x0D, 0xDE => 0xDD, op => op });
            fixes.push((made.len(), made.len() + 4, i.targets(code)[0]));
            made.extend_from_slice(&[0; 4]);
        } else if !i.two && i.op == SWITCH {
            made.extend_from_slice(&bytes[..5]);
            let end = made.len() + i.size - 5;
            for target in i.targets(code) {
                fixes.push((made.len(), end, target));
                made.extend_from_slice(&[0; 4]);
            }
        } else {
            made.extend_from_slice(bytes);
        }
        for &(kind, local, offset) in &after[n] {
            let put = made.len();
            // ldc.i8 wanted; conv.i; ldind.u1; brfalse.s past
            made.push(0x21);
            made.extend_from_slice(&into.wanted.to_le_bytes());
            made.extend_from_slice(&[0xD3, 0x47, 0x2C, 0]);
            let skips = made.len();
            let site = first_site + sites.len() as u32;
            let call = |made: &mut Vec<u8>, function: u64| {
                made.push(0x21);
                made.extend_from_slice(&function.to_le_bytes());
                made.extend_from_slice(&[0xD3, 0x29]);
                made.extend_from_slice(&into.signature.token.to_le_bytes());
                if into.signature.returns {
                    made.push(0x26);
                }
            };
            if !into.signature.two {
                made.push(0x20);
                made.extend_from_slice(&site.to_le_bytes());
                made.push(0xD3);
                call(&mut made, into.site);
            }
            match local {
                None => made.push(0x25),
                Some(local) => {
                    made.extend_from_slice(&if kind == Kind::Address { LDLOCA } else { LDLOC });
                    made.extend_from_slice(&local.to_le_bytes());
                }
            }
            match kind {
                Kind::Whole => made.push(0xD3),
                Kind::Address => made.push(0xE0),
                Kind::Reference => {}
            }
            if into.signature.two {
                made.push(0x20);
                made.extend_from_slice(&site.to_le_bytes());
            }
            call(&mut made, into.functions[kind as usize]);
            made[skips - 1] = (made.len() - skips) as u8;
            if into.wanted == 0 {
                made.drain(put..skips);
            }
            // The runtime keeps a place of its own for the instruction after a call, and drops a call's where one of its
            // offset comes just before it, which a call straight after this one would have: what it returned was lost to a step.
            made.extend_from_slice(&[0x16, 0x26]);
            sites.push(Site { offset, kind });
        }
    }
    places[code_size] = made.len() as u32;
    let went = |offset: i64| places.get(offset as usize).copied().unwrap_or(0) as i64;
    for (at, from, target) in fixes {
        made[at..at + 4].copy_from_slice(&((went(target) - from as i64) as i32).to_le_bytes());
    }

    let mut whole = Vec::with_capacity(12 + made.len() + 4 + handled.len() * 24);
    whole.extend_from_slice(&(if handled.is_empty() { flags & !8 } else { flags } | 3).to_le_bytes());
    whole.extend_from_slice(&stack.saturating_add(4).to_le_bytes());
    whole.extend_from_slice(&(made.len() as u32).to_le_bytes());
    whole.extend_from_slice(&locals.to_le_bytes());
    whole.extend_from_slice(&made);
    if !handled.is_empty() {
        whole.resize(whole.len().next_multiple_of(4), 0);
        whole.extend_from_slice(&(((4 + handled.len() * 24) as u32) << 8 | 0x41).to_le_bytes());
        for c in handled {
            let (from, end) = (went(c.from as i64), went((c.from + c.length) as i64));
            let (handler, handler_end) = (went(c.handler as i64), went((c.handler + c.handler_length) as i64));
            let class = if c.flags & 1 != 0 { went(c.class as i64) as u32 } else { c.class };
            for value in [c.flags, from as u32, (end - from) as u32, handler as u32, (handler_end - handler) as u32, class] {
                whole.extend_from_slice(&value.to_le_bytes());
            }
        }
    }
    Some(Made { body: whole, map, sites, missed })
}

#[cfg(test)]
mod tests {
    use super::*;

    struct Given;

    impl Tokens for Given {
        fn call(&self, token: u32) -> Gives {
            match token & 0xFF {
                1 => Gives::Whole,
                2 => Gives::Reference,
                3 => Gives::Struct,
                _ => Gives::Nothing,
            }
        }

        fn field(&self, _token: u32) -> Gives {
            Gives::Whole
        }

        fn element(&self, _token: u32) -> Gives {
            Gives::Struct
        }

        fn local(&self, _locals: u32, index: u16) -> Gives {
            if index == 0 { Gives::Whole } else { Gives::Struct }
        }
    }

    const TWO: Signature = Signature { token: 0x0600_0007, two: true, returns: false };

    fn into(signature: Signature, wanted: u64) -> Into {
        Into { signature, functions: [1, 2, 3], site: 4, wanted }
    }

    fn tiny(code: &[u8]) -> Vec<u8> {
        [&[(code.len() as u8) << 2 | 2], code].concat()
    }

    fn call(token: u8) -> [u8; 5] {
        [0x28, token, 0, 0, 0x0A]
    }

    /// The moved code's instructions, where the map says each of the method's own went, less what was put in.
    fn own(made: &Made) -> Vec<u8> {
        let code = &made.body[12..12 + word(&made.body, 4).unwrap() as usize];
        let all = instructions(code).unwrap();
        made.map.iter().map(|&(_, at)| all.iter().find(|i| i.offset == at as usize).expect("an instruction where the map says").op).collect()
    }

    #[test]
    fn a_read_is_handed_over_after_it_and_the_rest_of_the_code_is_as_it_was() {
        // Stored in a local by a nop's way round, so its value is on the stack as it is handed over; stored at once, it is not.
        let code = [&call(1)[..], &[0x00, 0x0A, 0x2A]].concat();
        let at_once = moved(&tiny(&[&call(1)[..], &[0x0A, 0x2A]].concat()), &Given, &into(TWO, 0), 0).unwrap();
        assert!(at_once.map[1].1 == 5 && at_once.map[2].1 > 6, "a value stored at once is handed over before it is stored");
        for signature in [TWO, Signature { two: false, returns: true, ..TWO }] {
            for wanted in [0, 0x1000] {
                let made = moved(&tiny(&code), &Given, &into(signature, wanted), 9).unwrap();
                assert_eq!(own(&made), [0x28, 0x00, 0x0A, 0x2A], "the method's own instructions went elsewhere");
                assert_eq!(made.sites, [Site { offset: 0, kind: Kind::Whole }]);
                assert_eq!(made.map[1].0, 5);
                assert!(made.map[1].1 > 5 && made.map[2].1 == made.map[1].1 + 1, "the read is not between its instruction and the next");
            }
        }
    }

    #[test]
    fn a_struct_is_handed_over_by_the_local_it_is_stored_in_unless_a_branch_comes_there() {
        let stored = [&call(3)[..], &[0x13, 4, 0x2A]].concat();
        let made = moved(&tiny(&stored), &Given, &into(TWO, 0), 0).unwrap();
        assert_eq!(made.sites, [Site { offset: 0, kind: Kind::Address }]);
        assert!(made.map[1].1 == 5 && made.map[2].1 > 7, "the struct is read before it is stored");
        // br.s over the call to its stloc, which then stores what another way left.
        let reached = [&[0x2B, 5][..], &call(3), &[0x0A, 0x2A]].concat();
        assert!(moved(&tiny(&reached), &Given, &into(TWO, 0), 0).is_none(), "a struct stored on another way is taken for the call's");
    }

    #[test]
    fn branches_and_handlers_go_where_their_instructions_went() {
        // 0 call; 5 stloc.0; 6 leave.s 14 | 8 catch: pop; 9 call; 14 (after) pop... a try of 0..8 with its handler 8..12.
        let code = [&call(1)[..], &[0x0A, 0xDE, 3], &[0x26, 0xDE, 0], &[0x2A]].concat();
        let mut body = [&0x301Bu16.to_le_bytes()[..], &8u16.to_le_bytes(), &(code.len() as u32).to_le_bytes(), &0u32.to_le_bytes(), &code].concat();
        body.resize(body.len().next_multiple_of(4), 0);
        body.extend_from_slice(&[1, 16, 0, 0, 0, 0, 0, 0, 8, 8, 0, 3, 5, 0, 0, 1]);
        let made = moved(&body, &Given, &into(TWO, 0), 0).unwrap();
        let went = |old: u32| made.map.iter().find(|m| m.0 == old).unwrap().1;
        let code = &made.body[12..12 + word(&made.body, 4).unwrap() as usize];
        for i in instructions(code).unwrap().iter().filter(|i| i.is_branch()) {
            assert_eq!(i.targets(code), [went(11) as i64], "a leave goes elsewhere than to what it left for");
        }
        let kept = clauses(&made.body, 12 + code.len()).unwrap();
        assert_eq!((kept[0].from, kept[0].from + kept[0].length, kept[0].handler, kept[0].handler + kept[0].handler_length, kept[0].class), (0, went(8), went(8), went(11), 0x0100_0005));
    }

    #[test]
    fn code_that_is_no_il_is_left_as_it_is() {
        for body in [&[][..], &[0x06, 0x28], &[0x0A, 0x2B, 0x7F], &[0x13, 0x30, 8, 0]] {
            assert!(moved(body, &Given, &into(TWO, 0), 0).is_none());
        }
    }
}
