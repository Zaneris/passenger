//! Moves a method's IL so that what its code reads and can't be worked out again (a library call's result, a field that
//! changes, an array's element) is handed to the recorder as it is read: bytes in, bytes out, asking nothing of the runtime.
//!
//! Nothing is added to the module's metadata, whose rows and heaps a Hot Reload update counts on from the file: a read is
//! handed over by a managed calli whose signature is a method's the module has already, one of a this and one value more,
//! the value read its this and the site that value, so it runs where no collection begins. A value no register takes (a struct, a
//! fraction) is handed by its local's address once it is stored, where the next instruction stores it.

use crate::finds::{self, Called, Field, Found, From};

/// How a value is handed over, by its function's place (`Into::functions`); a mark says where the code went over between a loop's
/// copies, near and far what a call returned a reference to, in one word or in as many as a struct's.
#[derive(Clone, Copy, PartialEq, Eq, Debug)]
pub enum Kind {
    Whole = 0,
    Reference = 1,
    Address = 2,
    Mark = 3,
    Near = 5,
    Far = 6,
}

impl Kind {
    /// What its record says of it (`RecorderLayout.ReadKind`).
    pub fn said(self) -> u32 {
        match self {
            Kind::Near | Kind::Far => Kind::Address as u32,
            _ => self as u32,
        }
    }
}

/// What an instruction leaves on the stack, as its token's signature says.
#[derive(Clone, Copy, PartialEq, Eq, Debug)]
pub enum Gives {
    Nothing,
    Whole,
    Reference,
    Struct,
    Other,
    /// A reference to a variable of one word at most, and to any other.
    Near,
    Far,
}

/// What the rewriting asks of the module's metadata, None of anything not understood, which leaves the method as it is.
pub trait Tokens {
    /// What a call of `token` takes and gives, its this taken too.
    fn call(&self, token: u32) -> Option<Called>;
    /// What making an object by its constructor `token` takes and gives.
    fn made(&self, token: u32) -> Option<Called>;
    /// How the value of the field `token` is known.
    fn field(&self, token: u32) -> Option<Field>;
    /// What an element of type `token` is.
    fn element(&self, token: u32) -> Option<Gives>;
    /// What the method's local or argument `variable` holds, its locals' signature `locals`.
    fn local(&self, locals: u32, variable: u16) -> Option<Gives>;
    /// How many locals the signature `locals` has.
    fn locals(&self, locals: u32) -> Option<u16>;
    /// Whether the code is a state machine's, its this the object that holds its variables.
    fn machine(&self) -> bool {
        false
    }
    /// Whether the code is compiled apart for the types it is given.
    fn generic(&self) -> bool {
        false
    }
    /// Whether the local or argument `variable` holds the object the compiler keeps what a lambda takes of the method in.
    fn closure(&self, _locals: u32, _variable: u16) -> bool {
        false
    }
}

impl Gives {
    /// How a value of the kind is handed over from a local; None where it isn't.
    pub fn kind(self) -> Option<Kind> {
        match self {
            Gives::Whole => Some(Kind::Whole),
            Gives::Reference => Some(Kind::Reference),
            Gives::Struct => Some(Kind::Address),
            Gives::Nothing | Gives::Other | Gives::Near | Gives::Far => None,
        }
    }
}

