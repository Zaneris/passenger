namespace Passenger.Core;

/// <summary>ASP.NET Core's and the .NET host's environment variables that Passenger reads or sets in the apps it runs, each
/// named once, and what they say of an app: the environment it runs in (<see cref="EnvironmentOf"/>) and whether it serves
/// HTTPS (<see cref="ServesHttps"/>).</summary>
[IdentifierHome]
public static class AspNetCoreVariables
{
    /// <summary>The environment a web app runs in, which ASP.NET Core reads before <see cref="DotnetEnvironment"/>.</summary>
    public const string AspNetCoreEnvironment = "ASPNETCORE_ENVIRONMENT";

    /// <summary>The environment the .NET host runs an app in.</summary>
    public const string DotnetEnvironment = "DOTNET_ENVIRONMENT";

    /// <summary>The addresses Kestrel listens on, separated by ';'.</summary>
    public const string Urls = "ASPNETCORE_URLS";

    /// <summary>The ports Kestrel serves HTTP on, separated by ';'.</summary>
    public const string HttpPorts = "ASPNETCORE_HTTP_PORTS";

    /// <summary>The ports Kestrel serves HTTPS on, separated by ';'.</summary>
    public const string HttpsPorts = "ASPNETCORE_HTTPS_PORTS";

    /// <summary>The PEM certificate Kestrel serves HTTPS with.</summary>
    public const string CertificatePath = "ASPNETCORE_Kestrel__Certificates__Default__Path";

    /// <summary>The key of <see cref="CertificatePath"/>.</summary>
    public const string CertificateKeyPath = "ASPNETCORE_Kestrel__Certificates__Default__KeyPath";

    /// <summary>The manifest a Development app finds its static web assets by.</summary>
    public const string StaticWebAssets = "ASPNETCORE_STATICWEBASSETS";

    /// <summary>The assemblies, by name and separated by ';', whose hosting startups a web app runs as it starts.</summary>
    public const string HostingStartupAssemblies = "ASPNETCORE_HOSTINGSTARTUPASSEMBLIES";

    /// <summary>The WebSocket the SDK's browser refresh before .NET 11 has a page connect to, separated by ','.</summary>
    public const string AutoReloadEndpoint = "ASPNETCORE_AUTO_RELOAD_WS_ENDPOINT";

    /// <summary>The public key (base64 SubjectPublicKeyInfo) that browser refresh's page encrypts its secret with.</summary>
    public const string AutoReloadKey = "ASPNETCORE_AUTO_RELOAD_WS_KEY";

    /// <summary>The loopback address the SDK's browser refresh from .NET 11 forwards a page's requests to.</summary>
    public const string AutoReloadProvider = "ASPNETCORE_AUTO_RELOAD_PROVIDER_ADDRESS";

    /// <summary>The environments ASP.NET Core names itself, which an app may run in with no settings file of theirs.</summary>
    public static IReadOnlyList<string> Standard { get; } = ["Development", "Staging", "Production"];

    /// <summary>The environment an app runs in, as ASP.NET Core reads it: <see cref="AspNetCoreEnvironment"/>, else
    /// <see cref="DotnetEnvironment"/>, else <paramref name="otherwise"/>; a blank value names none.</summary>
    public static string EnvironmentOf(Func<string, string?> variable, string otherwise) =>
        variable(AspNetCoreEnvironment) is { } named && !string.IsNullOrWhiteSpace(named) ? named
        : variable(DotnetEnvironment) is { } host && !string.IsNullOrWhiteSpace(host) ? host
        : otherwise;

    /// <summary>The environment a run runs in, by the one rule every reader of it asks (DB Deck, Migrations, configuration
    /// warnings): the one its own variables name (its run configuration's, its launch profile's), else the one Passenger
    /// was given (<paramref name="given"/>, its own variables by default), which every run inherits, else
    /// <paramref name="otherwise"/>, the program's own default (a host's Production, dotnet ef's Development); with which
    /// of the three named it.</summary>
    public static (string Name, RunEnvironmentFrom From) RunEnvironment(Func<string, string?> run, string otherwise, Func<string, string?>? given = null) =>
        EnvironmentOf(run, string.Empty) is { Length: > 0 } own ? (own, RunEnvironmentFrom.Run)
        : EnvironmentOf(given ?? Environment.GetEnvironmentVariable, string.Empty) is { Length: > 0 } inherited ? (inherited, RunEnvironmentFrom.Passenger)
        : (otherwise, RunEnvironmentFrom.Default);

    /// <summary>Whether an app serves HTTPS: Kestrel told an https address (<see cref="Urls"/>) or an HTTPS port
    /// (<see cref="HttpsPorts"/>).</summary>
    public static bool ServesHttps(IReadOnlyDictionary<string, string> variables) =>
        HttpsIn(variables.GetValueOrDefault(Urls)) || !string.IsNullOrWhiteSpace(variables.GetValueOrDefault(HttpsPorts));

