# Web apps' requests, routes, migrations and settings

- **Web apps' data.** The Requests window reads only while someone looks; Migrations runs dotnet ef in the environment
  `MigrationsController.EnvironmentOf` decides, given as ASPNETCORE_ENVIRONMENT and DOTNET_ENVIRONMENT, never
  `--environment`, a run's environment `AspNetCoreVariables.RunEnvironment`; the database a
  context's migrations change is EF Core's own word (`EfOpened`, from `dotnet ef dbcontext info`), never read from the
  code, and every update of it passes `MigrationsController.AgreedAsync`; Endpoints sends nothing but on Test or
  Send, asking first where it takes the person's environment; an .http variable `RequestVariables`, from the session's
  memory, never disk; an app's OpenAPI document `OpenApiAddresses`; `.resx` and `.xlf` only through `ResourceFiles`.