/// Where a handed value goes, a function for each kind, and what the code looks at.
#[derive(Clone, Copy)]
pub struct Into {
    pub signature: Signature,
    pub functions: [u64; 7],
    /// What takes a site before its value, where the signature is a this alone.
    pub site: u64,
    /// The two bytes that say whether the method's loops hand their reads over, the plain copy of each running while they are
    /// 0; 0 where a loop has no plain copy.
    pub state: u64,
    /// Whether no local of the method's has a name.
    pub unnamed: bool,
    /// The byte that isn't 0 while an exception may be going through a method's finally.
    pub thrown: u64,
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

/// A method's IL as moved: its whole body, where each of its instructions went, its reads, how many reads it can't hand over.
pub struct Made {
    pub body: Vec<u8>,
    pub map: Vec<(u32, u32)>,
    pub sites: Vec<Site>,
    /// Whether a loop is laid twice.
    pub twice: bool,
}

/// The mark of an argument among the method's variables, whose numbers are its locals' without it.
pub const ARGUMENT: u16 = 0x8000;
pub const SWITCH: u8 = 0x45;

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
pub struct Instruction {
    pub offset: usize,
    size: usize,
    pub op: u8,
    pub two: bool,
}

pub fn word(code: &[u8], at: usize) -> Option<u32> {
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
    pub fn is_branch(&self) -> bool {
        !self.two && matches!(self.op, 0x2B..=0x44 | 0xDD | 0xDE)
    }

    pub fn targets(&self, code: &[u8]) -> Vec<i64> {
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

    /// The variable an instruction names, where it is one of the opcodes given: the first of the four of one byte, that of a
    /// byte's operand, and that of two bytes, for a local and for an argument.
    fn names(&self, code: &[u8], local: (Option<u8>, u8, u8), argument: (Option<u8>, u8, u8)) -> Option<u16> {
        for ((of_four, one, two), mark) in [(local, 0), (argument, ARGUMENT)] {
            let number = match self.two {
                false if of_four.is_some_and(|first| (first..first + 4).contains(&self.op)) => (self.op - of_four?) as u16,
                false if self.op == one => code[self.offset + 1] as u16,
                true if self.op == two => u16::from_le_bytes([code[self.offset + 2], code[self.offset + 3]]),
                _ => continue,
            };
            return Some(number | mark);
        }
        None
    }

    /// The local or argument an instruction stores into, where it does.
    pub fn stores(&self, code: &[u8]) -> Option<u16> {
        self.names(code, (Some(0x0A), 0x13, 0x0E), (None, 0x10, 0x0B))
    }

    /// The local or argument whose address an instruction takes, where it does.
    pub fn addresses(&self, code: &[u8]) -> Option<u16> {
        self.names(code, (None, 0x12, 0x0D), (None, 0x0F, 0x0A))
    }

    /// The local or argument an instruction loads, where it does.
    pub fn loads(&self, code: &[u8]) -> Option<u16> {
        self.names(code, (Some(0x06), 0x11, 0x0C), (Some(0x02), 0x0E, 0x09))
    }
}

pub struct Clause {
    pub flags: u32,
    from: u32,
    length: u32,
    pub handler: u32,
    handler_length: u32,
    pub class: u32,
}

impl Clause {
    /// What it guards, and its handler with its filter before it.
    fn spans(&self) -> [(usize, usize); 2] {
        let handler = if self.flags & 1 != 0 { self.class } else { self.handler };
        [(self.from as usize, (self.from + self.length) as usize), (handler as usize, (self.handler + self.handler_length) as usize)]
    }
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

/// The longest code moved, past any a person writes: the runtime looks for each of its places in the list of all of them (its
/// ComposeMapping), which for a program's whole look, made by a tool as one method, took it a fortieth of its start.
const MOST_CODE: usize = 20_000;

/// What becomes of a method's code: laid anew, left as it is where nothing it reads tells more than its arguments do, or where it is
/// too long or no IL read here, so that nothing tells what it did.
pub enum Moved {
    Made(Made),
    Told,
    Untold,
}

/// A method's whole body with its reads handed over.
pub fn moved(body: &[u8], tokens: &dyn Tokens, into: &Into, first_site: u32) -> Moved {
    lay(body, tokens, into, first_site).unwrap_or(Moved::Untold)
}

fn lay(body: &[u8], tokens: &dyn Tokens, into: &Into, first_site: u32) -> Option<Moved> {
    let tiny = match body.first()? & 7 {
        2 | 6 => true,
        3 if body.get(1)? >> 4 == 3 => false,
        _ => return None,
    };
    let (code_at, code_size, flags, stack, locals) = if tiny {
        (1, (body[0] >> 2) as usize, 0x3003u16, 8u16, 0u32)
    } else {
        (12, word(body, 4)? as usize, u16::from_le_bytes([body[0], body[1]]), u16::from_le_bytes([body[2], body[3]]), word(body, 8)?)
    };
    if code_size > MOST_CODE {
        return None;
    }
    let code = body.get(code_at..code_at + code_size)?;
    let all = instructions(code)?;
    // Code of one way, with nothing kept on it that has a name, does what its arguments say: no read of it tells more.
    let sets = |i: &Instruction| i.stores(code).or(i.addresses(code)).is_some_and(|variable| variable & ARGUMENT != 0);
    if (locals == 0 || into.unnamed) && !all.iter().enumerate().any(|(n, i)| i.is_branch() && !finds::cached(code, &all, n, tokens) || !i.two && i.op == SWITCH || sets(i)) {
        return Some(Moved::Told);
    }
    let mut begins = vec![false; code_size + 1];
    all.iter().for_each(|i| begins[i.offset] = true);
    let mut reached = vec![false; code_size + 1];
    for target in all.iter().flat_map(|i| i.targets(code)) {
        let target = usize::try_from(target).ok().filter(|&target| begins.get(target) == Some(&true))?;
        reached[target] = true;
    }
    let handled = if !tiny && flags & 8 != 0 { clauses(body, code_at + code_size)? } else { Vec::new() };
    // Each of a clause's ends is where an instruction begins, or the code's end; its handler and its filter begin in the code.
    begins[code_size] = true;
    let stands = |offset: u32| begins.get(offset as usize) == Some(&true);
    let begun = |offset: u32| stands(offset) && (offset as usize) < code_size;
    if !handled.iter().all(|c| begun(c.from) && begun(c.handler) && c.from.checked_add(c.length).is_some_and(stands) && c.handler.checked_add(c.handler_length).is_some_and(stands) && (c.flags & 1 == 0 || begun(c.class))) {
        return None;
    }

    let found = finds::found(code, &all, &reached, &handled, tokens, locals)?;
    if !(0..all.len()).any(|n| found.at(n)) {
        return Some(Moved::Told);
    }

    let loops = Loops::of(code, &all, &found, &handled);

    // Where the method's frame lies, all it holds said where the code comes back from a loop's plain copy and where a handler begins.
    let frame = finds::framed(code, &all, tokens, locals)?;
    let placed = if frame.is_some() { finds::placed(code, &all, tokens, locals)? } else { Vec::new() };
    let closures = if frame.is_some() { finds::closures(tokens, locals)? } else { Vec::new() };
    let machine = tokens.machine();
    let mut sites: Vec<Site> = Vec::new();
    let mut made: Vec<u8> = Vec::with_capacity(code_size * 4);
    let mut map = Vec::with_capacity(all.len());
    // Where a branch to each offset goes, in the code that hands its reads over and in the plain copy of a loop, and where
    // the instruction itself lies, past the look at a loop's head.
    let mut places = [vec![0u32; code_size + 1], vec![0u32; code_size + 1]];
    let mut own = [vec![0u32; code_size + 1], vec![0u32; code_size + 1]];
    let mut fixes: Vec<Fix> = Vec::new();
    // A mark of an offset, with what the frame and the state machine hold where they are said.
    let say = |made: &mut Vec<u8>, sites: &mut Vec<Site>, offset: u32, all: bool| {
        let from = if all { frame.map_or(From::Number(1), From::Frame) } else { From::Number(0) };
        hand_over(made, into, Kind::Mark, from, first_site + sites.len() as u32);
        sites.push(Site { offset, kind: Kind::Mark });
        for &variable in placed.iter().filter(|_| all) {
            hand_over(made, into, Kind::Whole, From::Frame(variable), first_site + sites.len() as u32);
            sites.push(Site { offset: finds::PLACE | variable as u32, kind: Kind::Whole });
        }
        for &variable in closures.iter().filter(|_| all) {
            hand_over(made, into, Kind::Reference, From::Local(variable), first_site + sites.len() as u32);
            sites.push(Site { offset: finds::PLACE | variable as u32, kind: Kind::Reference });
        }
        if all && machine {
            hand_over(made, into, Kind::Reference, From::Machine, first_site + sites.len() as u32);
            sites.push(Site { offset: finds::MACHINE, kind: Kind::Reference });
        }
    };
    // The copy being laid, 1 the plain one, and the instruction its loop begins with.
    let (mut copy, mut began, mut n) = (0, 0, 0);
    // Past the last value handed over after the instruction just laid, where the runtime keeps a place: the next one's, or a frame
    // that waits in a call straight after it would be said to stand in the one before.
    let mut past = None;
    while n < all.len() {
        let i = &all[n];
        if copy == 0 && loops.starts(i.offset) {
            began = n;
        }
        places[copy][i.offset] = made.len() as u32;
        if loops.heads[i.offset] {
            // ldc.i8 state; conv.i; ldind.u2; brfalse to the plain copy, or brtrue back from it
            made.push(0x21);
            made.extend_from_slice(&into.state.to_le_bytes());
            made.extend_from_slice(&[0xD3, 0x49]);
            // Past what marks the way over: brtrue on in this copy, or brfalse on in the plain one.
            let mut marked = Vec::new();
            say(&mut marked, &mut sites, i.offset as u32, copy == 1);
            made.push(if copy == 0 { 0x3A } else { 0x39 });
            made.extend_from_slice(&(marked.len() as u32 + 5).to_le_bytes());
            made.extend_from_slice(&marked);
            made.push(0x38);
            // Into the plain copy by its own look, which may send it back at once.
            fixes.push(Fix { at: made.len(), from: made.len() + 4, target: i.offset as i64, copy: 1 - copy, past: copy == 1 });
            made.extend_from_slice(&[0; 4]);
        }
        own[copy][i.offset] = made.len() as u32;
        // Told where a statement or a handler begins, a branch comes to, and each call and what follows it: what the debugger places by it.
        let call = |n: usize| !all[n].two && matches!(all[n].op, 0x28 | 0x29 | 0x6F | 0x73);
        if n == 0 || found.empty[n] || reached[i.offset] || found.handlers.contains(&i.offset) || call(n) || call(n - 1) || loops.heads[i.offset] {
            map.push((i.offset as u32, past.filter(|_| !reached[i.offset]).unwrap_or(made.len() as u32)));
        }
        // A handler's in the plain copy too, as an exception ends whatever wasn't known.
        if found.handlers.contains(&i.offset) || found.ended.contains(&i.offset) {
            say(&mut made, &mut sites, i.offset as u32, true);
        }
        // A finally's only while an exception may have brought the code there.
        if found.finals.contains(&i.offset) {
            let mut marked = Vec::new();
            say(&mut marked, &mut sites, i.offset as u32, true);
            made.push(0x21);
            made.extend_from_slice(&into.thrown.to_le_bytes());
            made.extend_from_slice(&[0xD3, 0x47, 0x39]);
            made.extend_from_slice(&(marked.len() as u32).to_le_bytes());
            made.extend_from_slice(&marked);
        }
        let mut hand = |made: &mut Vec<u8>, kind: Kind, from: From, offset: u32| {
            hand_over(made, into, kind, from, first_site + sites.len() as u32);
            sites.push(Site { offset, kind });
        };
        for put in found.before[n].iter().filter(|_| copy == 0) {
            hand(&mut made, put.kind, put.from, put.offset);
        }
        let bytes = &code[i.offset..i.offset + i.size];
        let into_copy = |target: i64| (copy == 1 && loops.around(target as usize) == loops.around(i.offset)) as usize;
        if i.is_branch() {
            made.push(match i.op { 0x2B..=0x37 => i.op + 0x0D, 0xDE => 0xDD, op => op });
            let target = i.targets(code)[0];
            if found.ways[n] && copy == 0 {
                // The branch taken goes past what says it wasn't, says so and goes on to where it goes.
                let (mut not, mut taken) = (Vec::new(), Vec::new());
                // Of brfalse, as of every branch on one value, what the value said.
                let went = !matches!(i.op, 0x2C | 0x39) as u32;
                hand(&mut not, Kind::Whole, From::Number(1 - went), i.offset as u32);
                hand(&mut taken, Kind::Whole, From::Number(went), i.offset as u32);
                made.extend_from_slice(&(not.len() as u32 + 5).to_le_bytes());
                made.extend_from_slice(&not);
                made.push(0x38);
                made.extend_from_slice(&(taken.len() as u32 + 5).to_le_bytes());
                made.extend_from_slice(&taken);
                made.push(0x38);
            }
            fixes.push(Fix { at: made.len(), from: made.len() + 4, target, copy: into_copy(target), past: false });
            made.extend_from_slice(&[0; 4]);
        } else if !i.two && i.op == SWITCH {
            made.extend_from_slice(&bytes[..5]);
            let end = made.len() + i.size - 5;
            for target in i.targets(code) {
                fixes.push(Fix { at: made.len(), from: end, target, copy: into_copy(target), past: false });
                made.extend_from_slice(&[0; 4]);
            }
        } else {
            made.extend_from_slice(bytes);
        }
        for put in found.after[n].iter().filter(|_| copy == 0) {
            hand(&mut made, put.kind, put.from, put.offset);
        }
        past = (copy == 0 && !found.after[n].is_empty()).then(|| made.len() as u32 - 2);
        n += 1;
        let next = i.offset + i.size;
        if loops.ends(next) {
            if i.two || !matches!(i.op, 0x2B | 0x38) {
                // Out of the loop, past the copy that lies between.
                made.push(0x38);
                fixes.push(Fix { at: made.len(), from: made.len() + 4, target: next as i64, copy: 0, past: false });
                made.extend_from_slice(&[0; 4]);
            }
            copy = 1 - copy;
            if copy == 1 {
                n = began;
            }
        }
    }
    places[0][code_size] = made.len() as u32;
    places[1][code_size] = made.len() as u32;
    for fix in fixes {
        let to = if fix.past { &own } else { &places }[fix.copy][usize::try_from(fix.target).ok()?];
        made[fix.at..fix.at + 4].copy_from_slice(&(to as i32 - fix.from as i32).to_le_bytes());
    }

    // A clause within a loop is laid with each of its copies, one around it takes both in.
    let mut laid: Vec<[u32; 6]> = Vec::with_capacity(handled.len());
    for c in &handled {
        for went in places.iter().take(1 + loops.holds(c) as usize) {
            let laid_at = |offset: u32| went.get(offset as usize).copied();
            let (from, end, handler, handler_end) = (laid_at(c.from)?, laid_at(c.from + c.length)?, laid_at(c.handler)?, laid_at(c.handler + c.handler_length)?);
            let class = if c.flags & 1 != 0 { laid_at(c.class)? } else { c.class };
            laid.push([c.flags, from, end.checked_sub(from)?, handler, handler_end.checked_sub(handler)?, class]);
        }
    }
    let mut whole = Vec::with_capacity(12 + made.len() + 4 + laid.len() * 24);
    whole.extend_from_slice(&(if laid.is_empty() { flags & !8 } else { flags } | 3).to_le_bytes());
    whole.extend_from_slice(&stack.saturating_add(4).to_le_bytes());
    whole.extend_from_slice(&(made.len() as u32).to_le_bytes());
    whole.extend_from_slice(&locals.to_le_bytes());
    whole.extend_from_slice(&made);
    if !laid.is_empty() {
        whole.resize(whole.len().next_multiple_of(4), 0);
        whole.extend_from_slice(&(((4 + laid.len() * 24) as u32) << 8 | 0x41).to_le_bytes());
        for value in laid.iter().flatten() {
            whole.extend_from_slice(&value.to_le_bytes());
        }
    }
    Some(Moved::Made(Made { body: whole, map, sites, twice: !loops.spans.is_empty() }))
}

/// A branch's operand to fill in once all is laid: where it lies, what it is counted from, the offset it goes to, in which
/// copy, and whether past the look at a loop's head there.
struct Fix {
    at: usize,
    from: usize,
    target: i64,
    copy: usize,
    past: bool,
}

/// Lays the handing over of a value from where it lies, the stack left as it was.
fn hand_over(made: &mut Vec<u8>, into: &Into, kind: Kind, from: From, site: u32) {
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
        call(made, into.site);
    }
    match from {
        From::Stack | From::Object => made.push(0x25),
        From::Local(local) => {
            // ldloc, ldloca, ldarg or ldarga
            let argument = local & ARGUMENT != 0;
            made.extend_from_slice(&[0xFE, match (argument, kind == Kind::Address) { (false, false) => 0x0C, (false, true) => 0x0D, (true, false) => 0x09, (true, true) => 0x0A }]);
            made.extend_from_slice(&(local & !ARGUMENT).to_le_bytes());
        }
        From::Field(field) | From::Held(_, field) => {
            // Off ldarg.0, or ldloc of what holds it: ldfld, or ldflda, an address the runtime follows where the object moves, so left as it is.
            match from {
                From::Held(local, _) => {
                    made.extend_from_slice(&[0xFE, 0x0C]);
                    made.extend_from_slice(&local.to_le_bytes());
                }
                _ => made.push(0x02),
            }
            made.push(if kind == Kind::Address { 0x7C } else { 0x7B });
            made.extend_from_slice(&field.to_le_bytes());
        }
        From::Frame(variable) => {
            // ldloca or ldarga; conv.u; ldc.i8 its number; or
            let argument = variable & ARGUMENT != 0;
            made.extend_from_slice(&[0xFE, if argument { 0x0A } else { 0x0D }]);
            made.extend_from_slice(&(variable & !ARGUMENT).to_le_bytes());
            made.extend_from_slice(&[0xE0, 0x21]);
            made.extend_from_slice(&((variable as u64) << 48).to_le_bytes());
            made.push(0x60);
        }
        From::Machine => made.push(0x02),
        From::Number(number) => {
            made.push(0x20);
            made.extend_from_slice(&number.to_le_bytes());
        }
    }
    match (kind, from) {
        (_, From::Object) => {}
        (Kind::Whole | Kind::Mark, _) => made.push(0xD3),
        (Kind::Address, From::Local(_)) => made.push(0xE0),
        _ => {}
    }
    if into.signature.two {
        made.push(0x20);
        made.extend_from_slice(&site.to_le_bytes());
    }
    call(made, into.functions[if from == From::Machine { 4 } else { kind as usize }]);
    // The runtime keeps a place of its own for the instruction after a call, and drops a call's where one of its
    // offset comes just before it, which a call straight after this one would have: what it returned was lost to a step.
    made.extend_from_slice(&[0x16, 0x26]);
}

/// The loops laid twice: each outermost one that holds a read, first handing its reads over, then as it was.
struct Loops {
    /// Each from its first instruction to the end of the last branch back.
    spans: Vec<(usize, usize)>,
    /// Where the two copies go over to each other: each place a branch goes back to, the stack then empty.
    heads: Vec<bool>,
}

impl Loops {
    fn of(code: &[u8], all: &[Instruction], found: &Found, handled: &[Clause]) -> Loops {
        let clauses: Vec<(usize, usize)> = handled.iter().flat_map(Clause::spans).collect();
        // A leave goes out of its clause, never back to a loop's head by itself.
        let mut backs: Vec<(usize, usize)> = all
            .iter()
            .filter(|i| i.op != 0xDD && i.op != 0xDE)
            .flat_map(|i| i.targets(code).into_iter().filter(|&to| 0 <= to && to <= i.offset as i64).map(|to| (to as usize, i.offset + i.size)))
            .collect();
        backs.sort_unstable();
        let mut spans: Vec<(usize, usize)> = Vec::new();
        for &(from, end) in &backs {
            match spans.last_mut() {
                Some(last) if from < last.1 => last.1 = last.1.max(end),
                _ => spans.push((from, end)),
            }
        }
        spans.retain(|&(from, end)| {
            end < code.len()
                && all.iter().enumerate().any(|(n, i)| found.at(n) && (from..end).contains(&i.offset))
                // Each part of a clause lies wholly within the loop, wholly without, or around it.
                && clauses.iter().all(|&(a, b)| b <= from || a >= end || a >= from && b <= end || a <= from && b >= end)
        });
        let mut loops = Loops { spans, heads: vec![false; code.len() + 1] };
        for &(head, _) in &backs {
            // No branch goes into a clause of the other copy.
            if let Some(l) = loops.around(head) {
                let (from, end) = loops.spans[l];
                loops.heads[head] = !clauses.iter().any(|&(a, b)| (a, b) != (from, end) && a >= from && b <= end && (a..b).contains(&head));
            }
        }
        loops
    }

    /// The loop an offset lies in.
    fn around(&self, at: usize) -> Option<usize> {
        self.spans.iter().position(|&(from, end)| (from..end).contains(&at))
    }

    fn starts(&self, at: usize) -> bool {
        self.spans.iter().any(|&(from, _)| from == at)
    }

    fn ends(&self, at: usize) -> bool {
        self.spans.iter().any(|&(_, end)| end == at)
    }

    /// Whether a clause lies in a loop, so that each copy has its own.
    fn holds(&self, c: &Clause) -> bool {
        self.spans.iter().any(|&(from, end)| c.spans().iter().all(|&(a, b)| a >= from && b <= end))
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    struct Given;

    fn moved_of(body: &[u8], tokens: &dyn Tokens, into: &Into, first_site: u32) -> Option<Made> {
        match moved(body, tokens, into, first_site) {
            Moved::Made(made) => Some(made),
            _ => None,
        }
    }

    impl Tokens for Given {
        fn call(&self, token: u32) -> Option<Called> {
            let gives = match token & 0xF {
                1 => Gives::Whole,
                2 => Gives::Reference,
                3 => Gives::Struct,
                4 => Gives::Near,
                5 => Gives::Far,
                _ => Gives::Nothing,
            };
            Some(Called { pops: (token >> 4 & 0xF) as usize, gives, writes: true, keeps: false, unseen: false, ends: false })
        }

        fn made(&self, token: u32) -> Option<Called> {
            Some(Called { gives: Gives::Other, ..self.call(token)? })
        }

        fn field(&self, token: u32) -> Option<Field> {
            Some(match token & 0xF {
                9 => return None,
                1 => Field::Read(Gives::Whole),
                3 => Field::Read(Gives::Struct),
                4 => Field::Own(Gives::Struct),
                2 => Field::Kept(Gives::Reference),
                _ => Field::Kept(Gives::Other),
            })
        }

        fn locals(&self, _locals: u32) -> Option<u16> {
            Some(2)
        }

        fn element(&self, _token: u32) -> Option<Gives> {
            Some(Gives::Struct)
        }

        fn local(&self, _locals: u32, variable: u16) -> Option<Gives> {
            Some(if variable & !ARGUMENT == 0 { Gives::Whole } else { Gives::Struct })
        }
    }

    const TWO: Signature = Signature { token: 0x0600_0007, two: true, returns: false };

    fn into(signature: Signature) -> Into {
        Into { signature, functions: [1, 2, 3, 5, 6, 7, 8], site: 4, state: 0x1000, unnamed: false, thrown: 0x2000 }
    }

    /// A method's body with locals.
    fn body(code: &[u8]) -> Vec<u8> {
        [&0x3013u16.to_le_bytes()[..], &8u16.to_le_bytes(), &(code.len() as u32).to_le_bytes(), &0x1100_0001u32.to_le_bytes(), code].concat()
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
        let at_once = moved_of(&body(&[&call(1)[..], &[0x0A, 0x2A]].concat()), &Given, &into(TWO), 0).unwrap();
        assert!(at_once.map[1].1 == 5 && at_once.map[2].1 > 6, "a value stored at once is handed over before it is stored");
        for signature in [TWO, Signature { two: false, returns: true, ..TWO }] {
            let made = moved_of(&body(&code), &Given, &into(signature), 9).unwrap();
            // What follows it is told from where the runtime keeps a place, the first past the last value handed over.
            assert_eq!(own(&made), [0x28, 0x16, 0x2A], "the method's own instructions went elsewhere");
            assert_eq!(made.sites, [Site { offset: 0, kind: Kind::Whole }]);
            assert!(made.map[1].0 == 5 && made.map[1].1 > 5, "the read is not between its instruction and the next");
        }
    }

    #[test]
    fn a_struct_is_handed_over_by_the_local_it_is_stored_in() {
        let stored = [&call(3)[..], &[0x13, 4, 0x2A]].concat();
        let made = moved_of(&body(&stored), &Given, &into(TWO), 0).unwrap();
        assert_eq!(made.sites, [Site { offset: 5, kind: Kind::Address }]);
        assert!(made.map[1].1 == 5 && made.map[2].1 > 7, "the struct is read before it is stored");
    }

    /// What a call returned a reference to is handed over as it returns, whatever then comes of the reference, which is the code's as before.
    #[test]
    fn what_a_call_returned_a_reference_to_is_handed_over_off_the_stack() {
        for (token, kind) in [(4, Kind::Near), (5, Kind::Far)] {
            // stloc.0; ret / ldc; stind.i4; ret, which writes over it
            for after in [&[0x0A, 0x2A][..], &[0x17, 0x54, 0x2A]] {
                let made = moved_of(&body(&[&call(token)[..], after].concat()), &Given, &into(TWO), 0).unwrap();
                assert_eq!(made.sites[0], Site { offset: 0, kind });
                assert_eq!(made.body[12 + 5], 0x25, "the reference isn't kept for the code that follows");
                assert!(made.map[1].1 > 5 + 10, "it is handed over past what the code does with it");
            }
        }
        assert_eq!((Kind::Near.said(), Kind::Far.said(), Kind::Mark.said()), (2, 2, 3));
    }

    fn sites(code: &[u8]) -> Vec<(u32, Kind)> {
        moved_of(&body(code), &Given, &into(TWO), 0).map_or(Vec::new(), |made| made.sites.iter().map(|site| (site.offset, site.kind)).collect())
    }

    /// A struct's field compared, converted, stored or branched on: what comes of it is handed over, and nothing of what is known.
    #[test]
    fn what_a_value_not_handed_over_comes_to_is() {
        let field = |of: u8| [0x7B, of, 0, 0, 4];
        // ldarg.1; ldfld double; ldc.r4..; mul; stloc.1
        let product = [&[0x03][..], &field(3), &[0x18, 0x5A, 0x0B, 0x2A]].concat();
        assert_eq!(sites(&product), [(8, Kind::Address)]);
        // ldarg.1; ldfld double; ldc; bgt.s +1; nop; ret
        let compared = [&[0x03][..], &field(3), &[0x18, 0x30, 1, 0x00, 0x2A]].concat();
        assert_eq!(sites(&compared), [(7, Kind::Whole), (7, Kind::Whole)], "the way a branch went isn't said on either");
        // ldarg.1; ldfld double; conv.i4; pop, or brtrue.s, asked once / a cached delegate: ldsfld; dup; brtrue.s, nulls no number
        assert_eq!(sites(&[&[0x03][..], &field(3), &[0x69, 0x26, 0x2A]].concat()), []);
        assert_eq!(sites(&[&[0x03][..], &field(3), &[0x69, 0x2D, 0, 0x2A]].concat()), [(7, Kind::Whole)]);
        let cached = [&[0x7E, 2, 0, 0, 4][..], &[0x25, 0x2D, 6, 0x26, 0x7E, 2, 0, 0, 4, 0x26, 0x2A]].concat();
        assert_eq!(sites(&cached), [(6, Kind::Whole)]);
        let made = moved_of(&body(&cached), &Given, &into(TWO), 0).unwrap();
        assert!(!made.body.windows(2).any(|two| two == [0x25, 0xD3]), "an object is made a number, which the runtime refuses");
        // Numbers of the method's own: ldarg.1; ldc; add; stloc.0; ldloc.0; brtrue.s
        assert_eq!(sites(&[0x03, 0x18, 0x58, 0x0A, 0x06, 0x2D, 0, 0x2A]), []);
    }

    /// What a call may write into is handed over as of where its address was taken, and one whose address went elsewhere is never known.
    #[test]
    fn a_local_given_by_address_is_handed_over_after_the_call() {
        // ldarg.1; ldloca.s 0; call(two given, a bool); brfalse.s; ldloc.0; brtrue.s
        let taken = [&[0x03, 0x12, 0][..], &call(0x21), &[0x2C, 3, 0x06, 0x2D, 0, 0x2A]].concat();
        assert_eq!(sites(&taken), [(1, Kind::Whole), (3, Kind::Whole)]);
        // ldloca.s 0; conv.u; pop; ldloc.0; brtrue.s
        assert_eq!(sites(&[0x12, 0, 0xE0, 0x26, 0x06, 0x2D, 0, 0x2A]), [(5, Kind::Whole), (5, Kind::Whole)]);
        // A state machine's own field, set to a struct and given by address; another object's of its kind is not its own.
        assert_eq!(sites(&[&[0x02][..], &call(3), &[0x7D, 4, 0, 0, 4, 0x02, 0x7C, 4, 0, 0, 4], &call(0x10), &[0x2A]].concat()), [(6, Kind::Address), (12, Kind::Address)]);
        assert_eq!(sites(&[&[0x03][..], &call(3), &[0x7D, 4, 0, 0, 4, 0x2A]].concat()), []);
    }

    #[test]
    fn branches_and_handlers_go_where_their_instructions_went() {
        // 0 call; 5 stloc.0; 6 leave.s 14 | 8 catch: pop; 9 call; 14 (after) pop... a try of 0..8 with its handler 8..12.
        let code = [&call(1)[..], &[0x0A, 0xDE, 3], &[0x26, 0xDE, 0], &[0x2A]].concat();
        let mut body = [&0x301Bu16.to_le_bytes()[..], &8u16.to_le_bytes(), &(code.len() as u32).to_le_bytes(), &0u32.to_le_bytes(), &code].concat();
        body.resize(body.len().next_multiple_of(4), 0);
        body.extend_from_slice(&[1, 16, 0, 0, 0, 0, 0, 0, 8, 8, 0, 3, 5, 0, 0, 1]);
        // A clause that begins or ends within an instruction, or past the code, isn't understood: its from, length, handler and its length.
        for (at, to) in [(6, 1), (8, 7), (9, 10), (11, 2), (11, 200)] {
            let mut other = body.clone();
            let clause = body.len() - 12;
            other[clause + at - 4] = to;
            assert!(matches!(moved(&other, &Given, &into(TWO), 0), Moved::Untold), "a clause whose byte {at} says {to} is laid somewhere");
        }
        let made = moved_of(&body, &Given, &into(TWO), 0).unwrap();
        let went = |old: u32| made.map.iter().find(|m| m.0 == old).unwrap().1;
        let code = &made.body[12..12 + word(&made.body, 4).unwrap() as usize];
        for i in instructions(code).unwrap().iter().filter(|i| i.is_branch()) {
            assert_eq!(i.targets(code), [went(11) as i64], "a leave goes elsewhere than to what it left for");
        }
        let kept = clauses(&made.body, 12 + code.len()).unwrap();
        assert!(made.sites.contains(&Site { offset: 8, kind: Kind::Reference }), "the exception a handler begins with isn't handed over");
        assert_eq!(made.sites[..2].iter().map(|site| (site.offset, site.kind)).collect::<Vec<_>>(), [(5, Kind::Whole), (8, Kind::Mark)], "a handler doesn't begin by saying the frame");
        assert_eq!((kept[0].from, kept[0].from + kept[0].length, kept[0].handler, kept[0].handler + kept[0].handler_length, kept[0].class), (0, went(8), went(8), went(11), 0x0100_0005));
    }

    /// The plain copy's instructions are the method's own, and each copy goes over to the other at the loop's head alone.
    #[test]
    fn a_loop_that_reads_is_laid_twice_and_a_try_within_it_with_each() {
        // 0 br.s 11; 2 call; 7 pop; 8 leave.s 12; 10 endfinally; 11 nop; 12 ldarg.0; 13 brtrue.s 2; 15 ret: a try of 2..10, its finally 10..11.
        let code = [&[0x2B, 9][..], &call(1), &[0x26, 0xDE, 2, 0xDC, 0x00, 0x02, 0x2D, 0xF3, 0x2A]].concat();
        let mut whole = [&0x301Bu16.to_le_bytes()[..], &8u16.to_le_bytes(), &(code.len() as u32).to_le_bytes(), &0u32.to_le_bytes(), &code].concat();
        whole.resize(whole.len().next_multiple_of(4), 0);
        whole.extend_from_slice(&[1, 16, 0, 0, 2, 0, 2, 0, 8, 10, 0, 1, 0, 0, 0, 0]);
        let made = moved_of(&whole, &Given, &into(TWO), 0).unwrap();
        let laid = &made.body[12..12 + word(&made.body, 4).unwrap() as usize];
        let went = |old: u32| made.map.iter().filter(|m| m.0 == old).map(|m| m.1).collect::<Vec<_>>();
        assert!(went(0).len() == 1 && [2, 7, 10, 11, 12].iter().all(|&at| went(at).len() == 2) && went(15).len() == 1, "{:?}", made.map);
        assert!(made.twice && made.sites.iter().filter(|site| site.kind != Kind::Mark).count() == 1, "the plain copy hands a read over");
        let (kept, all) = (clauses(&made.body, 12 + laid.len()).unwrap(), instructions(laid).unwrap());
        assert!(kept.len() == 2 && kept[0].from + kept[0].length <= kept[1].from, "the try is not laid with each copy");
        // The loop's head is within no clause but its own try's start, so no copy may go over there.
        assert!(!all.iter().any(|i| i.op == 0x49 && !i.two), "a copy goes over into the other's try");
        let plain = [&[0x2B, 6][..], &call(1), &[0x26, 0x02, 0x2D, 0xF7, 0x2A]].concat();
        let made = moved_of(&body(&plain), &Given, &into(TWO), 0).unwrap();
        let laid = &made.body[12..12 + word(&made.body, 4).unwrap() as usize];
        let all = instructions(laid).unwrap();
        let looks: Vec<usize> = all.iter().enumerate().filter(|(_, i)| i.op == 0x49 && !i.two).map(|(n, _)| n).collect();
        assert_eq!(looks.len(), 2, "each copy looks once a turn");
        assert_eq!(made.sites.iter().map(|site| (site.offset, site.kind)).filter(|&site| site != (2, Kind::Whole)).collect::<Vec<_>>(),
            [(2, Kind::Mark), (2, Kind::Mark)], "the ways over and back aren't marked");
        let heads: Vec<u32> = made.map.iter().filter(|m| m.0 == 2).map(|m| m.1).collect();
        // Over by the other's own look, which may send the code back at once; back past this one's.
        let goes = |look: usize| all[look..].iter().find(|i| i.op == 0x38 && !i.two).unwrap().targets(laid);
        assert!(goes(looks[0]) == [all[looks[1] - 2].offset as i64] && goes(looks[1]) == [heads[0] as i64], "a copy goes elsewhere than to the other's head");
    }

    /// A method any part of which isn't understood is left whole: never an instruction, a place or a stack guessed at.
    #[test]
    fn a_method_not_understood_whole_is_left_as_it_is() {
        let branch = [&call(1)[..], &[0x0A, 0x02, 0x2D, 0]].concat();
        let end = [0x2A];
        let left = |code: &[u8]| matches!(moved(&body(&[&branch[..], code, &end].concat()), &Given, &into(TWO), 0), Moved::Untold);
        assert!(!left(&[]), "the method around them isn't moved either");
        for (why, code) in [
            ("no instruction", &[0x24][..]), ("no instruction of two bytes", &[0xFE, 0x08]), ("a call by a pointer", &[0x16, 0x29, 1, 0, 0, 0x11]), ("a jump", &[0x27, 1, 0, 0, 6]),
            ("a varying number of arguments", &[0xFE, 0x00, 0x26]), ("a pop of nothing", &[0x26]), ("a call of more than lies there", &[0x02, 0x28, 0x21, 0, 0, 0x0A]),
            ("two ways that meet with other stacks", &[0x02, 0x2D, 1, 0x02]), ("a branch into an instruction", &[0x02, 0x2D, 1, 0x20, 0, 0, 0, 0, 0x26]),
            ("a token of another thing", &[0x02, 0x7B, 9, 0, 0, 4, 0x26]),
        ] {
            assert!(left(code), "{why}: the method is moved");
        }
    }

    #[test]
    fn code_that_is_no_il_is_left_as_it_is() {
        for body in [&[][..], &[0x06, 0x28], &[0x0A, 0x2B, 0x7F], &[0x13, 0x30, 8, 0]] {
            assert!(matches!(moved(body, &Given, &into(TWO), 0), Moved::Untold));
        }
    }
}