    /// <summary>Whether addresses separated by ';' name an https one.</summary>
    public static bool HttpsIn(string? urls) => urls?.Contains("https:", StringComparison.OrdinalIgnoreCase) == true;

    /// <summary>Addresses separated by ';' with each https one as http.</summary>
    public static string AsHttp(string urls) => urls.Replace("https:", "http:", StringComparison.OrdinalIgnoreCase);
}

/// <summary>What named the environment a run runs in (<see cref="AspNetCoreVariables.RunEnvironment"/>): its own variables,
/// Passenger's, which it inherits, or the program's own default.</summary>
public enum RunEnvironmentFrom
{
    Run,
    Passenger,
    Default,
}

/// <summary>OpenTelemetry's environment variables that Passenger reads or sets in the apps it runs, each named once.</summary>
[IdentifierHome]
public static class OtelVariables
{
    /// <summary>The name an app's logs, traces and metrics are told under.</summary>
    public const string ServiceName = "OTEL_SERVICE_NAME";

    /// <summary>An app's resource's attributes, <c>key=value</c> separated by ','.</summary>
    public const string ResourceAttributes = "OTEL_RESOURCE_ATTRIBUTES";

    /// <summary>Where an app sends its telemetry over OTLP.</summary>
    public const string ExporterEndpoint = "OTEL_EXPORTER_OTLP_ENDPOINT";

    /// <summary>The headers an app sends its telemetry with, <c>key=value</c> separated by ','.</summary>
    public const string ExporterHeaders = "OTEL_EXPORTER_OTLP_HEADERS";

    /// <summary>The protocol an app sends its telemetry over: grpc or http/protobuf.</summary>
    public const string ExporterProtocol = "OTEL_EXPORTER_OTLP_PROTOCOL";

    /// <summary>Where an app sends its logs alone, over <see cref="ExporterEndpoint"/>; over HTTP the whole address, path and all.</summary>
    public const string LogsEndpoint = "OTEL_EXPORTER_OTLP_LOGS_ENDPOINT";

    /// <summary>The headers of its logs alone, in place of <see cref="ExporterHeaders"/>.</summary>
    public const string LogsHeaders = "OTEL_EXPORTER_OTLP_LOGS_HEADERS";

    /// <summary>The protocol of its logs alone, over <see cref="ExporterProtocol"/>.</summary>
    public const string LogsProtocol = "OTEL_EXPORTER_OTLP_LOGS_PROTOCOL";

    /// <summary>Where an app sends its traces alone, over <see cref="ExporterEndpoint"/>; over HTTP the whole address, path and all.</summary>
    public const string TracesEndpoint = "OTEL_EXPORTER_OTLP_TRACES_ENDPOINT";

    /// <summary>The headers of its traces alone, in place of <see cref="ExporterHeaders"/>.</summary>
    public const string TracesHeaders = "OTEL_EXPORTER_OTLP_TRACES_HEADERS";

    /// <summary>The protocol of its traces alone, over <see cref="ExporterProtocol"/>.</summary>
    public const string TracesProtocol = "OTEL_EXPORTER_OTLP_TRACES_PROTOCOL";

    /// <summary>Where an app sends its metrics alone, over <see cref="ExporterEndpoint"/>; over HTTP the whole address, path and all.</summary>
    public const string MetricsEndpoint = "OTEL_EXPORTER_OTLP_METRICS_ENDPOINT";

    /// <summary>The headers of its metrics alone, in place of <see cref="ExporterHeaders"/>.</summary>
    public const string MetricsHeaders = "OTEL_EXPORTER_OTLP_METRICS_HEADERS";

    /// <summary>The protocol of its metrics alone, over <see cref="ExporterProtocol"/>.</summary>
    public const string MetricsProtocol = "OTEL_EXPORTER_OTLP_METRICS_PROTOCOL";

    /// <summary>How long, in milliseconds, an app holds its logs before sending them.</summary>
    public const string LogsDelay = "OTEL_BLRP_SCHEDULE_DELAY";

    /// <summary>How long, in milliseconds, an app holds its spans before sending them.</summary>
    public const string SpansDelay = "OTEL_BSP_SCHEDULE_DELAY";

    /// <summary>How often, in milliseconds, an app sends its metrics.</summary>
    public const string MetricsInterval = "OTEL_METRIC_EXPORT_INTERVAL";
}

/// <summary>Aspire's environment variables that Passenger reads or sets in an AppHost it runs or its CLI, each named once:
/// its dashboard's and resource service's (with the older DOTNET_ names an AppHost still reads), and the IDE execution
/// protocol's (DEBUG_SESSION_), by which the AppHost reaches the IDE.</summary>
[IdentifierHome]
public static class AspireVariables
{
    public const string ResourceServiceEndpoint = "ASPIRE_RESOURCE_SERVICE_ENDPOINT_URL";

