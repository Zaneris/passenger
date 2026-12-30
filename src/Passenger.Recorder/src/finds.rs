//! Finds what of a method's code is handed to the recorder, and where: the stack walked once from the method's start, each value
//! on it known to the debugger, which follows the code itself, or not (a fraction or a struct read and not stored yet, what can't
//! be told of a field that never changes, a type parameter's value). One not known is handed over once it matters: by the
//! local it is stored in, by what a branch asks of it or the way one goes; what a call returned as it returns.
//!
//! Code the walk doesn't understand whole (an instruction or a signature it doesn't know, a stack that doesn't come out even) is
//! left as it is: None from anywhere here.

use crate::il::{ARGUMENT, Clause, Gives, Instruction, Kind, SWITCH, Tokens, word};
use std::collections::HashMap;
use std::collections::hash_map::Entry;

/// Where a value handed over lies.
#[derive(Clone, Copy, PartialEq, Eq, Debug)]
pub enum From {
    Stack,
    /// The stack's top, an object, of which whether it is null is asked.
    Object,
    /// A local, or an argument by `il::ARGUMENT`.
    Local(u16),
    /// A state machine's own field, by its token.
    Field(u32),
    /// A field of the object a local holds, a lambda's, by its token.
    Held(u16, u32),
    /// The address of a local or an argument, its number above it, by which all of the frame's are found in its memory.
    Frame(u16),
    /// The state machine the code is of.
    Machine,
    /// A number the moved code knows: the way a branch went.
    Number(u32),
}

/// A value handed over: how, from where, and the offset it is said to be of, an instruction's own; a local's or a field's that a
/// call was given by address, that of the instruction that took it.
#[derive(Clone, Copy, PartialEq, Eq, Debug)]
pub struct Put {
    pub kind: Kind,
    pub from: From,
    pub offset: u32,
}

/// What a call takes off the stack and gives.
#[derive(Clone, Copy, PartialEq, Eq, Debug)]
pub struct Called {
    pub pops: usize,
    pub gives: Gives,
    /// Whether it may write into what it is given by address, and whether it leaves its this as it is all the same.
    pub writes: bool,
    pub keeps: bool,
    /// Whether it is an iterator's finally, a method of its own that sets the state machine's fields.
    pub ends: bool,
    /// Whether no person sees what it gives, an async method's own machinery.
    pub unseen: bool,
}

/// How a field's value is known.
#[derive(Clone, Copy, PartialEq, Eq, Debug)]
pub enum Field {
    /// Handed over as it is read, as it may have changed.
    Read(Gives),
    /// Never changed, so known where the debugger knows its object.
    Kept(Gives),
    /// A state machine's own, which its code alone writes.
    Own(Gives),
    /// A static one the compiler keeps a lambda in once made: whether it was is no one's to see.
    Cached,
}

/// What is handed over before and after each instruction, and each branch whose way is.
pub struct Found {
    pub before: Vec<Vec<Put>>,
    pub after: Vec<Vec<Put>>,
    pub ways: Vec<bool>,
    /// Where each handler and filter begins, and each finally, which code comes to with no exception too.
    pub handlers: Vec<usize>,
    pub finals: Vec<usize>,
    /// Where the code goes on from an iterator's finally.
    pub ended: Vec<usize>,
    /// Whether nothing lies on the stack before each instruction.
    pub empty: Vec<bool>,
}

impl Found {
    pub fn at(&self, n: usize) -> bool {
        self.ways[n] || !self.before[n].is_empty() || !self.after[n].is_empty()
    }
}

/// A value on the stack: known to the debugger, not (a whole number, an object, or not said which), a string of the code's own (known, but not where it lies), the method's own
/// this, the object of a lambda's a local holds, or the address of a local, of a part of it or of a state machine's field, with the offset of the instruction that took it.
#[derive(Clone, Copy, PartialEq, Eq)]
enum Slot {
    Known,
    Unsure,
    Number,
    Object,
    Literal,
    This,
    Closure(u16),
    Local(u16, u32),
    Part(u16, u32),
    Own(u32, u32),
}

impl Slot {
    fn unsure(self) -> bool {
        matches!(self, Slot::Unsure | Slot::Number | Slot::Object)
    }
}

/// What a place's stack holds where another way comes to it too.
fn merge(mine: &mut [Slot], other: &[Slot]) -> Option<()> {
    if mine.len() != other.len() {
        return None;
    }
    for (mine, &other) in mine.iter_mut().zip(other) {
        *mine = if *mine == other { other } else { Slot::Unsure };
    }
    Some(())
}

