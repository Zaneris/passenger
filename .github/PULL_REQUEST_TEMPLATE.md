<!-- A feature or a larger change needs an issue labelled `accepted` first; a bug fix is welcome any time. -->

Closes #

**What a person now sees or gets:**

**Tests run, and on which systems:**

- [ ] The issue is a bug, or is labelled `accepted`
- [ ] `just build` passes for the whole solution (`Passenger.slnx`), with no warnings
- [ ] The unit tests pass: `just test Passenger.UnitTests`
- [ ] `just test UiRulesTests` and `just test RefusalsTests` pass
- [ ] A test holds the change: a step of an existing flow, or a unit test for pure logic (named above), failing without it
- [ ] Anything visible: looked at in a screenshot at `--scale 2`, dark and light themes
- [ ] A new dependency, icon or asset: its entry is in `THIRD_PARTY_NOTICES.md` and `just notices` passes
- [ ] Words a person reads are in a `.resx` (never written in code), and agents' answers stay English