    public const string DotnetResourceServiceEndpoint = "DOTNET_RESOURCE_SERVICE_ENDPOINT_URL";

    public const string DashboardOtlpEndpoint = "ASPIRE_DASHBOARD_OTLP_ENDPOINT_URL";

    public const string DotnetDashboardOtlpEndpoint = "DOTNET_DASHBOARD_OTLP_ENDPOINT_URL";

    public const string DashboardOtlpHttpEndpoint = "ASPIRE_DASHBOARD_OTLP_HTTP_ENDPOINT_URL";

    public const string DotnetDashboardOtlpHttpEndpoint = "DOTNET_DASHBOARD_OTLP_HTTP_ENDPOINT_URL";

    /// <summary>The key the dashboard gives the resource service.</summary>
    public const string DashboardResourceServiceKey = "ASPIRE_DASHBOARD_RESOURCESERVICE_APIKEY";

    /// <summary>The token the dashboard's login takes from a browser.</summary>
    public const string DashboardBrowserToken = "ASPIRE_DASHBOARD_FRONTEND_BROWSERTOKEN";

    public const string DotnetDashboardBrowserToken = "DOTNET_DASHBOARD_FRONTEND_BROWSERTOKEN";

    /// <summary>The first key an AppHost gives its dashboard's telemetry API, which it may put aside: one keeping no user
    /// secrets (no UserSecretsId) makes a key of its own, and one Aspire's CLI runs takes a key its secrets already hold.</summary>
    public const string DashboardApiKey = "AppHost__DashboardApiKey";

    /// <summary>The second key the dashboard's telemetry API takes, which the dashboard inherits from its AppHost's
    /// environment, as the orchestrator starts it in that environment and the AppHost gives it no second key itself.</summary>
    public const string DashboardSecondApiKey = "DASHBOARD__API__SECONDARYAPIKEY";

    /// <summary>"true" opens the dashboard, its telemetry and resource service to anyone, with no token or key.</summary>
    public const string DashboardAllowsAnonymous = "ASPIRE_DASHBOARD_UNSECURED_ALLOW_ANONYMOUS";

    public const string DotnetDashboardAllowsAnonymous = "DOTNET_DASHBOARD_UNSECURED_ALLOW_ANONYMOUS";

    /// <summary>"true" lets the dashboard, telemetry and resource service serve HTTP.</summary>
    public const string AllowUnsecuredTransport = "ASPIRE_ALLOW_UNSECURED_TRANSPORT";

    /// <summary>"1" keeps Aspire's CLI from sending its telemetry.</summary>
    public const string TelemetryOptOut = "ASPIRE_CLI_TELEMETRY_OPTOUT";

    /// <summary>The container runtime the orchestrator runs containers on: docker or podman.</summary>
    public const string ContainerRuntime = "ASPIRE_CONTAINER_RUNTIME";

    public const string DotnetContainerRuntime = "DOTNET_ASPIRE_CONTAINER_RUNTIME";

    /// <summary>Where the IDE execution protocol's server listens, <c>localhost:port</c>.</summary>
    public const string DebugSessionPort = "DEBUG_SESSION_PORT";

    /// <summary>The bearer token the AppHost gives the IDE's server.</summary>
    public const string DebugSessionToken = "DEBUG_SESSION_TOKEN";

    /// <summary>The certificate the IDE's server serves HTTPS with, which the AppHost then trusts.</summary>
    public const string DebugSessionCertificate = "DEBUG_SESSION_SERVER_CERTIFICATE";

    /// <summary>The protocol versions and launch types the IDE's server takes, as JSON.</summary>
    public const string DebugSessionInfo = "DEBUG_SESSION_INFO";

    /// <summary>How the IDE runs the AppHost's projects, one of <see cref="AspireRunModes"/>.</summary>
    public const string DebugSessionRunMode = "DEBUG_SESSION_RUN_MODE";

    /// <summary>The Unix socket an AppHost run as Aspire's CLI runs it listens on for the CLI's backchannel, over which it
    /// answers what its pipeline holds.</summary>
    public const string BackchannelPath = "ASPIRE_BACKCHANNEL_PATH";

    /// <summary>"false" keeps an AppHost from asking anything of a person.</summary>
    public const string InteractivityEnabled = "ASPIRE_INTERACTIVITY_ENABLED";
}

/// <summary>The modes of the IDE execution protocol, named once: how the IDE runs an AppHost's projects
/// (<see cref="AspireVariables.DebugSessionRunMode"/>), and how an AppHost asks one of them started.</summary>
[IdentifierHome]
public static class AspireRunModes
{
    public const string Debug = "Debug";
    public const string NoDebug = "NoDebug";
}
