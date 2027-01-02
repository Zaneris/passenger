# Web apps' requests, routes, migrations and settings

- **Web apps' data.** The Requests window reads only while someone looks; Migrations runs dotnet ef in the environment
  `MigrationsController.EnvironmentOf` decides, given as ASPNETCORE_ENVIRONMENT and DOTNET_ENVIRONMENT, never
  `--environment`, a run's environment `AspNetCoreVariables.RunEnvironment`; the database a context's migrations change
  is EF Core's own word (`EfOpened`, from `dotnet ef dbcontext info`), never read from the code, and every update of it
  passes `MigrationsController.AgreedAsync`; a context's migrations in several projects are `EfMigrationSet`s, no
  command running on one the app doesn't use (`MigrationsController.Elsewhere`), and Undo takes a migration's files only
  past `TakenOutAsync`; a migration's file is named in a tree, a tab or a list only through `MigrationFile`, its SQL read
  only by `ReadSql`, which gives way to any command (`StopReadingSql`); while code is in conflict no command or build of
  the window's runs (`WhyConflictsWait`), and migrations of two branches are put right by `AddAgainAsync` alone, the
  side that stays told by `MergeSides`, what was written by hand carried by `EfCarry`;
  Endpoints sends nothing but on Test or Send, asking first where it takes the person's environment, and a route that
  takes a body or a value (`RouteRequests.Asks`) opens its window first; trying a route writes nothing (`RouteDrafts`),
  only Save does; the environment requests go with is the person's
  `EndpointEnvironment`, which no reread replaces, and a file they send goes as its bytes; an .http variable `RequestVariables`, from the session's memory, never disk; an app's OpenAPI document
  `OpenApiAddresses`; `.resx` and `.xlf` only through `ResourceFiles`.
