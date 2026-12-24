# Web apps' requests, routes, migrations and settings

- **Web apps' data.** The Requests window reads only while someone looks; Migrations runs dotnet ef in the environment
  `MigrationsController.EnvironmentOf` decides, given as ASPNETCORE_ENVIRONMENT and DOTNET_ENVIRONMENT, never
  `--environment`, a run's environment `AspNetCoreVariables.RunEnvironment`; Endpoints sends nothing but on Test or
  Send, asking first where it takes the person's environment; an .http variable `RequestVariables`, from the session's
  memory, never disk; an app's OpenAPI document `OpenApiAddresses`; `.resx` and `.xlf` only through `ResourceFiles`.
