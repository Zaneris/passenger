//! The debugger's plans, which say which methods are recorded and how each value of a call is copied, and the functions
//! the recorder hooked by them, one entry each, which the debugger reads to know a record's method.

use crate::layout::{function, header, module, plan, plan_flags, value_kind};
use crate::region::Region;
use core::sync::atomic::Ordering;
use std::collections::HashMap;
use std::sync::RwLock;

/// A planned method of a loaded module: its plan's offset in the region and its module's entry.
#[derive(Clone, Copy, PartialEq, Eq, Debug)]
pub struct Planned {
    pub plan: usize,
    pub module: u32,
}

/// The plan of method `token` of the runtime's module `module_id`, whose image is at `base`; None for a method the
/// debugger did not plan, or a module it has not. A module's plan is the newest at its base of those no module unloaded
/// left: the first of its methods to compile takes it as the module's (a module unloaded leaves its image's place to the
/// next loaded, which the runtime may give its id too).
pub fn plan_of(region: Region, module_id: u64, base: u64, token: u32) -> Option<Planned> {
    let modules = region.u64(header::MODULES_OFFSET) as usize;
    let used = region.u32(header::MODULES_USED).min(region.u32(header::MODULES_CAPACITY));
    let plans = region.u64(header::PLANS_OFFSET) as usize;
    let capacity = region.u64(header::PLANS_CAPACITY) as usize;
    let row = token & 0x00FF_FFFF;
    for index in (0..used).rev() {
        let entry = modules + index as usize * module::SIZE;
        if region.u64(entry + module::BASE) != base || region.u32(entry + module::GONE) != 0 {
            continue;
        }
        let taken = region.atomic64(entry + module::MODULE_ID)?;
        if taken.compare_exchange(0, module_id, Ordering::AcqRel, Ordering::Acquire).is_err_and(|other| other != module_id) {
            continue;
        }
        let methods = region.u32(entry + module::METHODS);
        if row == 0 || row > methods {
            return None;
        }
        let at = region.u32(entry + module::INDEX) as usize + (row as usize - 1) * 4;
        let offset = region.u32(plans + at) as usize;
        if at + 4 > capacity || offset == 0 || offset + plan::VALUES > capacity {
            return None;
        }
        let planned = plans + offset;
        let count = region.u8(planned + plan::COUNT) as usize;
        if offset + plan::VALUES + 2 * count > capacity || region.u8(planned + plan::FLAGS) & plan_flags::RECORDED == 0 {
            return None;
        }
        return Some(Planned { plan: planned, module: index });
    }
    None
}

/// Whether the debugger planned the module whose image lies at `base`.
pub fn is_planned(region: Region, base: u64) -> bool {
    let modules = region.u64(header::MODULES_OFFSET) as usize;
    let used = region.u32(header::MODULES_USED).min(region.u32(header::MODULES_CAPACITY));
    (0..used as usize).map(|index| modules + index * module::SIZE).any(|entry| region.u64(entry + module::BASE) == base && region.u32(entry + module::GONE) == 0)
}

/// The runtime's module `module_id`, whose image is at `base`, unloading: its plan, and one at its base no module took,
/// are gone, so the next module loaded there finds none of its.
pub fn unloaded(region: Region, module_id: u64, base: u64) {
    let modules = region.u64(header::MODULES_OFFSET) as usize;
    let used = region.u32(header::MODULES_USED).min(region.u32(header::MODULES_CAPACITY));
    for index in 0..used as usize {
        let entry = modules + index * module::SIZE;
        let taken = region.u64(entry + module::MODULE_ID);
        if (taken == module_id || taken == 0 && region.u64(entry + module::BASE) == base)
            && let Some(gone) = region.atomic32(entry + module::GONE)
        {
            gone.store(1, Ordering::Release);
        }
    }
}

/// The token of a state machine's builder field, which its plan gives after its values; 0 for another plan.
pub fn builder_token(region: Region, planned: usize) -> u32 {
    if region.u8(planned + plan::FLAGS) & plan_flags::STATE_MACHINE == 0 {
        return 0;
    }
    region.u32(planned + plan::VALUES + 2 * region.u8(planned + plan::COUNT) as usize)
}

/// Whether a plan copies a struct's this, whose size the recorder reads from the runtime.
pub fn takes_this_value(region: Region, planned: usize) -> bool {
    region.u8(planned + plan::FLAGS) & plan_flags::HAS_THIS != 0 && region.u8(planned + plan::VALUES) == value_kind::THIS_VALUE
}

/// A hooked function's entry, by its index.
/// Says something more of a planned method, whatever another thread says of it at once.
pub fn flag(region: Region, planned: usize, flags: u8) {
    if let Some(all) = region.atomic8(planned + plan::FLAGS) {
        all.fetch_or(flags, Ordering::Relaxed);
    }
}

/// Has the debugger tell no lines of a method's calls.
pub fn untold(region: Region, planned: usize) {
    flag(region, planned, plan_flags::UNTOLD);
}