struct Walk<'a> {
    code: &'a [u8],
    all: &'a [Instruction],
    reached: &'a [bool],
    tokens: &'a dyn Tokens,
    locals: u32,
    stack: Vec<Slot>,
    found: Found,
    /// The locals and arguments not known once something may write to them unseen.
    murky: Vec<u16>,
}

/// The local, or argument the code stores to or gives by address, whose address says where the method's frame lies: the first of a
/// kind handed over; None where there is none, and nothing to say.
pub fn framed(code: &[u8], all: &[Instruction], tokens: &dyn Tokens, locals: u32) -> Option<Option<u16>> {
    let arguments = all.iter().filter_map(|i| i.stores(code).or(i.addresses(code))).filter(|variable| variable & ARGUMENT != 0);
    for variable in (0..tokens.locals(locals)?).chain(arguments) {
        if tokens.local(locals, variable)?.kind().is_some() {
            return Some(Some(variable));
        }
    }
    Some(None)
}

/// The locals that hold what lambdas take of the method, whose objects are said beside the frame: their fields are its variables.
pub fn closures(tokens: &dyn Tokens, locals: u32) -> Option<Vec<u16>> {
    Some((0..tokens.locals(locals)?).filter(|&local| tokens.closure(locals, local)).collect())
}

/// The locals and arguments whose own addresses are said beside the frame, which its method's compiled code doesn't tell: each
/// the code changes where it is compiled apart for its types, else an argument that is a struct, which may lie in the caller's.
pub fn placed(code: &[u8], all: &[Instruction], tokens: &dyn Tokens, locals: u32) -> Option<Vec<u16>> {
    let generic = tokens.generic();
    let mut placed: Vec<u16> = Vec::new();
    for variable in all.iter().filter_map(|i| i.stores(code).or(i.addresses(code))) {
        let gives = tokens.local(locals, variable)?;
        if gives == Gives::Struct && variable & ARGUMENT != 0 || generic && gives.kind().is_some() {
            placed.push(variable);
        }
    }
    placed.sort_unstable();
    placed.dedup();
    placed.truncate(MOST_PLACED);
    Some(placed)
}

/// Whether an instruction is the branch past the making of a lambda the compiler keeps, in the midst of a line either way: ldsfld;
/// dup; brtrue.
pub fn cached(code: &[u8], all: &[Instruction], n: usize, tokens: &dyn Tokens) -> bool {
    n > 1 && [&all[n - 2], &all[n - 1], &all[n]].iter().all(|i| !i.two) && matches!((all[n - 2].op, all[n - 1].op, all[n].op), (0x7E, 0x25, 0x2D | 0x3A))
        && word(code, all[n - 2].offset + 1).is_some_and(|token| tokens.field(token) == Some(Field::Cached))
}

const MOST_PLACED: usize = 64;

/// The mark of a state machine said whole, past every offset of an instruction's, and with a variable's number that of its address, or of
/// its object where it is a lambda's.
pub const MACHINE: u32 = 1 << 29;
pub const PLACE: u32 = 1 << 29 | 1 << 16;

pub fn found(code: &[u8], all: &[Instruction], reached: &[bool], handled: &[Clause], tokens: &dyn Tokens, locals: u32) -> Option<Found> {
    let mut murky = Vec::new();
    loop {
        let known = murky.len();
        let mut walk = Walk { code, all, reached, tokens, locals, stack: Vec::new(), found: Found { before: vec![Vec::new(); all.len()], after: vec![Vec::new(); all.len()], ways: vec![false; all.len()], handlers: Vec::new(), finals: Vec::new(), ended: Vec::new(), empty: vec![false; all.len()] }, murky };
        walk.run(handled)?;
        // A loop reads a local above where its address is taken: once more, knowing it.
        if walk.murky.len() == known {
            return Some(walk.found);
        }
        murky = walk.murky;
    }
}

