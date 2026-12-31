# The Unit Tests window

How Passenger's own tests are written is tests/CLAUDE.md.

- **Tests window.** Whatever differs by .NET test framework is its record in `TestFrameworks` (Passenger.Workspace),
  never a framework's name or package written elsewhere (TestFrameworkRulesTests). `TestFinder`
  (`TestFinder.FoundByRunnerAlone` for a framework that lists none before it runs, its tests listed from their built
  assemblies only through `TestController.ListByRunner`, never by a run); a Razor component's from the C# Razor's
  generator makes of it in the server (`TestFinder.Components`), never a Razor reader of Passenger's own;
  `VsTestRunner` is the only file that knows VSTest's object model; run settings reach a Testing Platform host through
  `PlatformRunSettings`, never `--settings`; the person's `GODOT_BIN` wins; GUT's tests chosen by `GutRuns.Hook`; a
  stack shown through `ShownStack`; what can be done with a test `TestActs`; an explicit test runs only where named (`TestController.Choice.Named`).
- **BDD (Reqnroll, SpecFlow).** A .feature file is read only through `FeatureReading`, its steps matched only through
  `StepMatcher`, an argument converted through `StepConversions` (Reqnroll's own rules, ported: keep them its);
  bindings come from the extension's `StepBindings` with no build, never reflection; a run's step outcomes only from
  `StepTrace`.