pub fn entry(region: Region, index: u32) -> usize {
    region.u64(header::FUNCTIONS_OFFSET) as usize + index as usize * function::SIZE
}

/// Takes the next function entry for a hooked function; None where the table is full.
pub fn take_function(region: Region, function_id: u64, token: u32, planned: Planned, value_size: u32) -> Option<u32> {
    let used = region.atomic32(header::FUNCTIONS_USED)?;
    let index = used.fetch_add(1, Ordering::Relaxed);
    if index >= region.u32(header::FUNCTIONS_CAPACITY) {
        used.fetch_sub(1, Ordering::Relaxed);
        return None;
    }
    let at = entry(region, index);
    region.set_u64(at + function::FUNCTION_ID, function_id);
    region.set_u32(at + function::MODULE, planned.module);
    region.set_u32(at + function::TOKEN, token);
    region.set_u32(at + function::PLAN, (planned.plan - region.u64(header::PLANS_OFFSET) as usize) as u32);
    region.set_u32(at + function::VALUE_SIZE, value_size);
    region.set_u32(at + function::FLAGS, region.u8(planned.plan + plan::FLAGS) as u32);
    Some(index)
}

/// What `Functions` keeps of a function the table had no room for.
const REFUSED: u32 = u32::MAX;

/// The functions the recorder hooked, by the runtime's id, each with its entry, and those the table had no room for: what
/// keeps a function compiled again on its entry, and tells a frame an unwind passes of a call the recorder followed from
/// one it never heard of.
pub struct Functions {
    ids: RwLock<HashMap<u64, u32>>,
}

impl Functions {
    pub fn new() -> Functions {
        Functions { ids: RwLock::new(HashMap::new()) }
    }

    /// The entry of function `function_id`, of method `token` that `planned` plans: the one it took where it was compiled
    /// before (a Hot Reload update compiles a method again as the same function), else the table's next; None where the
    /// table is full, the function counted once among those the recorder left unhooked (`header::UNHOOKED`).
    pub fn take(&self, region: Region, function_id: u64, token: u32, planned: Planned, value_size: u32) -> Option<u32> {
        let mut ids = self.ids.write().ok()?;
        match ids.get(&function_id) {
            Some(&REFUSED) => return None,
            Some(&index) if region.u32(entry(region, index) + function::MODULE) == planned.module && region.u32(entry(region, index) + function::TOKEN) == token => {
                return Some(index);
            }
            _ => {}
        }
        let taken = take_function(region, function_id, token, planned, value_size);
        ids.insert(function_id, taken.unwrap_or(REFUSED));
        if taken.is_none()
            && let Some(unhooked) = region.atomic32(header::UNHOOKED)
        {
            unhooked.fetch_add(1, Ordering::Relaxed);
        }
        taken
    }

    /// Whether the recorder hooked the function `function_id`.
    pub fn hooks(&self, function_id: u64) -> bool {
        self.ids.read().is_ok_and(|ids| ids.get(&function_id).is_some_and(|&index| index != REFUSED))
    }

    /// Whether the function `function_id` is of the person's own code: one the recorder hooked whose plan marks no loop's turn.
    pub fn persons(&self, region: Region, function_id: u64) -> bool {
        let Some(index) = self.ids.read().ok().and_then(|ids| ids.get(&function_id).copied()) else { return false };
        index != REFUSED && region.u32(entry(region, index) + function::FLAGS) as u8 & plan_flags::TURN == 0
    }

    /// The runtime's module `module_id` unloading: its functions' ids are let go, as the runtime may give them to others,
    /// and those the table had no room for, whose module is not kept.
    pub fn unloaded(&self, region: Region, module_id: u64) {
        let modules = region.u64(header::MODULES_OFFSET) as usize;
        let of = |index: u32| region.u64(modules + region.u32(entry(region, index) + function::MODULE) as usize * module::SIZE + module::MODULE_ID);
        if let Ok(mut ids) = self.ids.write() {
            ids.retain(|_, index| *index != REFUSED && of(*index) != module_id);
        }
    }
}

#[cfg(test)]
mod tests {
    use super::*;
    use crate::ring::tests::region;

    /// Plans a module at `base` with `methods` rows as the debugger does, in the module table's next entry: method 2
    /// recorded, its this an object, then a value of `second`'s kind.
    fn plan_module(r: Region, base: u64, methods: u32, second: u8) {
        let used = r.u32(header::MODULES_USED);
        let plans = r.u64(header::PLANS_OFFSET) as usize;
        let index = 8 + used as usize * 64;
        let blob = index + methods as usize * 4;
        r.set_u8(plans + blob + plan::FLAGS, plan_flags::RECORDED | plan_flags::HAS_THIS);
        r.set_u8(plans + blob + plan::COUNT, 2);
        r.set_u8(plans + blob + plan::RETURN, value_kind::BYTES);
        r.set_u8(plans + blob + plan::VALUES, value_kind::OBJECT);
        r.set_u8(plans + blob + plan::VALUES + 2, second);
        r.set_u32(plans + index + 4, blob as u32);
        let modules = r.u64(header::MODULES_OFFSET) as usize + used as usize * module::SIZE;
        r.set_u64(modules + module::BASE, base);
        r.set_u32(modules + module::METHODS, methods);
        r.set_u32(modules + module::INDEX, index as u32);
        r.set_u32(header::MODULES_USED, used + 1);
    }