impl Walk<'_> {
    fn run(&mut self, handled: &[Clause]) -> Option<()> {
        // What a branch forward leaves on the stack where it goes, and what lies there as a handler begins: its exception.
        let mut left: HashMap<usize, Vec<Slot>> = HashMap::new();
        for clause in handled {
            let begins = if clause.flags & 1 != 0 { [Some(clause.class as usize), Some(clause.handler as usize)] } else { [(clause.flags == 0).then_some(clause.handler as usize), None] };
            self.found.handlers.extend(begins.into_iter().flatten());
            if clause.flags & 6 != 0 {
                self.found.finals.push(clause.handler as usize);
            }
        }
        let mut falls = true;
        for n in 0..self.all.len() {
            let i = self.all[n];
            if self.found.handlers.contains(&i.offset) {
                self.stack = vec![Slot::Object];
                if !i.two && i.op == 0x26 {
                    self.found.before[n].push(Put { kind: Kind::Reference, from: From::Stack, offset: i.offset as u32 });
                }
            } else if let Some(other) = left.remove(&i.offset) {
                if falls {
                    merge(&mut self.stack, &other)?;
                } else {
                    self.stack = other;
                }
            } else if !falls {
                self.stack.clear();
            }
            self.found.empty[n] = self.stack.is_empty();
            // Nothing comes between a tail call's prefix, the call and its return.
            let tail = n > 0 && self.all[n - 1].two && self.all[n - 1].op == 0x14;
            self.step(n, i, tail)?;
            for target in i.targets(self.code) {
                // Code goes back with nothing on the stack.
                if target <= i.offset as i64 && !self.stack.is_empty() {
                    return None;
                }
                match left.entry(target as usize) {
                    _ if target <= i.offset as i64 => {}
                    Entry::Vacant(first) => _ = first.insert(self.stack.clone()),
                    Entry::Occupied(mut other) => merge(other.get_mut(), &self.stack)?,
                }
            }
            falls = !matches!((i.two, i.op), (false, 0x2A | 0x2B | 0x38 | 0x7A | 0xDC | 0xDD | 0xDE) | (true, 0x11 | 0x1A));
        }
        Some(())
    }

    fn pop(&mut self) -> Option<Slot> {
        self.stack.pop()
    }

    /// Takes `count` values, an address among them gone where it isn't followed: whether any wasn't known.
    fn take(&mut self, count: usize) -> Option<bool> {
        let mut unsure = false;
        for _ in 0..count {
            let value = self.pop()?;
            self.gone(value);
            unsure |= value.unsure();
        }
        Some(unsure)
    }

    fn gone(&mut self, value: Slot) {
        if let Slot::Local(local, _) | Slot::Part(local, _) = value
            && !self.murky.contains(&local)
        {
            self.murky.push(local);
        }
    }

    fn push(&mut self, known: bool) {
        self.stack.push(if known { Slot::Known } else { Slot::Unsure });
    }

    /// A value not known of the kind `gives`, for a branch to ask.
    fn push_unsure(&mut self, gives: Gives) {
        self.stack.push(match gives {
            Gives::Whole => Slot::Number,
            Gives::Reference => Slot::Object,
            _ => Slot::Unsure,
        });
    }

    /// What a call gave is handed over off the stack, but for one the next instruction stores, which is handed over from there,
    /// nothing then lying on the stack; any other value just read once something comes of it.
    fn read(&mut self, n: usize, gives: Gives) {
        // What a reference a call returned points to, as it is then: the code may write there next.
        if let Some(kind) = match gives { Gives::Near => Some(Kind::Near), Gives::Far => Some(Kind::Far), _ => None } {
            if matches!(self.all[n].op, 0x28 | 0x6F) {
                self.after(n, kind, From::Stack, self.all[n].offset as u32);
            }
            return self.push(false);
        }
        let kind = match gives {
            Gives::Nothing => return,
            Gives::Whole => Kind::Whole,
            Gives::Reference => Kind::Reference,
            _ => return self.push(false),
        };
        let stored = self.all.get(n + 1).is_some_and(|next| next.stores(self.code).is_some() && !self.reached[next.offset]);
        if stored || !matches!(self.all[n].op, 0x28 | 0x6F) {
            self.push_unsure(gives);
        } else {
            self.after(n, kind, From::Stack, self.all[n].offset as u32);
            self.push(true);
        }
    }

    fn after(&mut self, n: usize, kind: Kind, from: From, offset: u32) {
        // An instruction the method ends with has nothing after it.
        if n + 1 < self.all.len() {
            self.found.after[n].push(Put { kind, from, offset });
        }
    }

    /// Hands over what an address points to, which was written unseen.
    fn written(&mut self, n: usize, at: Slot) -> Option<()> {
        match at {
            Slot::Local(local, offset) | Slot::Part(local, offset) => self.local(n, local, offset),
            Slot::Own(field, offset) => self.own(n, field, offset),
            _ => Some(()),
        }
    }

    fn own(&mut self, n: usize, field: u32, offset: u32) -> Option<()> {
        if let Field::Own(gives) | Field::Read(gives) = self.tokens.field(field)?
            && let Some(kind) = gives.kind()
        {
            self.after(n, kind, From::Field(field), offset);
        }
        Some(())
    }

    fn local(&mut self, n: usize, local: u16, offset: u32) -> Option<()> {
        match self.tokens.local(self.locals, local)?.kind() {
            Some(kind) => self.after(n, kind, From::Local(local), offset),
            None => self.gone(Slot::Local(local, 0)),
        }
        Some(())
    }

    fn step(&mut self, n: usize, i: Instruction, tail: bool) -> Option<()> {
        let offset = i.offset as u32;
        let token = || word(self.code, i.offset + if i.two { 2 } else { 1 });
        if let Some(local) = i.stores(self.code) {
            let value = self.pop()?;
            self.gone(value);
            if value.unsure() {
                self.local(n, local, offset)?;
            }
            return Some(());
        }
        if let Some(local) = i.addresses(self.code) {
            self.stack.push(Slot::Local(local, offset));
            return Some(());
        }
        if let Some(variable) = i.loads(self.code) {
            let known = !self.murky.contains(&variable);
            self.stack.push(if !known { Slot::Unsure } else if variable == ARGUMENT { Slot::This } else if self.tokens.closure(self.locals, variable) { Slot::Closure(variable) } else { Slot::Known });
            return Some(());
        }
        if i.is_branch() {
            // What one value says is asked of it, where every way here brings its kind.
            let asked = match (i.op, self.stack.last()) {
                (0x2C | 0x2D | 0x39 | 0x3A, Some(Slot::Number)) => Some(From::Stack),
                (0x2C | 0x2D | 0x39 | 0x3A, Some(Slot::Object)) => Some(From::Object),
                _ => None,
            };
            let unsure = !cached(self.code, self.all, n, self.tokens) & self.take(match i.op { 0x2B | 0x38 | 0xDD | 0xDE => 0, 0x2C | 0x2D | 0x39 | 0x3A => 1, _ => 2 })?;
            match asked.filter(|_| !self.reached[i.offset]) {
                Some(from) => self.found.before[n].push(Put { kind: Kind::Whole, from, offset }),
                None => self.found.ways[n] = unsure,
            }
            if matches!(i.op, 0xDD | 0xDE) {
                self.stack.clear();
            }
            return Some(());
        }
        match (i.two, i.op) {
            // Constants and a method's address.
            (false, 0x14..=0x23) | (true, 0x06) => self.push(true),
            (false, 0x72) => self.stack.push(Slot::Literal),
            (false, 0x25) => {
                let top = self.pop()?;
                self.stack.extend([top, top]);
            }
            (false, 0x26) => _ = self.pop()?,
            (false, 0x28 | 0x6F | 0x73) => {
                let called = if i.op == 0x73 { self.tokens.made(token()?)? } else { self.tokens.call(token()?)? };
                let given: Vec<Slot> = (0..called.pops).map(|_| self.pop()).collect::<Option<_>>()?;
                if tail {
                    self.push(false);
                    return Some(());
                }
                if called.ends && let Some(next) = self.all.get(n + 1) {
                    self.found.ended.push(next.offset);
                }
                for (place, &at) in given.iter().rev().enumerate() {
                    // What it gives may hold the address on.
                    if matches!(called.gives, Gives::Struct | Gives::Other | Gives::Near | Gives::Far) {
                        self.gone(at);
                    }
                    if called.writes && !(place == 0 && called.keeps) {
                        self.written(n, at)?;
                    }
                }
                // A task awaited at once is seen by no one: what its await gives is.
                let awaited = !self.reached.get(i.offset + 5).copied().unwrap_or(true)
                    && self.all.get(n + 1).filter(|next| !next.two && matches!(next.op, 0x28 | 0x6F)).and_then(|next| word(self.code, next.offset + 1)).and_then(|next| self.tokens.call(next)).is_some_and(|next| next.unseen);
                if called.unseen || awaited { if called.gives != Gives::Nothing { self.push(true) } } else { self.read(n, called.gives) }
            }
            (false, 0x2A) => self.stack.clear(),
            (false, SWITCH) => {
                if self.take(1)? && !self.reached[i.offset] {
                    self.found.before[n].push(Put { kind: Kind::Whole, from: From::Stack, offset });
                }
            }
            // What an address leads to.
            (false, 0x46..=0x50 | 0x71) => {
                self.pop()?;
                let gives = match i.op { 0x4E | 0x4F => Gives::Struct, 0x50 => Gives::Reference, 0x71 => self.tokens.element(token()?)?, _ => Gives::Whole };
                self.read(n, gives);
            }
            (false, 0x51..=0x57 | 0xDF | 0x81) => {
                let value = self.pop()?;
                self.gone(value);
                let at = self.pop()?;
                if (value.unsure() || value == Slot::Literal) || matches!(at, Slot::Part(..)) {
                    self.written(n, at)?;
                }
            }
            (false, 0x58..=0x64 | 0xD6..=0xDB) => {
                let unsure = self.take(2)?;
                self.push(!unsure);
            }
            (false, 0x65 | 0x66 | 0x6B | 0x6C | 0x76) => {
                let unsure = self.take(1)?;
                self.push(!unsure);
            }
            // A number made of one not known, and what two not known compare to.
            (false, 0x67..=0x6A | 0x6D | 0x6E | 0x82..=0x8B | 0xB3..=0xBA | 0xD1..=0xD5 | 0xE0) | (true, 0x01..=0x05) => {
                if self.take(if i.two { 2 } else { 1 })? { self.read(n, Gives::Whole) } else { self.push(true) }
            }
            (false, 0x70) => _ = self.take(2)?,
            (false, 0x74 | 0x8E | 0x79) => {
                let unsure = self.take(1)?;
                self.push(!unsure);
            }
            (false, 0x75) => {
                self.take(1)?;
                self.read(n, Gives::Reference);
            }
            // Objects made here, whose place only the runtime tells.
            (false, 0x8C | 0x8D) => {
                self.take(1)?;
                self.stack.push(Slot::Object);
            }
            (false, 0xA5) => {
                self.take(1)?;
                self.push(false);
            }
            (false, 0x7A) => {
                self.take(1)?;
            }
            (false, 0x7B | 0x7E) => {
                if i.op == 0x7B {
                    self.pop()?;
                }
                match self.tokens.field(token()?)? {
                    Field::Read(gives) => self.read(n, gives),
                    Field::Kept(gives) => self.push_unsure(gives),
                    Field::Cached => self.push(false),
                    Field::Own(_) => self.push(true),
                }
            }
            (false, 0x7C) => {
                let of = self.pop()?;
                let part = match of {
                    Slot::Local(local, offset) => Slot::Part(local, offset),
                    Slot::Part(..) | Slot::Own(..) => of,
                    Slot::This if matches!(self.tokens.field(token()?)?, Field::Own(_)) => Slot::Own(token()?, offset),
                    _ => Slot::Known,
                };
                self.stack.push(part);
            }
            (false, 0x7F) => self.push(true),
            (false, 0x7D) => {
                let value = self.pop()?;
                self.gone(value);
                let of = self.pop()?;
                if (value.unsure() || value == Slot::Literal) || matches!(of, Slot::Part(..) | Slot::Own(..)) {
                    match of {
                        Slot::Local(..) | Slot::Part(..) | Slot::Own(..) => self.written(n, of)?,
                        Slot::Closure(local) => {
                            if let Field::Read(gives) = self.tokens.field(token()?)?
                                && let Some(kind) = gives.kind()
                            {
                                self.after(n, kind, From::Held(local, token()?), offset);
                            }
                        }
                        Slot::This if matches!(self.tokens.field(token()?)?, Field::Own(_)) => self.own(n, token()?, offset)?,
                        _ => {}
                    }
                }
            }
            (false, 0x80) => _ = self.take(1)?,
            (false, 0x8F) => {
                self.take(2)?;
                self.push(true);
            }
            (false, 0x90..=0x9A | 0xA3) => {
                self.take(2)?;
                let gives = match i.op { 0x98 | 0x99 => Gives::Struct, 0x9A => Gives::Reference, 0xA3 => self.tokens.element(token()?)?, _ => Gives::Whole };
                self.read(n, gives);
            }
            (false, 0x9B..=0xA2 | 0xA4) => _ = self.take(3)?,
            (false, 0xC2 | 0xC6) | (true, 0x07 | 0x0F | 0x1D) => {
                self.take(1)?;
                self.push(false);
            }
            (false, 0xD0) | (true, 0x1C) => self.push(false),
            // Made nothing: a struct's local is then known, but for a part of one.
            (true, 0x15) => {
                let at = self.pop()?;
                if matches!(at, Slot::Part(..)) {
                    self.written(n, at)?;
                }
            }
            (true, 0x17 | 0x18) => _ = self.take(3)?,
            (false, 0xC3) => {
                let unsure = self.take(1)?;
                self.push(!unsure);
            }
            (false, 0xDC) | (true, 0x11 | 0x1A) => self.stack.clear(),
            // Nothing, and what is said of the next instruction.
            (false, 0x00 | 0x01) | (true, 0x12 | 0x13 | 0x14 | 0x16 | 0x19 | 0x1E) => {}
            // A call by a pointer, another method in this one's place, a varying number of arguments, and what no one knows.
            _ => return None,
        }
        Some(())
    }
}
