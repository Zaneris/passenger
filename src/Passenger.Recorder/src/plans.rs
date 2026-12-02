//! The debugger's plans, which say which methods are recorded and how each value of a call is copied, and the functions
//! the recorder hooked by them, one entry each, which the debugger reads to know a record's method.

use crate::layout::{function, header, module, plan, plan_flags, value_kind};
use crate::region::Region;
use core::sync::atomic::Ordering;

/// The offset in the region of the plan of method `token` of the module whose image is at `base`; None for a method the
/// debugger did not plan, or a module it has not.
pub fn plan_of(region: Region, base: u64, token: u32) -> Option<usize> {
    let modules = region.u64(header::MODULES_OFFSET) as usize;
    let used = region.u32(header::MODULES_USED).min(region.u32(header::MODULES_CAPACITY));
    let plans = region.u64(header::PLANS_OFFSET) as usize;
    let capacity = region.u64(header::PLANS_CAPACITY) as usize;
    let row = token & 0x00FF_FFFF;
    for index in 0..used as usize {
        let entry = modules + index * module::SIZE;
        if region.u64(entry + module::BASE) != base {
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
        return Some(planned);
    }
    None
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
pub fn entry(region: Region, index: u32) -> usize {
    region.u64(header::FUNCTIONS_OFFSET) as usize + index as usize * function::SIZE
}

/// Takes the next function entry for a hooked function; None where the table is full.
pub fn take_function(region: Region, function_id: u64, base: u64, token: u32, planned: usize, class_id: u64, value_size: u32) -> Option<u32> {
    let used = region.atomic32(header::FUNCTIONS_USED)?;
    let index = used.fetch_add(1, Ordering::Relaxed);
    if index >= region.u32(header::FUNCTIONS_CAPACITY) {
        used.fetch_sub(1, Ordering::Relaxed);
        return None;
    }
    let at = entry(region, index);
    region.set_u64(at + function::FUNCTION_ID, function_id);
    region.set_u64(at + function::MODULE_BASE, base);
    region.set_u32(at + function::TOKEN, token);
    region.set_u32(at + function::PLAN, (planned - region.u64(header::PLANS_OFFSET) as usize) as u32);
    region.set_u64(at + function::CLASS_ID, class_id);
    region.set_u32(at + function::VALUE_SIZE, value_size);
    region.set_u32(at + function::FLAGS, region.u8(planned + plan::FLAGS) as u32);
    Some(index)
}

#[cfg(test)]
mod tests {
    use super::*;
    use crate::ring::tests::region;

    /// Plans module `base` with `methods` rows as the debugger does: method 2 recorded, its this an object, an int beside it.
    fn plan_module(r: Region, base: u64, methods: u32) {
        let plans = r.u64(header::PLANS_OFFSET) as usize;
        let index = 8usize;
        let blob = index + methods as usize * 4;
        r.set_u8(plans + blob + plan::FLAGS, plan_flags::RECORDED | plan_flags::HAS_THIS);
        r.set_u8(plans + blob + plan::COUNT, 2);
        r.set_u8(plans + blob + plan::RETURN, value_kind::BYTES);
        r.set_u8(plans + blob + plan::VALUES, value_kind::OBJECT);
        r.set_u8(plans + blob + plan::VALUES + 2, value_kind::BYTES);
        r.set_u32(plans + index + 4, blob as u32);
        let modules = r.u64(header::MODULES_OFFSET) as usize;
        r.set_u64(modules + module::BASE, base);
        r.set_u32(modules + module::METHODS, methods);
        r.set_u32(modules + module::INDEX, index as u32);
        r.set_u32(header::MODULES_USED, 1);
    }

    #[test]
    fn a_planned_method_is_found_by_its_module_and_row() {
        let test = region(1 << 14, 4096);
        plan_module(test.region, 0x7000, 3);
        let planned = plan_of(test.region, 0x7000, 0x0600_0002).expect("planned");
        assert_eq!(test.region.u8(planned + plan::COUNT), 2);
        assert!(plan_of(test.region, 0x7000, 0x0600_0001).is_none(), "an unplanned row");
        assert!(plan_of(test.region, 0x7000, 0x0600_0004).is_none(), "a row past the plan");
        assert!(plan_of(test.region, 0x8000, 0x0600_0002).is_none(), "another module");
    }

    #[test]
    fn a_full_function_table_hooks_no_more() {
        let test = region(1 << 14, 4096);
        plan_module(test.region, 0x7000, 3);
        let planned = plan_of(test.region, 0x7000, 0x0600_0002).expect("planned");
        for i in 0..16 {
            assert_eq!(take_function(test.region, i, 0x7000, 0x0600_0002, planned, 0, 0), Some(i as u32));
        }
        assert_eq!(take_function(test.region, 99, 0x7000, 0x0600_0002, planned, 0, 0), None);
        assert_eq!(test.region.u32(header::FUNCTIONS_USED), 16);
    }
}