    #[test]
    fn a_planned_method_is_found_by_its_module_and_row() {
        let test = region(1 << 14, 4096);
        plan_module(test.region, 0x7000, 3, value_kind::BYTES);
        let planned = plan_of(test.region, 0xA, 0x7000, 0x0600_0002).expect("planned");
        assert_eq!((test.region.u8(planned.plan + plan::COUNT), planned.module), (2, 0));
        assert!(plan_of(test.region, 0xA, 0x7000, 0x0600_0001).is_none(), "an unplanned row");
        assert!(plan_of(test.region, 0xA, 0x7000, 0x0600_0004).is_none(), "a row past the plan");
        assert!(plan_of(test.region, 0xB, 0x8000, 0x0600_0002).is_none(), "another module");
        assert!(plan_of(test.region, 0xB, 0x7000, 0x0600_0002).is_none(), "another module at the base of one that took its plan");
    }

    #[test]
    fn a_module_loaded_where_an_unloaded_one_lay_finds_its_own_plan_or_none() {
        let test = region(1 << 14, 4096);
        let r = test.region;
        plan_module(r, 0x7000, 3, value_kind::OBJECT);
        let first = plan_of(r, 0xA, 0x7000, 0x0600_0002).expect("planned");
        unloaded(r, 0xA, 0x7000);
        // The runtime gives the next module loaded there the same id: it finds no plan until the debugger writes its own.
        assert!(plan_of(r, 0xA, 0x7000, 0x0600_0002).is_none(), "an unloaded module's plan was taken by the next loaded where it lay");
        plan_module(r, 0x7000, 3, value_kind::BYTES);
        let second = plan_of(r, 0xA, 0x7000, 0x0600_0002).expect("planned again");
        assert!(second != first && r.u8(second.plan + plan::VALUES + 2) == value_kind::BYTES && second.module == 1, "the module found another's plan");
        // One planned and unloaded before any of its methods compiled is let go by its base.
        plan_module(r, 0x9000, 3, value_kind::OBJECT);
        unloaded(r, 0xC, 0x9000);
        assert!(plan_of(r, 0xD, 0x9000, 0x0600_0002).is_none(), "a plan no module took outlived its module's unload");
    }

    #[test]
    fn a_function_compiled_again_keeps_its_entry_and_one_a_full_table_refuses_is_counted_once() {
        let test = region(1 << 14, 4096);
        let r = test.region;
        plan_module(r, 0x7000, 3, value_kind::BYTES);
        let planned = plan_of(r, 0xA, 0x7000, 0x0600_0002).expect("planned");
        let functions = Functions::new();
        assert_eq!(functions.take(r, 0xF00, 0x0600_0002, planned, 0), Some(0));
        assert_eq!(functions.take(r, 0xF00, 0x0600_0002, planned, 0), Some(0), "a method compiled again (a Hot Reload update) took another entry");
        // Each instantiation of a generic method over a value type is a function of its own.
        for i in 1..16 {
            assert_eq!(functions.take(r, 0xF00 + i, 0x0600_0002, planned, 8), Some(i as u32));
        }
        assert_eq!((functions.take(r, 0x1000, 0x0600_0002, planned, 0), functions.take(r, 0x1000, 0x0600_0002, planned, 0)), (None, None));
        assert_eq!(functions.take(r, 0x1001, 0x0600_0002, planned, 0), None);
        assert_eq!((r.u32(header::FUNCTIONS_USED), r.u32(header::UNHOOKED)), (16, 2), "the functions left unhooked, counted once each");
        assert!(functions.hooks(0xF05) && !functions.hooks(0x1000) && !functions.hooks(0x2000));
        // A hooked function is the person's own unless its plan marks a loop's turn.
        assert!(functions.persons(r, 0xF05) && !functions.persons(r, 0x1000) && !functions.persons(r, 0x2000));
        r.set_u32(entry(r, 5) + function::FLAGS, (plan_flags::RECORDED | plan_flags::TURN) as u32);
        assert!(!functions.persons(r, 0xF05), "a function marking a loop's turn was taken for the person's own code");
        // Its module unloaded, a function's id may be another's.
        plan_of(r, 0xA, 0x7000, 0x0600_0002).expect("planned");
        functions.unloaded(r, 0xA);
        assert!(!functions.hooks(0xF05), "an unloaded module's function was still taken for hooked");
    }
}
