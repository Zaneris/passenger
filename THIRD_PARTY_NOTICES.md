# Third-party notices

What Passenger uses that others made, and under what terms. Each package is named by its NuGet id, with the licence
and the copyright its package states (its nuspec's licence expression or licence file and its copyright line, else its
authors). `tools/check-notices.py`, which CI runs after its restore (`just notices` here), fails naming any package
the solution restores, Roslyn's language server or FsAutoComplete carries, the container tools carry, or the tool manifest
(`dotnet-tools.json`) pins, that is not named here.

## In the app

What `just publish` carries for macOS, Windows and Linux: the app, the debugger beside it under `debugger/`, the
project host under `host/` (MSBuild's evaluation in a process of its own, run on the .NET it carries with the installed
SDK's MSBuild, of which it carries nothing), the .NET MAUI previewer under `mauipreview/` (its own process, on that .NET), on macOS and Linux Windows Forms under `winforms/`, Coverlet under `coverage/` (what measures a test run's coverage, listed below), Roslyn's language server under `roslyn/` and Passenger's own extension to
it under `roslyn-extension/` (compiled against the server's assemblies and carrying none), FsAutoComplete, F#'s language
server, under `fsautocomplete/` (listed below), the JavaScript, TypeScript,
HTML, CSS, JSON, Dockerfile and YAML language servers' npm packages under `web/`, in one archive Passenger unpacks into its cache (listed below), on Windows what Velopack's installer
adds to it (`just package-win`), and in the Linux archive Passenger's own launcher, install script, desktop entry and
file types beside it (`just package-linux`). The Linux build carries the Linux natives of SkiaSharp, HarfBuzzSharp and
dbgshim for its processor (x64 or Arm64), each named below; the Windows build carries the debugger's hosts for other
processors too, the 32-bit one under `debugger/x86/` and on Arm64 the x64 one under `debugger/x64/`, each with its
processor's .NET runtime and dbgshim, which a release leaves out of its installer and portable zip as
`Passenger-debugger-win-x86.zip` and `Passenger-debugger-win-x64.zip` of their own, downloaded into the state's cache the
first time a program of that processor is debugged. Packages restored with these whose files
no build carries (SkiaSharp's and HarfBuzzSharp's natives for the browser, dbgshim's for 32-bit Arm) are left out;
dbgshim's musl Linux natives are the container tools' (below), which the app never carries.

| Package | In Passenger | Licence | Copyright |
|---|---|---|---|
| `Microsoft.Data.Sqlite`, `Microsoft.Data.Sqlite.Core` | DB Deck's SQLite provider | MIT | © Microsoft Corporation. All rights reserved. |
| `SQLitePCLRaw.bundle_e_sqlite3`, `SQLitePCLRaw.lib.e_sqlite3`, `SQLitePCLRaw.provider.e_sqlite3` | The SQLite provider's native runtime and interop | Apache-2.0 | Copyright 2014-2024 SourceGear, LLC |
| `Npgsql` | DB Deck's PostgreSQL provider | PostgreSQL | Copyright 2025 © The Npgsql Development Team |
| `MySqlConnector` | DB Deck's MySQL and MariaDB provider | MIT | Copyright 2016–2026 Bradley Grainger |
| `SSH.NET` | A database connection's SSH tunnel through a bastion | MIT | Copyright © Renci 2010-2026 |
| `BouncyCastle.Cryptography` | SSH.NET's ciphers, keys and key exchange | MIT | Copyright © Legion of the Bouncy Castle Inc. 2000-2026 |
| `DuckDB.NET.Data.Full`, `DuckDB.NET.Bindings.Full` | DB Deck's DuckDB provider, with DuckDB's own native library for each system (libduckdb, MIT, Copyright 2018-2026 Stichting DuckDB Foundation), which a release leaves out of its installers and portable builds as `Passenger-duckdb-<system>` of its own, downloaded into the state's cache the first time a DuckDB connection opens | MIT | Copyright © 2020 - 2026 Giorgi Dalakishvili |
| `Apache.Arrow`, `Apache.Arrow.Scalars` | Arrow's columns, which the DuckDB and Snowflake providers read results through | Apache-2.0 | Copyright 2016-2025 The Apache Software Foundation |
| `ClickHouse.Driver` | DB Deck's ClickHouse provider | MIT | ClickHouse |
| `NodaTime` | the ClickHouse provider's dates and times | Apache-2.0 | Jon Skeet |
| `Microsoft.IO.RecyclableMemoryStream` | the ClickHouse provider's buffers | MIT | © Microsoft Corporation. All rights reserved. |
| `Snowflake.Data` | DB Deck's Snowflake provider | Apache-2.0 | Snowflake |
| `AWSSDK.Core`, `AWSSDK.S3` | the Snowflake provider's stages on Amazon S3, which a query's large results and PUT and GET reach, and the DynamoDB provider's requests | Apache-2.0 | Amazon Web Services |
| `Azure.Storage.Blobs`, `Azure.Storage.Common` | the Snowflake provider's stages on Azure | MIT | © Microsoft Corporation. All rights reserved. |
| `Google.Cloud.Storage.V1`, `Google.Apis`, `Google.Apis.Auth`, `Google.Apis.Core`, `Google.Apis.Storage.v1` | the Snowflake provider's stages on Google Cloud | Apache-2.0 | Copyright 2021-2026 Google LLC |
| `Google.Api.Gax`, `Google.Api.Gax.Rest` | Google Cloud Storage's client support | BSD-3-Clause | Copyright 2020 Google LLC |
| `TimeZoneConverter` | the Snowflake provider's time zones | MIT | Matt Johnson-Pint |
| `Tomlyn.Signed` | the Snowflake provider's connections.toml | BSD-2-Clause | Alexandre Mutel |
| `MongoDB.Driver`, `MongoDB.Bson` | DB Deck's MongoDB provider | Apache-2.0 | Copyright © 2010-present MongoDB Inc. |
| `DnsClient` | the MongoDB provider's mongodb+srv:// lookups | Apache-2.0 | Copyright (c) 2021 Michael Conrad |
| `SharpCompress` | the MongoDB provider's compression | MIT | Copyright (c) 2025 Adam Hathcock |
| `Snappier` | the MongoDB provider's Snappy compression | BSD-3-Clause | Copyright 2011-2020, Google, Inc. and Snappier Authors |
| `ZstdSharp.Port` | the MongoDB provider's Zstandard compression | MIT | Copyright Oleg Stepanischev 2023 |
| `Microsoft.Azure.Cosmos` | DB Deck's Cosmos DB provider | MIT | © Microsoft Corporation. All rights reserved. |
| `Microsoft.Bcl.HashCode` | the Cosmos DB provider's hashing | MIT | © Microsoft Corporation. All rights reserved. |
| `StackExchange.Redis` | DB Deck's Redis provider | MIT | 2014 - 2026 Stack Exchange, Inc. |
| `RESPite` | the Redis provider's protocol reader | MIT | 2025 - 2026 Marc Gravell |
| `AWSSDK.DynamoDBv2` | DB Deck's DynamoDB provider | Apache-2.0 | Amazon Web Services |
| `AWSSDK.RDS`, `AWSSDK.Redshift`, `AWSSDK.RedshiftServerless`, `AWSSDK.SecretsManager` | DB Deck's AWS sign-ins: RDS's IAM tokens, Redshift's credentials and Secrets Manager's secrets | Apache-2.0 | Amazon Web Services |
| `AWSSDK.SecurityToken`, `AWSSDK.SSO`, `AWSSDK.SSOOIDC` | an AWS profile's assumed role and IAM Identity Center sign-in | Apache-2.0 | Amazon Web Services |
| `AWSSDK.Extensions.Numerics` | the AWS SDK's numbers carried whole | Apache-2.0 | Amazon Web Services |
| `CassandraCSharpDriver` | DB Deck's Cassandra provider | Apache-2.0 (the package's LICENSE.md) | Copyright © by DataStax |
| `K4os.Compression.LZ4` | the Cassandra provider's compression | MIT | Milosz Krajewski |
| `JustyBase.NetezzaDriver` | DB Deck's IBM Netezza provider | Apache-2.0; what it adapts from SmartWire, MIT | Copyright (c) 2025-2026 Krzysztof Duśko; (c) 2020 IBM; (c) 2007-2009 Mathieu Fenniak (its LICENSE); SmartWire's, Copyright (c) 2026 Smart Associates Limited (its THIRD-PARTY-NOTICES) |
| `Mono.Unix`, `System.Management`, `System.CodeDom`, `System.IO.Hashing` | the Snowflake and Google Cloud providers' file modes, machine details and hashes, and how C# and Visual Basic write the code a custom tool makes | MIT | © Microsoft Corporation. All rights reserved. |
| `Microsoft.Data.SqlClient`, `Microsoft.Data.SqlClient.Extensions.Abstractions`, `Microsoft.Data.SqlClient.Internal.Logging`, `Microsoft.Data.SqlClient.SNI.runtime` | DB Deck's SQL Server provider and its native transport | MIT | © Microsoft Corporation. All rights reserved. |
| `Microsoft.Bcl.Cryptography`, `Microsoft.SqlServer.Server`, `System.Threading.RateLimiting`, `System.Security.Cryptography.Pkcs` | SQL Server's cryptography and protocol dependencies | MIT | © Microsoft Corporation. All rights reserved. |
| `System.IdentityModel.Tokens.Jwt`, `Microsoft.IdentityModel.JsonWebTokens`, `Microsoft.IdentityModel.Logging`, `Microsoft.IdentityModel.Tokens` | the Snowflake provider's key pair sign-in, a token it signs | MIT | © Microsoft Corporation. All rights reserved. |
| `Google.Protobuf` | Aspire resource service protocol messages | BSD-3-Clause | Copyright 2015, Google Inc. |
| `Grpc.Net.Client`, `Grpc.Net.Common`, `Grpc.Core.Api` | Native Aspire interactions and resource commands | Apache-2.0 | Copyright 2019 The gRPC Authors |
| `Microsoft.Extensions.Logging.Abstractions` | gRPC client's logging contracts | MIT | © Microsoft Corporation. All rights reserved. |
| The .NET runtime (`Microsoft.NETCore.App`) | the app and the debugger are self-contained; Roslyn's server and the project host run on that .NET | MIT | © Microsoft Corporation. All rights reserved. |
| The x86 and x64 .NET runtimes and apphosts (`Microsoft.NETCore.App.Runtime.win-x86`, `Microsoft.NETCore.App.Host.win-x86`, `Microsoft.NETCore.App.Runtime.win-x64`, `Microsoft.NETCore.App.Host.win-x64`) | on Windows, the debugger's 32-bit host (`debugger/x86/`, a release's `Passenger-debugger-win-x86.zip`) and on Arm64 its x64 one (`debugger/x64/`, `Passenger-debugger-win-x64.zip`), which run the debugger for a program of their processor, as a runtime's debugging library loads only into a process of its program's processor | MIT | © Microsoft Corporation. All rights reserved. |
| Windows Forms (`Microsoft.WindowsDesktop.App.Runtime.win-arm64`, of which its managed assemblies of Windows Forms and System.Drawing alone) and two assemblies of .NET's that its Windows build has otherwise (`Microsoft.NETCore.App.Runtime.win-arm64`: `System.Drawing.Primitives`, `Microsoft.Win32.Registry`) | on macOS and Linux, under `winforms/`: what Passenger's forms host runs a Windows Forms program on there, each assembly written again as IL alone and in the places `tools/Passenger.WinFormsPatch` says, its calls of .NET's that take a file's path or a thread's apartment gone through `src/Passenger.WindowsForms`, as an app's own do, and its calls of Windows answered by `src/Passenger.Win32` | MIT | © Microsoft Corporation. All rights reserved. |
| `Avalonia`, `Avalonia.Desktop`, `Avalonia.Native`, `Avalonia.Win32`, `Avalonia.X11`, `Avalonia.FreeDesktop`, `Avalonia.FreeDesktop.AtSpi`, `Avalonia.Remote.Protocol`, `Avalonia.Themes.Fluent`, `Avalonia.Skia`, `Avalonia.HarfBuzz`, `Avalonia.Headless` | the UI, and the headless platform the screenshots draw on, `Avalonia.Headless` carried beside the inspector too (`inspector/`, and older Avalonia 12s' builds under `inspector/avalonia/`) for an Avalonia app a Passenger nobody sees runs | MIT | Copyright 2013-2026 © The AvaloniaUI Project |
| `Avalonia.Markup.Xaml.Loader` | XAML Hot Reload's compiler, carried beside the inspector into an Avalonia app Passenger runs or debugs (`inspector/`, and older Avalonia 12s' builds under `inspector/avalonia/`) | MIT | Copyright 2013-2026 © The AvaloniaUI Project |
| `Avalonia.Controls.WebView` | an HTML file's preview beside its text, and the web pages a Windows Forms app shows on macOS and Linux, in the system's own web view (WebView2, WKWebView, WebKitGTK) | MIT | Copyright 2019-2026 © AvaloniaUI OÜ |
| `Avalonia.Angle.Windows.Natives` | ANGLE's OpenGL ES (`av_libglesv2.dll`), Windows only | BSD-3-Clause (the package's LICENSE) | Copyright 2018 The ANGLE Project Authors |
| `MicroCom.Runtime` | Avalonia's COM interop | MIT | Copyright 2021 © Nikita Tsukanov |
| `Tmds.DBus.Protocol` | Avalonia's D-Bus client, for Linux desktops | MIT | Tom Deseyn |
| `SkiaSharp`, `SkiaSharp.NativeAssets.macOS`, `SkiaSharp.NativeAssets.Win32`, `SkiaSharp.NativeAssets.Linux` | drawing, with Skia (BSD-3-Clause) | MIT | © Microsoft Corporation. All rights reserved. |
| `HarfBuzzSharp`, `HarfBuzzSharp.NativeAssets.macOS`, `HarfBuzzSharp.NativeAssets.Win32`, `HarfBuzzSharp.NativeAssets.Linux` | text shaping, with HarfBuzz (Old MIT) | MIT | © Microsoft Corporation. All rights reserved. |
| `Avalonia.Controls.Maui` | the .NET MAUI previewer (`mauipreview/`): Avalonia's backend for .NET MAUI, which draws a MAUI page's controls with Avalonia's, headless, on every system, with its own notice of the ASP.NET Core table its Essentials part derives from (Apache-2.0), which the previewer never uses | MIT | Copyright 2025-2026 © The AvaloniaUI Project |
| `Microsoft.Maui.Controls.Core`, `Microsoft.Maui.Controls.Xaml`, `Microsoft.Maui.Core`, `Microsoft.Maui.Essentials`, `Microsoft.Maui.Graphics`, `Microsoft.Maui.Graphics.Skia` | the .NET MAUI previewer (`mauipreview/`): MAUI's controls, layout and runtime XAML loader, which a MAUI project's page is made and laid out with; with Avalonia's Skia, SkiaSharp's 4 line and HarfBuzzSharp's beside them (above), and Avalonia's own assemblies again | MIT | © Microsoft Corporation. All rights reserved. |
| `Svg.Skia`, `Svg.Model`, `Svg.Animation`, `Svg.SceneGraph`, `ShimSkiaSharp` | an SVG file's picture beside its text, drawn with Skia | MIT | Copyright © Wiesław Šoltés 2026 |
| `Svg.Custom` | Svg.Skia's model of an SVG document, a build of SVG.NET's (https://github.com/svg-net/SVG) | MS-PL | Copyright © Wiesław Šoltés 2026 |
| `ExCSS` | Svg.Custom's reading of an SVG's CSS | MIT | no copyright line; its author: Tyler Brinks |
| `Meziantou.Framework.Mermaid`, `Meziantou.Framework.Diagrams`, `Meziantou.Framework.Charts`, `Meziantou.Framework.VectorGraphics`, `Meziantou.Framework.Yaml`, `Meziantou.Framework.Fonts`, `Meziantou.Framework.Geo`, `Meziantou.Framework.Hashing`, `Meziantou.Framework.Unicode` | a Markdown preview's Mermaid diagrams, read, laid out and written as SVG | MIT; what they carry, as each package's THIRD-PARTY-NOTICES.md says: Mermaid's colours and shapes, dagre's layout, venn.js, SharpYaml and YamlDotNet, MIT; fmin, V8's port of fdlibm and Adobe's glyph list, BSD-3-Clause; d3-format's number format, ISC; the Unicode Character Database, Unicode-3.0; Adobe's Core 14 font metrics, under their own notice | Copyright (c) Gérald Barré; the others as those notices say |
| `NVorbis` | a Godot game's Ogg Vorbis sounds decoded to WAV for the system's player | MIT | Copyright © Andrew Ward 2021 (its LICENSE file: Copyright (c) 2020 Andrew Ward) |
| `NLayer` | a Godot game's MP3 sounds decoded to WAV for the system's player | MIT | © Mark Heath 2026 |
| `Microsoft.CodeAnalysis.CSharp`, `Microsoft.CodeAnalysis.Common` | Roslyn: colour before the server answers, and the debugger's expressions | MIT | © Microsoft Corporation. All rights reserved. |
| `Tint` | TextMate grammar tokenization and colour mapping | MIT | Copyright (c) 2026 Sébastien Ros |
| `GregsEx` | Tint's managed Oniguruma-compatible regular expressions | MIT | Copyright (c) 2026 Sébastien Ros |
| `Gherkin` | a .feature file read in every language Gherkin's keywords are written in | MIT | Copyright © Cucumber Ltd, Gaspar Nagy |
| `Cucumber.Messages` | the Gherkin reader's message types | MIT | Copyright © Cucumber Ltd, TechTalk |
| `System.Data.SqlClient` | the older of SQL Server's two clients, by its one assembly, for T4 templates that read a database (`texttemplates/`); downloaded without the package's own dependencies, of which Windows' native part isn't open source. Passenger's change to Windows' build: it connects by its own managed code, and a server of this PC by its pipe (`tools/Passenger.RoslynPatch`). The tests ask the server that stands for LocalDB by it, and its helpers' signatures name it | MIT | © Microsoft Corporation. All rights reserved. |
| `Mono.TextTemplating` | T4 text templates (.tt) read and written as code, in a process of their own; also the EF Core Design package's, in the tests' local feed | MIT (the package's LICENSE) | Copyright (c) 2009-2011 Novell, Inc.; (c) 2011-2016 Xamarin Inc.; (c) Microsoft Corp.; (c) The contributors |
| `Cucumber.CucumberExpressions` | a step definition's Cucumber Expression matched to a step's text | MIT | Copyright © Cucumber Ltd, Gaspar Nagy |
| `roslyn-language-server.osx-arm64`, `roslyn-language-server.osx-x64`, `roslyn-language-server.win-x64`, `roslyn-language-server.win-arm64`, `roslyn-language-server.linux-x64`, `roslyn-language-server.linux-arm64` | Roslyn's language server, one per system, copied under `roslyn/` with the package's own `ThirdPartyNotices.rtf`, less four assemblies under Visual Studio's terms; what it carries is listed below | MIT | © Microsoft Corporation. All rights reserved. |
| `fsautocomplete` | F#'s language server, the Ionide project's, copied under `fsautocomplete/` from its package's folder for the .NET it is built for, less its symbols; what it carries is listed below | Apache-2.0 | no copyright line; its authors: FsAutoComplete contributors |
| `Microsoft.CodeAnalysis.VisualBasic`, `Microsoft.CodeAnalysis.VisualBasic.Workspaces`, `Microsoft.CodeAnalysis.VisualBasic.Features` | Roslyn's Visual Basic, which the server's package leaves out, copied under `roslyn/` beside the server, which finds its parts there: what checks, completes, navigates, renames, formats and colours .vb files. nuget.org has no build of it at the server's version, so its newest release there, checked against the server's assemblies at each build (`tools/Passenger.RoslynPatch`) | MIT | © Microsoft Corporation. All rights reserved. |
| `coverlet.collector`, `coverlet.console` | Coverlet, which measures which lines and branches a run of tests ran, under `coverage/`: its VSTest data collector, which a VSTest run with coverage is given, and its console, which a Microsoft.Testing.Platform application runs under for one; neither is ever added to a project; what they carry is listed below | MIT | (c) 2018 Toni Solarin-Sodara |
| `StreamJsonRpc` | JSON-RPC with the language server, the debug adapter and Microsoft.Testing.Platform's test hosts | MIT | © Microsoft Corporation. All rights reserved. |
| `Microsoft.VisualStudio.Threading.Only` | StreamJsonRpc's, whose NonConcurrentSynchronizationContext keeps the language server's and the test hosts' messages in order, and whose JoinableTaskFactory runs async work to its end where a caller must stay synchronous | MIT | © Microsoft Corporation. All rights reserved. |
| `Microsoft.VisualStudio.Validation` | StreamJsonRpc's | MIT | © Microsoft Corporation. All rights reserved. |
| `Microsoft.NET.StringTools` | StreamJsonRpc's | MIT | © Microsoft Corporation. All rights reserved. |
| `Nerdbank.Streams`, `Nerdbank.MessagePack` | StreamJsonRpc's | MIT | © Andrew Arnott. All rights reserved. |
| `MessagePack`, `MessagePack.Annotations` | StreamJsonRpc's | MIT | © Yoshifumi Kawai and contributors. All rights reserved. |
| `PolyType` | Nerdbank.MessagePack's | MIT | 2024, Eirik Tsarpalis (its copyright line and its author) |
| `Newtonsoft.Json` | StreamJsonRpc's | MIT | Copyright © James Newton-King 2008 |
| `ModelContextProtocol.Core` | the C# MCP SDK, for Passenger's MCP server | Apache-2.0 | © Model Context Protocol a Series of LF Projects, LLC. |
| `Microsoft.Extensions.AI.Abstractions` | the MCP SDK's content types | MIT | © Microsoft Corporation. All rights reserved. |
| `NuGet.Configuration`, `NuGet.Common`, `NuGet.Frameworks` | NuGet's own reading of the nuget.config files, as restore reads them: the NuGet window's feeds, their credentials and package source mapping | Apache-2.0 | © Microsoft Corporation. All rights reserved. |
| `System.Security.Cryptography.ProtectedData` | NuGet.Configuration's, for a feed's password NuGet keeps encrypted on Windows | MIT | © Microsoft Corporation. All rights reserved. |
| `Microsoft.TestPlatform.TranslationLayer`, `Microsoft.TestPlatform.ObjectModel` | VSTest's client, for finding, running and debugging tests | MIT | © Microsoft Corporation. All rights reserved. |
| `Microsoft.Build.Locator` | the project host's way to the installed .NET SDK's own MSBuild, which it loads, the one package under `host/` | MIT | © Microsoft Corporation. All rights reserved. |
| `Microsoft.Diagnostics.NETCore.Client` | the debugger's and the profiler's diagnostic port | MIT | © Microsoft Corporation. All rights reserved. |
| `Microsoft.Diagnostics.Runtime` | ClrMD, reading the profiler's memory snapshots | MIT | © Microsoft Corporation. All rights reserved. |
| `Azure.Identity`, `Azure.Core`, `System.ClientModel`, `System.Memory.Data`, `Microsoft.Identity.Client.Extensions.Msal`, `Microsoft.IdentityModel.Abstractions`, `Microsoft.Security.AntiSSRF`, `Microsoft.Bcl.AsyncInterfaces` | ClrMD's: its downloads from symbol servers and their Azure sign-in, which the profiler never asks for (its file locator finds nothing), carried because ClrMD loads Azure.Core as it reads a dump | MIT | © Microsoft Corporation. All rights reserved. |
| `Microsoft.Identity.Client` | DB Deck's Microsoft Entra ID sign-in to Azure's databases, and ClrMD's Azure sign-in | MIT | © Microsoft Corporation. All rights reserved. |
| `Microsoft.Diagnostics.Tracing.TraceEvent` | reading the profiler's EventPipe traces, with its COM interop assemblies `Dia2Lib.dll` and `TraceReloggerLib.dll`; its Windows natives (`msdia140.dll`, `KernelTraceControl.dll`), which reading EventPipe never loads, are left out of every publish (`Passenger.App.csproj`) | MIT | © Microsoft Corporation. All rights reserved. |
| `Porta.Pty` | the terminal's pseudo-terminal, with its native forkpty shim (`libporta_pty`) | MIT | Tom Laird-McConnell All Rights Reserved |
| `Microsoft.Windows.Console.ConPTY` | Porta.Pty's console host (`conpty.dll`, `OpenConsole.exe`), Windows only | MIT | © Microsoft Corporation |
| `Patina.Annotations` | the ownership attributes Porta.Pty's code is marked with | MIT | Tom Laird-McConnell All Rights Reserved |
| `Microsoft.Diagnostics.DbgShim`, `Microsoft.Diagnostics.DbgShim.osx-arm64`, `Microsoft.Diagnostics.DbgShim.osx-x64`, `Microsoft.Diagnostics.DbgShim.win-x64`, `Microsoft.Diagnostics.DbgShim.win-arm64`, `Microsoft.Diagnostics.DbgShim.win-x86`, `Microsoft.Diagnostics.DbgShim.linux-x64`, `Microsoft.Diagnostics.DbgShim.linux-arm64` | the debugger's way into a runtime (dbgshim), one native per system, and on Windows the hosts' own in the debugger's hosts for other processors | MIT | © Microsoft Corporation. All rights reserved. |
| `Microsoft.DiaSymReader` | the expression compiler's | MIT | © Microsoft Corporation. All rights reserved. |
| `ICSharpCode.Decompiler` | ILSpy's decompiler: the debugger's frames without source, and a library's type opened from XAML | MIT | Copyright 2011-2026 AlphaSierraPapa |
| `MP.Microsoft.CodeAnalysis.CSharp.ExpressionEvaluator.ExpressionCompiler`, `MP.Microsoft.CodeAnalysis.ExpressionEvaluator.ExpressionCompiler` | Roslyn's expression compiler, packed from Roslyn's source by MattParkerDev (https://github.com/MattParkerDev/roslyn, branch custom-ee-5.9.0) | MIT | no copyright line; its authors: .NET Foundation and contributors |
| `ZLinq` | the debugger's queries | MIT | © Cysharp, Inc. |
| `Velopack` | the Windows install's hooks, which register and remove the file types Passenger opens as it is installed, updated and uninstalled, and its updates: the UpdateManager that downloads a newer release's package from its feed and checks its size and SHA-256 | MIT | Copyright © Velopack Ltd. All rights reserved. |
| `vpk` | in the Windows installer, Velopack's own programs, written in Rust with open-source crates: `Setup.exe` (the installer itself), and in the install `Update.exe` (which installs an update once Passenger has closed, and uninstalls it from Settings > Apps) and a `Passenger.exe` that starts `current\Passenger.exe` | MIT | Copyright © Velopack Ltd. All rights reserved. |

### Inside `coverage/`

Coverlet's collector and console carry these packages' assemblies beside their own (and Coverlet's own `coverlet.core`,
built with them under its MIT), at the versions their `.deps.json` files name. What each package says of itself on
nuget.org:

| Package | Licence | Copyright |
|---|---|---|
| `Microsoft.Bcl.AsyncInterfaces`, `Microsoft.Bcl.Cryptography`, `Microsoft.Extensions.DependencyInjection`, `Microsoft.Extensions.DependencyInjection.Abstractions`, `Microsoft.Extensions.DependencyModel`, `Microsoft.Extensions.FileSystemGlobbing`, `Microsoft.TestPlatform.ObjectModel`, `System.CommandLine`, `System.Formats.Asn1`, `System.IO.Pipelines`, `System.Security.Cryptography.Pkcs`, `System.Text.Encodings.Web`, `System.Text.Json` | MIT | © Microsoft Corporation. All rights reserved. |
| `NuGet.Frameworks`, `NuGet.Versioning` | Apache-2.0 | © Microsoft Corporation. All rights reserved. |
| `Mono.Cecil` | MIT | no copyright line; its author: Jb Evain |

### Inside `roslyn/`

Roslyn's language server carries these packages' assemblies in its own package, which Microsoft gives as a whole under
MIT with the `ThirdPartyNotices.rtf` copied beside them. Its Razor support (`Microsoft.CodeAnalysis.Razor.Compiler`,
`.Razor.Workspaces`, `.Remote.Razor`, `Microsoft.VisualStudioCode.RazorExtension`,
`Microsoft.AspNetCore.Razor.Utilities.Shared`) is Roslyn's own, built in the Roslyn repository with the server, so the
package's MIT is its licence; it is what colours, completes, checks, navigates, renames and formats .razor and .cshtml
files in Passenger, cohosted in the server, and nothing of it comes from VS Code's C# extension. What each package says
of itself on nuget.org, at the version the server's `.deps.json` names, or, for a version not published there, what its
releases there say:

| Package | Licence | Copyright |
|---|---|---|
| `Microsoft.Bcl.AsyncInterfaces`, `Microsoft.Build.Framework`, `Microsoft.Build.Locator`, `Microsoft.CodeAnalysis.Elfie`, `Microsoft.DiaSymReader`, `Microsoft.Extensions.Configuration`, `Microsoft.Extensions.Configuration.Abstractions`, `Microsoft.Extensions.Configuration.Binder`, `Microsoft.Extensions.DependencyInjection`, `Microsoft.Extensions.DependencyInjection.Abstractions`, `Microsoft.Extensions.FileSystemGlobbing`, `Microsoft.Extensions.Logging`, `Microsoft.Extensions.Logging.Abstractions`, `Microsoft.Extensions.Logging.Configuration`, `Microsoft.Extensions.Logging.Console`, `Microsoft.Extensions.Options`, `Microsoft.Extensions.Options.ConfigurationExtensions`, `Microsoft.Extensions.Primitives`, `Microsoft.NET.StringTools`, `Microsoft.TestPlatform.ObjectModel`, `Microsoft.TestPlatform.TranslationLayer`, `Microsoft.VisualStudio.SolutionPersistence`, `Microsoft.VisualStudio.Threading.Only`, `System.CodeDom`, `System.ComponentModel.Composition`, `System.Composition.AttributedModel`, `System.Composition.Convention`, `System.Composition.Hosting`, `System.Composition.Runtime`, `System.Composition.TypedParts`, `System.Configuration.ConfigurationManager`, `System.Diagnostics.EventLog`, `System.Diagnostics.PerformanceCounter`, `System.Management`, `System.Security.Cryptography.Pkcs`, `System.Security.Cryptography.ProtectedData`, `System.Security.Permissions`, `System.Windows.Extensions` | MIT | © Microsoft Corporation. All rights reserved. |
| `Microsoft.ServiceHub.Framework` (4.11.156), `Microsoft.VisualStudio.Composition` (18.9.89), `Microsoft.VisualStudio.Validation` (18.7.19), `StreamJsonRpc` (2.26.114), `System.CommandLine` (3.0.0-rtm.26480.105): versions not on nuget.org | MIT (their releases there) | © Microsoft Corporation. All rights reserved. |
| `NuGet.Common`, `NuGet.Configuration`, `NuGet.DependencyResolver.Core`, `NuGet.Frameworks`, `NuGet.LibraryModel`, `NuGet.Packaging`, `NuGet.ProjectModel`, `NuGet.Protocol`, `NuGet.Versioning` (8.0.0-rc.48205, a version not on nuget.org, whose releases there are Apache-2.0) | Apache-2.0 | © Microsoft Corporation. All rights reserved. |
| `Humanizer.Core` | MIT | Copyright (c) .NET Foundation and Contributors |
| `ICSharpCode.Decompiler` (9.1.0.7988) | MIT | Copyright 2011-2025 AlphaSierraPapa |
| `MessagePack`, `MessagePack.Annotations` | MIT | © Yoshifumi Kawai and contributors. All rights reserved. |
| `Nerdbank.MessagePack`, `Nerdbank.Streams` | MIT | © Andrew Arnott. All rights reserved. |
| `Newtonsoft.Json` (13.0.4) | MIT | Copyright © James Newton-King 2008 |
| `PolyType` | MIT | 2024, Eirik Tsarpalis |
| `SQLitePCLRaw.bundle_green`, `SQLitePCLRaw.core`, `SQLitePCLRaw.lib.e_sqlite3` (SQLite, which is in the public domain, as the native `libe_sqlite3`), `SQLitePCLRaw.provider.dynamic_cdecl`, `SQLitePCLRaw.provider.e_sqlite3` | Apache-2.0 | Copyright 2014-2024 SourceGear, LLC |
| `Microsoft.VisualStudio.Telemetry` (18.3.193, not on nuget.org) | not open source: its releases there link the Microsoft Visual Studio Telemetry license terms (https://visualstudio.microsoft.com/license-terms/mt736442/) | © Microsoft Corporation. All rights reserved. |
| `Microsoft.VisualStudio.Utilities.Internal` (16.3.170, not on nuget.org) | not open source: its releases there link the Microsoft Visual Studio Internal Utilities license terms (https://visualstudio.microsoft.com/license-terms/mt736439/) | © Microsoft Corporation. All rights reserved. |

The package carries six assemblies under Visual Studio's terms rather than an open-source licence. Which of them the
server loads was found by logging every assembly each server and build host loaded through Passenger's C# tests (startup,
projects and solutions opened, completion, hover, signature help, pulled diagnostics, colours, definitions, usages,
renames, code actions and fixes, formatting, inlay hints), by reading Roslyn's source at the package's commit
(dotnet/roslyn dc1db3e7, the 5.11.0 package's), and by running those tests without each; the 5.13.0-1.26514.10 package
(d82b7f7d) carries the same six.

Left out of `roslyn/` (`RoslynServerLeftOut` in `src/Passenger.Lsp/RoslynServer.targets`, with their satellite
resources; the build fails if the package stops carrying one, and a test checks that none is beside the server and that
the server never looks for one), since no path Passenger takes loads them:

- `Microsoft.ServiceHub.Client` (4.6.3200; the Visual Studio Add-ons and Extensions terms): Visual Studio's ServiceHub
  client, used only by its out-of-process host (`ServiceHubRemoteHostClient`). The server reads it only because it
  searches every `Microsoft.ServiceHub*` file beside it for MEF parts, and it has none the server uses.
- `Microsoft.VisualStudio.Debugger.Contracts` (18.3.0-beta.26461.1) and `Microsoft.VisualStudio.RpcContracts` (18.12.772),
  under the same terms: Visual Studio's Hot Reload logging and RPC contracts, used only by Roslyn's ServiceHub host
  (`Microsoft.CodeAnalysis.Remote.ServiceHub`), which the server never loaded on any of those paths.
- `Microsoft.VisualStudio.RemoteControl` (16.3.52; the Telemetry terms, mt736442): Visual Studio Telemetry's client for
  remote settings, experiments and its manifest, which a session loads as it starts and which no server loaded on any of
  those paths (the telemetry session Razor makes, below, is never started, and the server's own is cut off, below).

Kept: `Microsoft.VisualStudio.Telemetry` and `Microsoft.VisualStudio.Utilities.Internal`, which the server's own Razor
support needs. It is in the server's MEF composition whenever `Microsoft.VisualStudioCode.RazorExtension.dll` is beside
it, and no option turns it off. Its telemetry reporter derives from a class that takes a Visual Studio telemetry session,
so without Telemetry the composition has errors and is never cached, Razor's start fails with an error in the server's
log at every start, and a server whose composition was cached with Telemetry fails at `initialized` and loads no project;
leaving out the Razor extension too only moves the error to the server's own part that implements one of its interfaces.
At `initialized` Razor's in-process services create Visual Studio Telemetry's default session, which loads
Utilities.Internal; nothing in the server starts that session, which it must be to send anything (`--telemetryLevel off`
governs only Roslyn's own telemetry, which goes nowhere without C# Dev Kit).

Changed: `Microsoft.CodeAnalysis.LanguageServer.dll`, the server's own (MIT), is carried as `tools/Passenger.RoslynPatch`
writes it at build: its `LanguageServerTelemetry.CreateSession` returns no session, as it does when the server is given no
telemetry level, and the assembly is IL alone, without its ReadyToRun code. Every server from 5.12.0-1.26475.2 until one
carrying dotnet/roslyn#86130 makes Visual Studio Telemetry's default session and starts it from its `Main` whatever
`--telemetryLevel` says, which would load RemoteControl and keep files under the user's folder. The build fails if any
other method of the server's assemblies makes or starts a session, but the two the tool names: ServiceHub's, which the
server never runs, and Razor's reporter, whose session nothing starts.

### Inside `fsautocomplete/`

FsAutoComplete carries these packages' assemblies beside its own, at the versions its `.deps.json` names, one copy for
every system (but Windows' own `System.Management`, carried in Windows' packages alone), run by the dotnet the folder's
projects take. What each package says of itself on nuget.org, or, where its package states no licence, its repository's
licence:

| Package | Licence | Copyright |
|---|---|---|
| `FSharp.Compiler.Service`, `FSharp.Core`, `Microsoft.Bcl.AsyncInterfaces`, `Microsoft.CodeAnalysis.Common`, `Microsoft.CodeAnalysis.CSharp`, `Microsoft.CodeAnalysis.CSharp.Workspaces`, `Microsoft.CodeAnalysis.VisualBasic`, `Microsoft.CodeAnalysis.VisualBasic.Workspaces`, `Microsoft.CodeAnalysis.Workspaces.Common`, `Microsoft.Extensions.Caching.Abstractions`, `Microsoft.Extensions.Caching.Memory`, `Microsoft.Extensions.Configuration`, `Microsoft.Extensions.Configuration.Abstractions`, `Microsoft.Extensions.Configuration.Binder`, `Microsoft.Extensions.DependencyInjection`, `Microsoft.Extensions.DependencyInjection.Abstractions`, `Microsoft.Extensions.Diagnostics.Abstractions`, `Microsoft.Extensions.Logging`, `Microsoft.Extensions.Logging.Abstractions`, `Microsoft.Extensions.Logging.Configuration`, `Microsoft.Extensions.Options`, `Microsoft.Extensions.Options.ConfigurationExtensions`, `Microsoft.Extensions.Primitives`, `Microsoft.TestPlatform.ObjectModel`, `Microsoft.TestPlatform.TranslationLayer`, `Microsoft.VisualStudio.SolutionPersistence`, `Microsoft.VisualStudio.Threading.Only`, `Microsoft.VisualStudio.Validation`, `StreamJsonRpc`, `System.CommandLine`, `System.Composition.AttributedModel`, `System.Composition.Convention`, `System.Composition.Hosting`, `System.Composition.Runtime`, `System.Composition.TypedParts`, `System.Management` | MIT | © Microsoft Corporation. All rights reserved. |
| `CliWrap` | MIT | Copyright (C) Oleksii Holub |
| `CommunityToolkit.HighPerformance` | MIT | (c) .NET Foundation and Contributors. All rights reserved. |
| `Destructurama.FSharp` | Apache-2.0 | Copyright © Serilog Contributors 2019-2024 |
| `Fantomas.Client` | Apache-2.0 | Copyright © 2026, Florian Verdonck, Jindřich Ivánek, David Schaefer |
| `FSharp.Analyzers.SDK` | MIT | Copyright 2019 Lambda Factory |
| `FSharp.Control.Reactive` | MIT (its package's LICENSE.txt) | Copyright (c) 2022 FSharp.Control.Reactive Project, Portions Copyright (c) 2022 Ryan Riley, Steffen Forkmann |
| `FSharp.Data.Adaptive` | MIT (its repository's LICENSE, which its package links) | Copyright (c) 2019 Aardvark Platform |
| `FSharp.UMX` | MIT (its repository's, fsprojects/FSharp.UMX) | Copyright (c) 2018-9 Eirik Tsarpalis |
| `FsToolkit.ErrorHandling`, `FsToolkit.ErrorHandling.TaskResult` | MIT | Copyright © 2018-23, demystifyfp, TheAngryByrd |
| `Google.Protobuf` | BSD-3-Clause | Copyright 2015, Google Inc. |
| `Grpc.Core.Api`, `Grpc.Net.Client`, `Grpc.Net.Common` | Apache-2.0 | Copyright 2019 The gRPC Authors |
| `Humanizer.Core` | MIT | Copyright (c) .NET Foundation and Contributors |
| `IcedTasks` | MIT (its package's LICENSE.md) | no copyright line; its author: TheAngryByrd |
| `ICSharpCode.Decompiler` | MIT | Copyright 2011-2026 AlphaSierraPapa |
| `Ionide.LanguageServerProtocol` | MIT | no copyright line; its authors: chethusk, Krzysztof-Cieslak |
| `Ionide.ProjInfo`, `Ionide.ProjInfo.FCS`, `Ionide.ProjInfo.ProjectSystem` | MIT | no copyright line; its authors: Krzysztof Cieslak, Enrico Sada, Chet Husk, Jimmy Byrd |
| `LinkDotNet.StringBuilder` | MIT (its repository's, linkdotnet/StringBuilder) | Copyright (c) 2022 Steven Giesel |
| `McMaster.NETCore.Plugins` | Apache-2.0 | Copyright © Nate McMaster |
| `MessagePack`, `MessagePack.Annotations` | MIT | © Yoshifumi Kawai and contributors. All rights reserved. |
| `Nerdbank.MessagePack`, `Nerdbank.Streams` | MIT | © Andrew Arnott. All rights reserved. |
| `Newtonsoft.Json` | MIT | Copyright © James Newton-King 2008 |
| `OpenTelemetry`, `OpenTelemetry.Api`, `OpenTelemetry.Api.ProviderBuilderExtensions`, `OpenTelemetry.Exporter.OpenTelemetryProtocol`, `OpenTelemetry.Instrumentation.Runtime` | Apache-2.0 | Copyright The OpenTelemetry Authors |
| `PolyType` | MIT | 2024, Eirik Tsarpalis |
| `SemanticVersioning` | MIT (its package's LICENSE) | Copyright Adam Reeve |
| `Serilog`, `Serilog.Extensions.Logging`, `Serilog.Sinks.Async`, `Serilog.Sinks.Console`, `Serilog.Sinks.File` | Apache-2.0 | Copyright © Serilog Contributors |
| `System.Reactive` | MIT | Copyright (c) .NET Foundation and Contributors. |

### Inside `web/`

The language servers of JavaScript, TypeScript, HTML, CSS, JSON, Dockerfiles and YAML, npm packages of plain JavaScript
that run on the machine's Node.js, one copy for every system. `src/Passenger.Lsp/WebServers/package.json` pins the servers and
`package-lock.json` every package they bring, each with its tarball's sha512, which the build checks as it unpacks them
(`tools/Passenger.NodePackages`, run by `src/Passenger.Lsp/WebServers.targets`); nothing is downloaded as the app runs.
They are carried in one archive of their node_modules (`web/node_modules.tar.gz`, its SHA-256 beside it), which Passenger
unpacks into its cache the first time a server is wanted, as their tarballs hold them, less the HTML server's own TypeScript's tsserver, tsc and translated
messages, which it never loads. Each package is named here by its npm name, with the licence its package.json states and
the copyright line its licence file carries (else its author); the app's notices carry each one's licence file whole,
and the notices TypeScript (`ThirdPartyNoticeText.txt`) and VS Code's protocol libraries (`thirdpartynotices.txt`)
carry of their own. `tools/check-notices.py` fails naming any package the lock file pins that is not named here.

| Package | In Passenger | Licence | Copyright |
|---|---|---|---|
| `typescript-language-server` | the TypeScript and JavaScript language server, over TypeScript's own tsserver (a project's own `node_modules/typescript` when it has one) | Apache-2.0 | Copyright (c) 2015 - present Microsoft Corporation |
| `typescript` (6.0.3, and 4.9.5 under vscode-langservers-extracted) | TypeScript's compiler and tsserver for a project without its own; the HTML server's for a page's scripts | Apache-2.0 | no copyright line; its author: Microsoft Corp. |
| `vscode-langservers-extracted` | VS Code's HTML, CSS, JSON and ESLint language servers, as extracted from VS Code and vscode-eslint (the ESLint server runs a project's own eslint package; its Markdown server, carried with them, is not run) | MIT | Copyright (c) 2020 hrsh7th |
| `vscode-css-languageservice`, `vscode-html-languageservice`, `vscode-json-languageservice`, `jsonc-parser`, `request-light`, `vscode-uri` | the servers' language services | MIT | Copyright (c) Microsoft |
| `vscode-languageserver`, `vscode-languageserver-protocol`, `vscode-languageserver-types`, `vscode-languageserver-textdocument`, `vscode-jsonrpc`, `vscode-nls`, `vscode-markdown-languageservice` | the servers' side of the Language Server Protocol | MIT | Copyright (c) Microsoft Corporation |
| `@vscode/l10n` | the servers' messages | MIT | no copyright line; its author: Microsoft Corporation |
| `core-js` | the extracted servers' JavaScript library | MIT | Copyright (c) 2013–2025 Denis Pushkarev (zloirock.ru) |
| `regenerator-runtime` | the extracted servers' generators | MIT | Copyright (c) 2014-present, Facebook, Inc. |
| `semver` | version ranges | ISC | Copyright (c) Isaac Z. Schlueter and Contributors |
| `node-html-parser` | the Markdown service's HTML | MIT | Copyright 2019 Tao Qiufeng |
| `css-select`, `css-what`, `domelementtype`, `domhandler`, `domutils`, `entities`, `nth-check` | node-html-parser's | BSD-2-Clause | Copyright (c) Felix Böhm |
| `boolbase` | css-select's | ISC | no copyright line; its author: Felix Boehm |
| `dom-serializer` | domutils' | MIT | Copyright (c) 2014 The cheeriojs contributors |
| `he` | node-html-parser's | MIT | Copyright Mathias Bynens |
| `picomatch` | the Markdown service's and the YAML server's globs | MIT | Copyright (c) 2017-present, Jon Schlinkert. |
| `dockerfile-language-server-nodejs` | the Dockerfile language server | MIT | Copyright (c) 2017 Remy Suen |
| `dockerfile-language-service`, `dockerfile-utils` | the Dockerfile server's language service and checks | MIT | Copyright (c) 2018 Remy Suen (dockerfile-utils: 2017) |
| `dockerfile-ast` | the Dockerfile server's parser | MIT | Copyright (c) 2017-2021 Remy Suen |
| `yaml-language-server` | the YAML language server, a compose file's checks and completion by the Compose specification's schema | MIT | Copyright (c) 2017 Red Hat Inc. and others. |
| `yaml` | the YAML server's parser | ISC | Copyright Eemeli Aro <eemeli@gmail.com> |
| `prettier` | the YAML server's formatter | MIT | Copyright © James Long and contributors |
| `ajv`, `ajv-draft-04`, `ajv-i18n`, `fast-deep-equal`, `json-schema-traverse` | the YAML server's JSON schema checks | MIT | Copyright (c) 2015-2021 Evgeny Poberezkin |
| `fast-uri` | ajv's URIs | BSD-3-Clause | Copyright (c) 2011-2021, Gary Court until https://github.com/garycourt/uri-js/commit/a1acf730b4bba3f1097c9f52e7d9d3aba8cdcaae |
| `require-from-string` | ajv's | MIT | Copyright (c) Vsevolod Strukchinsky <floatdrop@gmail.com> (github.com/floatdrop) |

## In the container tools

What `just container-tools` makes and each release carries as `Passenger-container-tools-<rid>.tar.gz`
(`src/Passenger.ContainerTools`, for linux-x64, linux-arm64, linux-musl-x64 and linux-musl-arm64): `passenger-tools`,
which Passenger copies into or mounts in a Linux container to debug and profile the .NET programs there, self-contained,
with `LICENSE.txt` and notices of its own beside it, `THIRD-PARTY-NOTICES.txt`, written at its build by
`tools/Passenger.Notices` from the packages its `.deps.json` names (each one's copyright, licence text and own notices),
then the debugger's copied source below (SharpDbg and ICorDebugSharp, ILSpy's and ClrDebug's code). The app never
carries them. `tools/check-notices.py` fails naming any package they carry on one of their systems that is not named
here.

| Package | In the container tools | Licence | Copyright |
|---|---|---|---|
| The .NET runtime (`Microsoft.NETCore.App.Runtime.linux-x64`, `Microsoft.NETCore.App.Runtime.linux-arm64`, `Microsoft.NETCore.App.Runtime.linux-musl-x64`, `Microsoft.NETCore.App.Runtime.linux-musl-arm64`) | the runtime pack of the tools' system, which they run on whatever .NET the container has, or none | MIT | © Microsoft Corporation. All rights reserved. |
| `Microsoft.Diagnostics.DbgShim`, `Microsoft.Diagnostics.DbgShim.linux-x64`, `Microsoft.Diagnostics.DbgShim.linux-arm64`, `Microsoft.Diagnostics.DbgShim.linux-musl-x64`, `Microsoft.Diagnostics.DbgShim.linux-musl-arm64` | the debugger's way into a runtime (`libdbgshim.so`), the tools' system's alone: on a musl system musl's own (`KeepMuslDbgShim` in the tools' project, since the glibc one needs ld-linux, which Alpine lacks) | MIT | © Microsoft Corporation. All rights reserved. |
| `Microsoft.Diagnostics.NETCore.Client` | the diagnostic port: the debugger's attach and the profiler's recording, in the container | MIT | © Microsoft Corporation. All rights reserved. |
| `Microsoft.Diagnostics.Runtime` | ClrMD, reading a heap snapshot in the container with its runtime's own DAC | MIT | © Microsoft Corporation. All rights reserved. |
| `Azure.Identity`, `Azure.Core`, `System.ClientModel`, `System.Memory.Data`, `Microsoft.Identity.Client`, `Microsoft.Identity.Client.Extensions.Msal`, `Microsoft.IdentityModel.Abstractions`, `Microsoft.Security.AntiSSRF`, `Microsoft.Bcl.AsyncInterfaces` | ClrMD's, carried as the app carries them (above) | MIT | © Microsoft Corporation. All rights reserved. |
| `System.Security.Cryptography.ProtectedData` (4.5.0) | the Azure sign-in's (MSAL's), which ClrMD never asks for | MIT (its package's `LICENSE.TXT`; its nuspec names only the licence's URL) | © Microsoft Corporation. All rights reserved. |
| `Microsoft.Diagnostics.Tracing.TraceEvent` | the profiler's EventPipe providers and their events, with its COM interop assemblies `Dia2Lib.dll` and `TraceReloggerLib.dll`; no Windows native | MIT | © Microsoft Corporation. All rights reserved. |
| `Microsoft.CodeAnalysis.CSharp`, `Microsoft.CodeAnalysis.Common`, `Microsoft.DiaSymReader` | the debugger's expressions | MIT | © Microsoft Corporation. All rights reserved. |
| `MP.Microsoft.CodeAnalysis.CSharp.ExpressionEvaluator.ExpressionCompiler`, `MP.Microsoft.CodeAnalysis.ExpressionEvaluator.ExpressionCompiler` | Roslyn's expression compiler, as in the app | MIT | no copyright line; its authors: .NET Foundation and contributors |
| `ICSharpCode.Decompiler` | ILSpy's decompiler: the debugger's frames without source | MIT | Copyright 2011-2026 AlphaSierraPapa |
| `ZLinq` | the debugger's queries | MIT | © Cysharp, Inc. |

## In a Windows Forms app off Windows

The `Passenger.WindowsForms` package (`src/Passenger.FormsPackage`) puts beside an app on macOS and Linux what Passenger itself has above for
Windows Forms (its own assemblies, Avalonia, SkiaSharp and HarfBuzzSharp), and carries its own `THIRD-PARTY-NOTICES.txt`, written as it is
packed. What follows it puts beside one that has SQL Server's client, to stand for SQL Server LocalDB there
(`src/Passenger.WindowsForms.SqlServer`); an app without one has none of it.

| Package | In the app | Licence | Copyright |
|---|---|---|---|
| `Microsoft.SqlServer.TransactSql.ScriptDom` | Microsoft's own reader of SQL Server's language, which the app's statements go through | MIT | © Microsoft Corporation. All rights reserved. |
| `SQLite` | the store its databases are kept in: SQLite's native library for the app's system | public domain (the package's LICENSE.txt: "SQLite is Public Domain", https://sqlite.org/copyright.html) | Copyright 2014-2026 SourceGear, LLC (the package's builds) |

## In the package Passenger.AotLinker

What a publish with native AOT for Windows links with (`src/Passenger.AotLinker`). It is in no copy of Passenger; the package carries each
licence whole in its `licenses/` folder.

| Part | In the package | Licence | Copyright |
|---|---|---|---|
| LLVM's lld 23.1.8 | the linker, `lld-link.exe`, built from LLVM's own release without its optimizer (`src/Passenger.AotLinker/linker`) | Apache-2.0 WITH LLVM-exception; in it Henry Spencer's regular expressions, xxHash (BSD-2-Clause), BLAKE3 (CC0-1.0 or Apache-2.0) and Unicode's conversions, each under its own terms there | the LLVM Project's contributors; Copyright 1992, 1993, 1994 Henry Spencer; Copyright (C) 2012-2023, Yann Collet; the BLAKE3 team; Copyright © 1991-2015 Unicode, Inc. |
| AotAnywhere's `aotanywhere-msvc-glue.c` | `new` and `delete`, the stack checks and the load configuration of the start-up code, ported to Rust (`src/Passenger.AotLinker/src/lib.rs`) | MIT | Copyright (c) Michal Strehovsky (original PublishAotCross); Copyright (c) 2025-2026 Stuart Lang (AotAnywhere) |

## Building and testing only

Packages the build or the tests use that no app carries.

| Package | In Passenger | Licence | Copyright |
|---|---|---|---|
| `Avalonia.BuildServices` | Avalonia's build task, whose telemetry `AVALONIA_TELEMETRY_OPTOUT` turns off (the README says how) | MIT | Copyright 2023-2026 © The AvaloniaUI Project |
| `Microsoft.CodeAnalysis.Analyzers` | Roslyn's analyzers, which come with Microsoft.CodeAnalysis.Common | MIT | © Microsoft Corporation. All rights reserved. |
| `Krafs.Publicizer` | the debugger's build | MIT | © Krafs 2024 |
| `Microsoft.Build`, `Microsoft.Build.Framework`, `Microsoft.NET.StringTools`, `System.Configuration.ConfigurationManager`, `System.Diagnostics.EventLog`, `System.Reflection.MetadataLoadContext`, `System.Security.Cryptography.ProtectedData` | the project host's build: MSBuild's API and what it depends on, compiled against and never carried, since the host runs the installed SDK's own MSBuild (`src/Passenger.Host`) | MIT | © Microsoft Corporation. All rights reserved. |
| `Microsoft.CodeAnalysis.BannedApiAnalyzers` | the build: the calls Passenger's own code may not make, and the entry points a test may not call | MIT | © Microsoft Corporation. All rights reserved. |
| `Microsoft.NETCore.Platforms`, `System.Buffers`, `System.Collections.Immutable`, `System.Memory`, `System.Numerics.Vectors`, `System.Reflection.Metadata`, `System.Runtime.CompilerServices.Unsafe`, `System.Text.Encoding.CodePages`, `System.Threading.Channels`, `System.Threading.Tasks.Extensions` | the build: what Passenger's own analyzers (src/Passenger.Analyzers) and those of its Windows Forms package (src/Passenger.WindowsForms.Analyzers, .Fixes), compiled for netstandard2.0 against Roslyn, depend on | MIT | © Microsoft Corporation. All rights reserved. |
| `NETStandard.Library` | the build: netstandard2.0's library, which Passenger's own analyzers are compiled against | MIT | Copyright (c) .NET Foundation and Contributors |
| `xunit.v3`, `xunit.v3.assert`, `xunit.v3.common`, `xunit.v3.core.mtp-v1`, `xunit.v3.extensibility.core`, `xunit.v3.mtp-v1`, `xunit.v3.runner.common`, `xunit.v3.runner.inproc.console`, `xunit.analyzers`, `xunit.runner.visualstudio` | the tests | Apache-2.0 | Copyright (C) .NET Foundation |
| `Avalonia.Headless.XUnit` | the tests on Avalonia's headless platform | MIT | Copyright 2013-2026 © The AvaloniaUI Project |
| `Reqnroll` | Reqnroll's own argument converter, run in-process by the unit tests as the reference a step's argument conversion is held to; Passenger never carries it | BSD-3-Clause | Copyright © Reqnroll |
| `Cucumber.HtmlFormatter` | Reqnroll's dependency in the unit tests; Passenger never carries it | MIT | Copyright © Cucumber Ltd |
| `fantomas` | the F# formatter, a dotnet tool, which the F# tests' folder names in its tool manifest for F#'s language server to lay its code out with: downloaded for the tests' package cache (tests/FSharpGraphs); Passenger never carries it | Apache-2.0 | Copyright © 2026, Florian Verdonck, Jindřich Ivánek, David Schaefer |
| `EntityFramework` | Entity Framework 6, on which the test of a model's templates builds a project, downloaded for the tests' package cache (tests/EfGraphs); Passenger never carries it | MIT | © Microsoft Corporation. All rights reserved. |
| `Avalonia.Fonts.Inter` | Inter 3.019, which `Avalonia.Headless` names and the tests' Avalonia apps take; the app leaves its files out and carries its own Inter (below) | MIT | Copyright 2013-2026 © The AvaloniaUI Project |
| `Avalonia.Templates` | Avalonia's dotnet new templates, downloaded for the tests' local feed, from which they install them as New Solution does (`AvaloniaApp.Feed`); Passenger never carries them, and installs them only when asked. The package names no licence; its repository's (AvaloniaUI/Avalonia.Templates) is MIT | MIT | Copyright (c) 2023 .NET Foundation and Contributors All Rights Reserved |
| `Avalonia.Themes.Fluent2` | the Fluent 2 theme Avalonia's templates give an app they make, restored for the tests' package cache (tests/AvaloniaGraphs); Passenger never carries it | MIT | Copyright 2013-2026 © The AvaloniaUI Project |
| `CommunityToolkit.Mvvm` | the MVVM Toolkit at the version Avalonia's MVVM template writes, downloaded for the tests' package cache, which an app of theirs restores with its generators; Passenger never carries it | MIT | (c) .NET Foundation and Contributors. All rights reserved. |
| `ReactiveUI`, `ReactiveUI.Core`, `Splat`, `Splat.Builder`, `Splat.Core`, `Splat.Logging` | ReactiveUI and what it depends on, whose view models the XAML tests' Avalonia apps bind to: restored for the tests' package cache (tests/AvaloniaGraphs); Passenger never carries them | MIT | Copyright (c) .NET Foundation and Contributors |
| `ReactiveUI.SourceGenerators`, `ReactiveUI.Binding` | ReactiveUI's source generators, which make the `[Reactive]` properties and `[ReactiveCommand]` commands those apps bind to, and its bindings: restored for the tests' package cache (tests/AvaloniaGraphs); Passenger never carries them | MIT | Copyright (c) 2026 ReactiveUI and Contributors |
| `ReactiveUI.Disposables`, `ReactiveUI.Primitives`, `ReactiveUI.Primitives.Core` | ReactiveUI's dependencies, restored for the tests' package cache (tests/AvaloniaGraphs) | MIT | Copyright (c) ReactiveUI Association Inc 2026 |
| `Aspire.ProjectTemplates` | Official Aspire starter templates, downloaded for the tests' private template hive; not shipped | MIT | © Microsoft Corporation. All rights reserved. |
| `Aspire.Hosting`, `Aspire.Hosting.AppHost`, `Aspire.Hosting.Dotnet`, `Aspire.AppHost.Sdk`, `Aspire.Dashboard.Sdk.linux-x64`, `Aspire.Dashboard.Sdk.linux-arm64`, `Aspire.Dashboard.Sdk.osx-x64`, `Aspire.Dashboard.Sdk.osx-arm64`, `Aspire.Dashboard.Sdk.win-x64`, `Aspire.Dashboard.Sdk.win-arm64`, `Aspire.Hosting.Orchestration.linux-x64`, `Aspire.Hosting.Orchestration.linux-arm64`, `Aspire.Hosting.Orchestration.osx-x64`, `Aspire.Hosting.Orchestration.osx-arm64`, `Aspire.Hosting.Orchestration.win-x64`, `Aspire.Hosting.Orchestration.win-arm64`, `Aspire.Cli.linux-x64`, `Aspire.Cli.linux-arm64`, `Aspire.Cli.osx-x64`, `Aspire.Cli.osx-arm64`, `Aspire.Hosting.CodeGeneration.TypeScript`, `Aspire.TypeSystem` | official starters' hosting and build tools, restored for the tests' local feed, the aspire CLI the tests run in a home of their own, and what that CLI generates a TypeScript AppHost's SDK with, restored for the tests' package cache (tests/AspireGraphs), never carried by Passenger | MIT | © Microsoft Corporation. All rights reserved. |
| `Microsoft.AspNetCore.OpenApi`, `Microsoft.Extensions.AmbientMetadata.Application`, `Microsoft.Extensions.ApiDescription.Server`, `Microsoft.Extensions.Compliance.Abstractions`, `Microsoft.Extensions.DependencyInjection.AutoActivation`, `Microsoft.Extensions.Diagnostics.ExceptionSummarization`, `Microsoft.Extensions.Http.Diagnostics`, `Microsoft.Extensions.Http.Resilience`, `Microsoft.Extensions.Resilience`, `Microsoft.Extensions.ServiceDiscovery`, `Microsoft.Extensions.ServiceDiscovery.Abstractions`, `Microsoft.Extensions.Telemetry`, `Microsoft.Extensions.Telemetry.Abstractions`, `Microsoft.OpenApi`, `Microsoft.Win32.SystemEvents`, `System.IO.Hashing` | official starters' dependencies, restored for the tests' local feed | MIT | © Microsoft Corporation. All rights reserved. |
| `Microsoft.Extensions.Caching.Abstractions`, `Microsoft.Extensions.Configuration.CommandLine`, `Microsoft.Extensions.Configuration.EnvironmentVariables`, `Microsoft.Extensions.Configuration.FileExtensions`, `Microsoft.Extensions.Configuration.Json`, `Microsoft.Extensions.Configuration.UserSecrets`, `Microsoft.Extensions.Diagnostics`, `Microsoft.Extensions.Diagnostics.Abstractions`, `Microsoft.Extensions.Diagnostics.HealthChecks`, `Microsoft.Extensions.Diagnostics.HealthChecks.Abstractions`, `Microsoft.Extensions.FileProviders.Abstractions`, `Microsoft.Extensions.FileProviders.Physical`, `Microsoft.Extensions.Hosting`, `Microsoft.Extensions.Hosting.Abstractions`, `Microsoft.Extensions.Http`, `Microsoft.Extensions.Logging.Debug`, `Microsoft.Extensions.Logging.EventLog`, `Microsoft.Extensions.Logging.EventSource` | an AppHost's dependencies at the tests' target, which the test project's own restore prunes, restored for the tests' local feed (tests/AspireGraphs) | MIT | © Microsoft Corporation. All rights reserved. |
| `Grpc.AspNetCore`, `Grpc.AspNetCore.Server`, `Grpc.AspNetCore.Server.ClientFactory`, `Grpc.Net.ClientFactory` | Aspire hosting's gRPC server dependencies, restored for the tests' local feed | Apache-2.0 | Copyright 2019 gRPC Authors |
| `Grpc.Tools` | Aspire hosting's build-time protocol compiler, restored for the tests' local feed and never run; Passenger's own protocol C# is checked in (`just aspire-protocol`) | Apache-2.0 | Copyright 2018 The gRPC Authors |
| `ModelContextProtocol` | Aspire hosting's MCP dependency, restored for the tests' local feed | Apache-2.0 | © Model Context Protocol a Series of LF Projects, LLC. |
| `OpenTelemetry`, `OpenTelemetry.Api`, `OpenTelemetry.Api.ProviderBuilderExtensions`, `OpenTelemetry.Exporter.OpenTelemetryProtocol`, `OpenTelemetry.Extensions.Hosting`, `OpenTelemetry.Instrumentation.AspNetCore`, `OpenTelemetry.Instrumentation.Http`, `OpenTelemetry.Instrumentation.Runtime` | official starters' telemetry dependencies, restored for the tests' local feed | Apache-2.0 | Copyright OpenTelemetry Authors |
| `Aspire.Hosting.Azure.Functions`, `Aspire.Hosting.Azure`, `Aspire.Hosting.Azure.Storage`, `Azure.Provisioning`, `Azure.Provisioning.KeyVault`, `Azure.Provisioning.Storage`, `Azure.ResourceManager`, `Azure.ResourceManager.Authorization`, `Azure.ResourceManager.KeyVault`, `Azure.ResourceManager.Resources.Deployments`, `Azure.Security.KeyVault.Secrets`, `Azure.Storage.Blobs`, `Azure.Storage.Common`, `Azure.Storage.Files.DataLake`, `Azure.Storage.Queues` | Aspire's Azure Functions hosting and what it depends on: the graph of the AppHost the Aspire Functions tests write, restored for the tests' local feed (tests/AspireGraphs); Passenger never carries them | MIT | © Microsoft Corporation. All rights reserved. |
| `AspNetCore.HealthChecks.Azure.Storage.Blobs`, `AspNetCore.HealthChecks.Azure.Storage.Queues` | Aspire's Azure Functions hosting's health checks, restored for the tests' local feed (tests/AspireGraphs) | Apache-2.0 | no copyright line; its authors: Xabaril Contributors |
| `Semver` | Aspire's Azure hosting's dependency, restored for the tests' local feed (tests/AspireGraphs) | MIT | Copyright © 2013-2024 Jeff Walker, Max Hauser |
| `Azure.Functions.Sdk`, `Microsoft.Azure.Functions.Worker`, `Microsoft.Azure.Functions.Worker.Core`, `Microsoft.Azure.Functions.Worker.Grpc`, `Microsoft.Azure.Functions.Worker.Extensions.Abstractions`, `Microsoft.Azure.Functions.Worker.Extensions.Http`, `Microsoft.Azure.Functions.Worker.Sdk.Analyzers`, `Microsoft.Azure.Functions.Worker.Sdk.Generators` | the Azure Functions app (.NET isolated worker) the Aspire Functions tests write, its MSBuild SDK and the analyzers and generators it adds: restored for the tests' local feed (tests/AspireGraphs); Passenger never carries them | MIT | © Microsoft Corporation. All rights reserved. |
| `AspNetCore.HealthChecks.Uris` | Aspire hosting's health checks, restored for the tests' local feed | Apache-2.0 | no copyright line; its authors: Xabaril Contributors |
| `KubernetesClient` | Aspire hosting's DCP client, restored for the tests' local feed | Apache-2.0 | 2017 The Kubernetes Project Authors |
| `Fractions` | Aspire hosting's dependency, restored for the tests' local feed | BSD-2-Clause (the package's license.txt) | Copyright (c) 2013-2022, Daniel Mueller; the nuspec states Copyright 2013-2023 Daniel Mueller |
| `Hex1b` | Aspire hosting's terminal dependency, restored for the tests' local feed | MIT | Copyright (c) 2024 Mitch Denny |
| `Polly.RateLimiting` | starters' resilience dependency, restored for the tests' local feed | BSD-3-Clause | Copyright (c) 2024, App vNext |
| `Polly.Core` | starters' resilience dependency, restored for the tests' local feed | BSD-3-Clause | Copyright (c) 2015-2026, App vNext |
| `Microsoft.EntityFrameworkCore`, `Microsoft.EntityFrameworkCore.Abstractions`, `Microsoft.EntityFrameworkCore.Analyzers`, `Microsoft.EntityFrameworkCore.Relational`, `Microsoft.EntityFrameworkCore.Sqlite`, `Microsoft.EntityFrameworkCore.Sqlite.Core`, `Microsoft.EntityFrameworkCore.Design`, `Microsoft.Extensions.Caching.Memory`, `Microsoft.Extensions.DependencyModel`, `Microsoft.CodeAnalysis.CSharp.Workspaces`, `Microsoft.CodeAnalysis.Workspaces.Common`, `Microsoft.CodeAnalysis.Workspaces.MSBuild`, `System.Composition` | EF Core with SQLite and the Design package dotnet ef loads, and what they depend on: the graph of the projects the Migrations window's tests write, restored for the tests' local feed (tests/EfGraphs), `Microsoft.Extensions.DependencyModel` also NUnit's adapter's dependency, downloaded for the tests' package cache (tests/UnitTestGraphs); the two Workspaces packages and System.Composition also the unit tests' Roslyn workspaces; Passenger never carries them | MIT | © Microsoft Corporation. All rights reserved. |
| `dotnet-ef` | EF Core's command-line tool at the tests' EF Core version, the one before and EF Core 11's, downloaded for the tests' local feed, from which the Migrations window's tests install it as a local tool; Passenger never carries it, and installs it only when asked | MIT | © Microsoft Corporation. All rights reserved. |
| `SQLitePCLRaw.config.e_sqlite3` | SQLite's configuration for EF Core 11's SQLite provider, restored for the tests' local feed (tests/EfGraphs) | Apache-2.0 | Copyright 2014-2026 SourceGear, LLC |
| `Microsoft.Maui.Controls`, `Microsoft.Maui.Controls.Build.Tasks`, `Microsoft.Maui.Resizetizer` | .NET MAUI's controls and their XAML source generator, which the MAUI XAML tests' app builds against without MAUI's workload: restored for the tests' package cache (tests/MauiGraphs); Passenger carries only the controls' own assemblies, in its MAUI previewer (above) | MIT | © Microsoft Corporation. All rights reserved. |
| `gdUnit4.api`, `gdUnit4.test.adapter` | GdUnit4's API and its VSTest adapter, which the Godot tests write into a game: downloaded for the tests' package cache (tests/GodotGraphs); Passenger never carries them | MIT | © 2026 Mike Schulze |
| `Chickensoft.GoDotTest` | GoDotTest, the test runner inside a Godot C# game, which the Godot tests write into a game: downloaded for the tests' package cache (tests/GodotGraphs); Passenger never carries it | MIT | © 2023 Chickensoft |
| `Chickensoft.Log`, `Chickensoft.Collections` | GoDotTest's dependencies, downloaded for the tests' package cache (tests/GodotGraphs) | MIT | © 2025 Chickensoft |
| `JetBrains.Annotations` | GoDotTest's dependency, downloaded for the tests' package cache (tests/GodotGraphs) | MIT | Copyright (c) 2016-2025 JetBrains s.r.o. |
| `Mono.Cecil` | the build: Roslyn's server's own assembly written again without Visual Studio Telemetry's session, and `System.Data.SqlClient`'s Windows build without its native part (`tools/Passenger.RoslynPatch`); and GdUnit4's and Fixie's adapter's dependency, downloaded for the tests' package cache (tests/GodotGraphs, tests/UnitTestGraphs) | MIT | no copyright line; its author: Jb Evain |
| `Microsoft.TestPlatform.AdapterUtilities` | GdUnit4's adapter's dependency, and MSTest's and NUnit's adapters', downloaded for the tests' package cache (tests/GodotGraphs, tests/UnitTestGraphs) | MIT | © Microsoft Corporation. All rights reserved. |
| `Microsoft.Web.WebView2` | Microsoft's WebView2 control for Windows Forms, which the tests' own app shows pages by (tests/WebView2App): downloaded to build it; Passenger never carries it | BSD-3-Clause (the package's LICENSE.txt) | Copyright (C) Microsoft Corporation. All rights reserved. |
| `xunit`, `xunit.assert`, `xunit.core`, `xunit.extensibility.core`, `xunit.extensibility.execution` | xunit v2, which the unit testing tests write into the test projects they make: downloaded for the tests' package cache (tests/UnitTestGraphs); Passenger never carries it | Apache-2.0 | Copyright (C) .NET Foundation |
| `xunit.abstractions` | xunit v2's dependency, downloaded for the tests' package cache (tests/UnitTestGraphs) | Apache-2.0 (the license.txt its nuspec's licenseUrl names) | no copyright line; its authors: James Newkirk, Brad Wilson |
| `xunit.v3.core.mtp-v2`, `xunit.v3.mtp-v2` | xunit v3 on the Testing Platform's second line, which the unit testing tests write into the test projects they make: downloaded for the tests' package cache (tests/UnitTestGraphs); Passenger never carries it | Apache-2.0 | Copyright (C) .NET Foundation |
| `Microsoft.NETFramework.ReferenceAssemblies`, `Microsoft.NETFramework.ReferenceAssemblies.net48`, `Microsoft.NETFramework.ReferenceAssemblies.net462`, `Microsoft.NETFramework.ReferenceAssemblies.net47` | what the debugger tests' .NET Framework programs (tests/Debuggees), Passenger's own small one (src/Passenger.NetFramework) and its inspectors for .NET Framework (src/Passenger.Inspector.NetFramework.Wpf, .WinForms) compile against; Passenger never carries them | MIT | © Microsoft Corporation. All rights reserved. |
| `MSTest.TestFramework`, `MSTest.TestAdapter`, `MSTest.Analyzers`, `Microsoft.Testing.Extensions.VSTestBridge`, `System.Security.AccessControl` | MSTest, which the unit testing tests write into the test projects they make, and what it, NUnit's adapter and xunit v3 on the Testing Platform's second line depend on: downloaded for the tests' package cache (tests/UnitTestGraphs); Passenger never carries them | MIT | © Microsoft Corporation. All rights reserved. |
| `NUnit` | NUnit, which the unit testing tests write into the test projects they make: downloaded for the tests' package cache (tests/UnitTestGraphs); Passenger never carries it | MIT | Copyright (c) 2009-2019 Charlie Poole, 2014-2025 Rob Prouse, 2026 Terje Sandstrom and Contributors. MIT License. |
| `NUnit3TestAdapter` | NUnit's adapter and its own runner on the Testing Platform, which the unit testing tests write into the test projects they make: downloaded for the tests' package cache (tests/UnitTestGraphs); Passenger never carries it | MIT | Copyright (c) 2011-2021 Charlie Poole, 2014-2026 Terje Sandstrom |
| `xunit` 1.9.2, `xunit.extensions` 1.9.2 | xunit 1, which the tests of older .NET Framework projects write into the projects they make: downloaded for the tests' package cache (tests/UnitTestGraphs); Passenger never carries them | Apache-2.0 (license.txt on the v1 branch of github.com/xunit/xunit; the packages hold no licence text) | Copyright 2013 Outercurve Foundation; their authors: James Newkirk, Brad Wilson |
| `NUnit` 2.6.4 | NUnit 2, which the tests of older .NET Framework projects write into the projects they make: downloaded for the tests' package cache (tests/UnitTestGraphs); Passenger never carries it | the package's license.txt, the zlib licence's terms with an acknowledgment asked for in a product's documentation | Portions Copyright © 2002-2014 Charlie Poole or Copyright © 2002-2004 James W. Newkirk, Michael C. Two, Alexei A. Vorontsov or Copyright © 2000-2002 Philip A. Craig |
| `NUnitTestAdapter` 2.3.0 | NUnit 2's adapter, which the tests of older .NET Framework projects write into the projects they make: downloaded for the tests' package cache (tests/UnitTestGraphs); Passenger never carries it | MIT (the package's LICENSE.txt) | Copyright (c) 2011-2020 Charlie Poole, Copyright (c) 2014-2020 Terje Sandstrom |
| `NUnit` 3.14.0 | NUnit 3, which the tests of older .NET Framework projects write into the projects they make: downloaded for the tests' package cache (tests/UnitTestGraphs); Passenger never carries it | MIT (the package's LICENSE.txt) | Copyright (c) 2023 Charlie Poole, Rob Prouse; with portions of earlier NUnit, as its NOTICES.txt says: Copyright (c) 2002-2014 Charlie Poole or Copyright (c) 2002-2004 James W. Newkirk, Michael C. Two, Alexei A. Vorontsov or Copyright (c) 2000-2002 Philip A. Craig |
| `Fixie`, `Fixie.TestAdapter` | Fixie, which finds a test project's tests by convention, and its VSTest adapter, which the unit testing tests write into a test project they make: downloaded for the tests' package cache (tests/UnitTestGraphs); Passenger never carries them | MIT | Copyright (c) 2013 Patrick Lioi |
| `Serilog` | Serilog at the version the Solution view's evaluation tests pin in the project they make, downloaded for the tests' package cache; Passenger never carries it | Apache-2.0 | Copyright © 2013-24 Serilog Contributors |
| `SQLite` | SQLite's native builds under EF Core 11's SQLite provider, restored for the tests' local feed (tests/EfGraphs) | public domain (the package's LICENSE.txt: "SQLite is Public Domain", https://sqlite.org/copyright.html) | Copyright 2014-2026 SourceGear, LLC (the package's builds) |
| `Npgsql.EntityFrameworkCore.PostgreSQL` | EF Core's PostgreSQL provider: the graph of the web app the Migrations window's compose run test writes, restored for the tests' local feed (tests/EfGraphs); Passenger never carries it | PostgreSQL | Copyright 2025 © The Npgsql Development Team |
| `Polly.Extensions` | starters' resilience dependency, restored for the tests' local feed | BSD-3-Clause | Copyright (c) 2024, App vNext |
| `System.Drawing.Common` | Aspire hosting's dependency, restored for the tests' local feed | MIT | © Microsoft Corporation. All rights reserved. |
| `QRCoder` | Aspire hosting's dependency, restored for the tests' local feed | MIT | Copyright © 2013-2025 Raffael Herrmann. Copyright © 2024-2025 Shane Krueger. All rights reserved. |
| `YamlDotNet` | Aspire hosting's dependency, restored for the tests' local feed | MIT | Copyright (c) Antoine Aubry and contributors |
| `Microsoft.AspNetCore.Components.WebAssembly`, `Microsoft.AspNetCore.Components.WebAssembly.DevServer`, `Microsoft.AspNetCore.Components.WebAssembly.Server`, `Microsoft.AspNetCore.Components`, `Microsoft.AspNetCore.Components.Analyzers`, `Microsoft.AspNetCore.Components.Forms`, `Microsoft.AspNetCore.Components.Web`, `Microsoft.AspNetCore.Authorization`, `Microsoft.AspNetCore.Metadata`, `Microsoft.Extensions.Validation`, `Microsoft.JSInterop`, `Microsoft.JSInterop.WebAssembly`, `Microsoft.NET.ILLink.Tasks`, `Microsoft.NET.Sdk.WebAssembly.Pack`, `Microsoft.AspNetCore.App.Internal.Assets` | Blazor's WebAssembly host, development server and server package, what they depend on, and the browser's trimmer and pack and ASP.NET Core's static framework assets the SDK adds: the graphs of the apps the SDK's blazorwasm and blazor templates make, restored for the tests' local feed (tests/BlazorGraphs); Passenger never carries them | MIT | © Microsoft Corporation. All rights reserved. |
| `Microsoft.WindowsDesktop.App.Ref` | WPF's reference assemblies, downloaded for the tests' local feed, from which the WPF app `WpfXamlTests` make restores off Windows (`WpfApp`); Passenger reads a WPF project's own copy, never carries one | MIT | © Microsoft Corporation. All rights reserved. |
| `Microsoft.AspNetCore.App.Runtime.osx-arm64`, `Microsoft.AspNetCore.App.Runtime.osx-x64`, `Microsoft.AspNetCore.App.Runtime.win-x64`, `Microsoft.AspNetCore.App.Runtime.win-arm64`, `Microsoft.AspNetCore.App.Runtime.linux-x64`, `Microsoft.AspNetCore.App.Runtime.linux-arm64` | ASP.NET Core's runtime pack for the machine the tests run on, which a restore for a runtime takes beside .NET's: downloaded for the tests' package cache, so the self-contained app `PublishTests` publish restores from it; Passenger never carries it | MIT | © Microsoft Corporation. All rights reserved. |
| `Microsoft.NET.Test.Sdk`, `Microsoft.TestPlatform.TestHost`, `Microsoft.CodeCoverage` | the tests' host | MIT | © Microsoft Corporation. All rights reserved. |
| `Microsoft.Testing.Platform`, `Microsoft.Testing.Platform.MSBuild`, `Microsoft.Testing.Extensions.Telemetry`, `Microsoft.Testing.Extensions.TrxReport.Abstractions`, `Microsoft.ApplicationInsights` | xunit.v3's test platform | MIT | © Microsoft Corporation. All rights reserved. |
| `Microsoft.Bcl.AsyncInterfaces`, `Microsoft.Win32.Registry` | the test platform's | MIT | © Microsoft Corporation. All rights reserved. |
| `vpk` | Velopack's packer, a .NET tool at the version `dotnet-tools.json` pins, which builds the Windows installer (`tools/package-win.sh`). It carries others' programs under their own terms for what Passenger's installer does not use or carry: Microsoft's signtool and Azure Artifact Signing client, which sign it only when signing is asked for (the Windows SDK's and Microsoft's terms), WiX (MS-RL) for MSI packages, and zstd (BSD-3-Clause or GPL-2.0) | MIT | Copyright © Velopack Ltd. All rights reserved. |

### The tests' own ESLint, Prettier, Oxlint, Oxfmt, Biome, TypeScript 7, TypeScript AppHost, Yarn and xterm.js

The npm packages `EslintPrettierTests` put in a test folder's node_modules as a project's own ESLint, Prettier, Oxlint,
Oxfmt and Biome, `WebLanguagesTests` as a project's own TypeScript 7, the Yarn it lays a Plug'n'Play project out with,
what Aspire's TypeScript AppHost template installs, which the aspire CLI runs an `AspireTests` AppHost with, and the
terminal `TerminalEmulationTests` holds Passenger's terminal to:
`tests/Passenger.Tests/NodePackages/package.json` pins them and `package-lock.json` everything they bring, each with
its tarball's sha512, which the tests' build checks as `tools/Passenger.NodePackages` puts them in the tests' output
(`node-packages/`), of a package for some systems only the one for the system it builds on. No app carries them, and no
test fetches them from npm. Each is named by its npm name, with the
licence its package.json states and the copyright line its licence file (else its source) carries, else its author.
`tools/check-notices.py` fails naming any package the lock file pins that is not named here.

| Package | In Passenger | Licence | Copyright |
|---|---|---|---|
| `eslint` | the project's own ESLint, which Passenger's ESLint support runs through the ESLint language server | MIT | Copyright OpenJS Foundation and other contributors, <www.openjsf.org> |
| `@xterm/headless` | xterm.js with no screen, the terminal Passenger's own is compared with, output for output | MIT | Copyright (c) 2014-2020 The xterm.js authors; Copyright (c) 2012-2013, Christopher Jeffrey; Copyright (c) 2011 Fabrice Bellard (as its source carries them; it has no licence file) |
| `prettier`, `prettier2` (Prettier 2.8.8, under npm's alias) | the project's own Prettier, 3 and 2, which Passenger's Prettier runner formats with | MIT | Copyright © James Long and contributors |
| `@yarnpkg/cli-dist` | Yarn, which lays a test's Plug'n'Play project out offline, its packages the tests' own; its one bundled file carries the code of the packages it is built from under their own notices | BSD-2-Clause | no licence file or copyright line of its own; its repository's (yarnpkg/berry) licence: Copyright (c) 2016-present, Yarn Contributors |
| `oxlint`, `oxfmt` | the project's own Oxlint and Oxfmt, whose language servers Passenger runs | MIT | Copyright (c) 2024-present VoidZero Inc. & Contributors; Copyright (c) 2023 Boshen |
| `@oxlint/binding-android-arm-eabi`, `@oxlint/binding-android-arm64`, `@oxlint/binding-darwin-arm64`, `@oxlint/binding-darwin-x64`, `@oxlint/binding-freebsd-x64`, `@oxlint/binding-linux-arm-gnueabihf`, `@oxlint/binding-linux-arm-musleabihf`, `@oxlint/binding-linux-arm64-gnu`, `@oxlint/binding-linux-arm64-musl`, `@oxlint/binding-linux-ppc64-gnu`, `@oxlint/binding-linux-riscv64-gnu`, `@oxlint/binding-linux-riscv64-musl`, `@oxlint/binding-linux-s390x-gnu`, `@oxlint/binding-linux-x64-gnu`, `@oxlint/binding-linux-x64-musl`, `@oxlint/binding-openharmony-arm64`, `@oxlint/binding-win32-arm64-msvc`, `@oxlint/binding-win32-ia32-msvc`, `@oxlint/binding-win32-x64-msvc`, `@oxfmt/binding-android-arm-eabi`, `@oxfmt/binding-android-arm64`, `@oxfmt/binding-darwin-arm64`, `@oxfmt/binding-darwin-x64`, `@oxfmt/binding-freebsd-x64`, `@oxfmt/binding-linux-arm-gnueabihf`, `@oxfmt/binding-linux-arm-musleabihf`, `@oxfmt/binding-linux-arm64-gnu`, `@oxfmt/binding-linux-arm64-musl`, `@oxfmt/binding-linux-ppc64-gnu`, `@oxfmt/binding-linux-riscv64-gnu`, `@oxfmt/binding-linux-riscv64-musl`, `@oxfmt/binding-linux-s390x-gnu`, `@oxfmt/binding-linux-x64-gnu`, `@oxfmt/binding-linux-x64-musl`, `@oxfmt/binding-openharmony-arm64`, `@oxfmt/binding-win32-arm64-msvc`, `@oxfmt/binding-win32-ia32-msvc`, `@oxfmt/binding-win32-x64-msvc` | Oxlint's and Oxfmt's native code, each for one system | MIT | no licence file; its author: Boshen and oxc contributors |
| `tinypool` | Oxfmt's | MIT | Copyright (c) 2020 James M Snell and the Piscina contributors |
| `typescript7` (TypeScript 7.0.2, under npm's alias) | the project's own TypeScript 7, whose language server Passenger runs | Apache-2.0 | no copyright line; its author: Microsoft Corp. |
| `@typescript/typescript-aix-ppc64`, `@typescript/typescript-android-arm64`, `@typescript/typescript-darwin-arm64`, `@typescript/typescript-darwin-x64`, `@typescript/typescript-freebsd-arm64`, `@typescript/typescript-freebsd-x64`, `@typescript/typescript-linux-arm`, `@typescript/typescript-linux-arm64`, `@typescript/typescript-linux-loong64`, `@typescript/typescript-linux-mips64el`, `@typescript/typescript-linux-ppc64`, `@typescript/typescript-linux-riscv64`, `@typescript/typescript-linux-s390x`, `@typescript/typescript-linux-x64`, `@typescript/typescript-netbsd-arm64`, `@typescript/typescript-netbsd-x64`, `@typescript/typescript-openbsd-arm64`, `@typescript/typescript-openbsd-x64`, `@typescript/typescript-sunos-x64`, `@typescript/typescript-win32-arm64`, `@typescript/typescript-win32-x64` | TypeScript 7's compiler and language server, each for one system | Apache-2.0 | no copyright line; its author: Microsoft Corp. |
| `@biomejs/biome` | the project's own Biome, whose language server Passenger runs | MIT OR Apache-2.0 | Copyright (c) 2023 Biome Developers and Contributors. |
| `@biomejs/cli-android-arm64`, `@biomejs/cli-android-x64`, `@biomejs/cli-darwin-arm64`, `@biomejs/cli-darwin-x64`, `@biomejs/cli-linux-arm64`, `@biomejs/cli-linux-arm64-musl`, `@biomejs/cli-linux-x64`, `@biomejs/cli-linux-x64-musl`, `@biomejs/cli-win32-arm64`, `@biomejs/cli-win32-x64` | Biome's program, each for one system | MIT OR Apache-2.0 | no licence file or author; its repository is biomejs/biome, as `@biomejs/biome`'s |
| `@eslint/config-array`, `@eslint/core`, `@eslint/object-schema`, `@eslint/plugin-kit`, `@humanfs/core`, `@humanfs/node`, `@humanfs/types` | eslint's configuration, rules and file system | Apache-2.0 | no copyright line; its author: Nicholas C. Zakas |
| `@eslint/config-helpers` | eslint's configuration | Apache-2.0 | no copyright line or author; its repository is eslint/rewrite |
| `@humanwhocodes/module-importer`, `@humanwhocodes/retry` | eslint's | Apache-2.0 | no copyright line; its author: Nicholas C. Zaks (as it is written) |
| `eslint-visitor-keys` (5.0.1, and 3.4.3 under @eslint-community/eslint-utils) | eslint's syntax tree | Apache-2.0 | no copyright line; its author: Toru Nagashima |
| `@eslint-community/eslint-utils`, `@eslint-community/regexpp` | eslint's rules | MIT | Copyright (c) 2018 Toru Nagashima |
| `eslint-scope` | eslint's scopes | BSD-2-Clause | Copyright JS Foundation and other contributors, https://js.foundation |
| `espree` | eslint's parser | BSD-2-Clause | Copyright (c) Open JS Foundation |
| `estraverse` | eslint-scope's | BSD-2-Clause | Copyright (C) 2012-2013 Yusuke Suzuki <utatane.tea@gmail.com> |
| `esutils` | eslint's | BSD-2-Clause | Copyright (C) 2013-2014 Yusuke Suzuki <utatane.tea@gmail.com> |
| `esquery` | eslint's selectors | BSD-3-Clause | Copyright (c) 2013, Joel Feenstra |
| `acorn` | espree's | MIT | Copyright (C) 2012-2022 by various contributors (see AUTHORS) |
| `acorn-jsx` | espree's | MIT | Copyright (C) 2012-2017 by Ingvar Stepanyan |
| `ajv` | eslint's rule options | MIT | Copyright (c) 2015-2017 Evgeny Poberezkin |
| `fast-deep-equal`, `fast-json-stable-stringify`, `json-schema-traverse` | ajv's | MIT | Copyright (c) 2017 Evgeny Poberezkin |
| `uri-js` | ajv's | BSD-2-Clause | Copyright 2011 Gary Court. All rights reserved. |
| `punycode` | uri-js's | MIT | Copyright Mathias Bynens <https://mathiasbynens.be/> |
| `json-stable-stringify-without-jsonify` | eslint's | MIT | no copyright line; its author: James Halliday |
| `@types/estree`, `@types/json-schema` | eslint's types | MIT | Copyright (c) Microsoft Corporation. |
| `debug` | eslint's | MIT | Copyright (c) 2014-2017 TJ Holowaychuk <tj@vision-media.ca> |
| `ms` | debug's | MIT | Copyright (c) 2020 Vercel, Inc. |
| `cross-spawn` | eslint's | MIT | Copyright (c) 2018 Made With MOXY Lda <hello@moxy.studio> |
| `which`, `isexe` | cross-spawn's | ISC | Copyright (c) Isaac Z. Schlueter and Contributors |
| `shebang-command` | cross-spawn's | MIT | Copyright (c) Kevin Mårtensson <kevinmartensson@gmail.com> (github.com/kevva) |
| `shebang-regex`, `path-key`, `path-exists`, `find-up`, `locate-path`, `p-limit`, `p-locate`, `yocto-queue`, `escape-string-regexp` | eslint's | MIT | Copyright (c) Sindre Sorhus <sindresorhus@gmail.com> |
| `file-entry-cache`, `flat-cache`, `cacheable`, `@cacheable/memory`, `@cacheable/utils`, `hookified` (1.15.1, and 2.2.0 under qified), `qified` | eslint's cache | MIT | no copyright line; its author: Jared Wray <me@jaredwray.com> |
| `hashery`, `@keyv/bigmap` | the cache's | MIT | Copyright (c) 2025 Jared Wray; Copyright (c) Jared Wray |
| `keyv`, `@keyv/serialize` | the cache's | MIT | Copyright (c) 2017-2021 Luke Childs |
| `flatted` | flat-cache's | ISC | Copyright (c) 2018-2020, Andrea Giammarchi, @WebReflection |
| `glob-parent` | eslint's | ISC | Copyright (c) 2015, 2019 Elan Shanker, 2021 Blaine Bublitz <blaine.bublitz@gmail.com>, Eric Schoffstall <yo@contra.io> and other contributors |
| `ignore` | eslint's | MIT | Copyright (c) 2013 Kael Zhang <i@kael.me>, contributors |
| `imurmurhash` | eslint's | MIT | no copyright line; its author: Jens Taylor |
| `is-glob`, `is-extglob` | eslint's | MIT | Copyright (c) 2014-2017, Jon Schlinkert. |
| `word-wrap` | optionator's | MIT | Copyright (c) 2014-2016, Jon Schlinkert |
| `minimatch` | eslint's globs | BlueOak-1.0.0 | no copyright line; its author: Isaac Z. Schlueter <i@izs.me> |
| `@isaacs/nonrecursive-glob-match` | minimatch's matcher of one path segment, for the tests alone: never carried by the app | BlueOak-1.0.0 | no copyright line or author; its publisher: Isaac Z. Schlueter <i@izs.me> |
| `brace-expansion`, `balanced-match` | minimatch's | MIT | Copyright Julian Gruber <julian@juliangruber.com> |
| `optionator`, `levn`, `prelude-ls`, `type-check` | eslint's options | MIT | Copyright (c) George Zahariev |
| `deep-is` | optionator's | MIT | Copyright (c) 2012, 2013 Thorsten Lorenz <thlorenz@gmx.de> |
| `fast-levenshtein` | optionator's | MIT | Copyright (c) 2013 Ramesh Nair |
| `natural-compare` | eslint's | MIT | no copyright line; its author: Lauri Rooden |
| `tsx` | what runs a TypeScript AppHost, as Aspire's TypeScript AppHost template installs it, which the aspire CLI starts it with | MIT | Copyright (c) Hiroki Osame <hiroki.osame@gmail.com> |
| `esbuild` | tsx's compiler | MIT | Copyright (c) 2020 Evan Wallace |
| `@esbuild/aix-ppc64`, `@esbuild/android-arm`, `@esbuild/android-arm64`, `@esbuild/android-x64`, `@esbuild/darwin-arm64`, `@esbuild/darwin-x64`, `@esbuild/freebsd-arm64`, `@esbuild/freebsd-x64`, `@esbuild/linux-arm`, `@esbuild/linux-arm64`, `@esbuild/linux-ia32`, `@esbuild/linux-loong64`, `@esbuild/linux-mips64el`, `@esbuild/linux-ppc64`, `@esbuild/linux-riscv64`, `@esbuild/linux-s390x`, `@esbuild/linux-x64`, `@esbuild/netbsd-arm64`, `@esbuild/netbsd-x64`, `@esbuild/openbsd-arm64`, `@esbuild/openbsd-x64`, `@esbuild/openharmony-arm64`, `@esbuild/sunos-x64`, `@esbuild/win32-arm64`, `@esbuild/win32-ia32`, `@esbuild/win32-x64` | esbuild's program, each for one system | MIT | no licence file or author; its repository is evanw/esbuild, as `esbuild`'s |
| `fsevents` | tsx's watcher of macOS's file events | MIT | Copyright (C) 2010-2020 by Philipp Dunkel, Ben Noordhuis, Elan Shankar, Paul Miller |
| `typescript5` (TypeScript 5.9.3, under npm's alias) | the TypeScript compiler Aspire's TypeScript AppHost template installs, which the aspire CLI checks an AppHost with before it runs it | Apache-2.0 | no copyright line; its author: Microsoft Corp. |
| `vscode-jsonrpc` (8.2.1) | what the aspire CLI's generated SDK of a TypeScript AppHost talks to Aspire's server through | MIT | Copyright (c) Microsoft Corporation |
| `@types/node` | Node.js's types, which a TypeScript AppHost is checked with | MIT | Copyright (c) Microsoft Corporation. |
| `undici-types` | @types/node's | MIT | Copyright (c) Matteo Collina and Undici contributors |

### The site's build: Astro and Svelte

What `just site` builds passenger-ide.net with (`site-src`): Astro makes its pages from Svelte components, as plain HTML
with the site's one script of its own, so nothing of these packages reaches the site. `site-src/package.json` pins them
and `package-lock.json` everything they bring, each with its tarball's sha512, which `npm ci` (run by `tools/site.py`
with no package's install scripts) checks as it restores them; of a package for some systems only the one for the system
it builds on is restored. Astro's image service, `sharp`, is left out on purpose: the site has no pictures for Astro to
make, and sharp's libvips is LGPL-3.0-or-later, so `package.json` sets it to `site-src/stubs/sharp`, an empty package of
the site's own. Each is named by its npm name, with the licence its package.json states and the copyright line its
licence file carries, else its author. `tools/check-notices.py` fails naming any package the lock file pins that is not
named here.

| Package | In Passenger | Licence | Copyright |
|---|---|---|---|
| `astro`, `@astrojs/internal-helpers`, `@astrojs/markdown-satteri`, `@astrojs/prism`, `@astrojs/runtime`, `@astrojs/svelte`, `@astrojs/svelte-renderer`, `@astrojs/telemetry`, `@astrojs/vite-plugin-astro` | Astro, which builds the site from its Svelte components, and its Svelte renderer; its telemetry is off in every build (`ASTRO_TELEMETRY_DISABLED`) | MIT | Copyright (c) 2021 Fred K. Schott; Copyright (c) 2020 these people (github.com/sveltejs/kit's contributors) |
| `@astrojs/compiler-rs`, `@astrojs/compiler-binding` | Astro's compiler of its components | MIT | Copyright (c) 2026 Astro contributors |
| `@astrojs/compiler-binding-android-arm64`, `@astrojs/compiler-binding-darwin-arm64`, `@astrojs/compiler-binding-darwin-x64`, `@astrojs/compiler-binding-linux-arm64-gnu`, `@astrojs/compiler-binding-linux-arm64-musl`, `@astrojs/compiler-binding-linux-x64-gnu`, `@astrojs/compiler-binding-linux-x64-musl`, `@astrojs/compiler-binding-wasm32-wasi`, `@astrojs/compiler-binding-win32-arm64-msvc`, `@astrojs/compiler-binding-win32-x64-msvc` | Astro's compiler's native code, each for one system | MIT | no licence file; its author: Astro contributors |
| `svelte` | Svelte, which the site's components are written in, rendered once as the site builds | MIT | Copyright (c) 2016-2026 Svelte Contributors |
| `@sveltejs/vite-plugin-svelte` | Svelte's compiler for Vite | MIT | Copyright (c) 2021 vite-plugin-svelte's contributors |
| `@sveltejs/acorn-typescript` | Svelte's parser of TypeScript | MIT | Copyright (c) 2022 Tyreal Hu; Copyright (c) 2025 The Svelte Team |
| `svelte2tsx` | the Svelte integration's component types | MIT | Copyright (c) 2019 David Pershouse |
| `esrap` | Svelte's code writer | MIT | Copyright (c) 2023-2025 esrap's contributors |
| `zimmerframe` | Svelte's tree walker | MIT | Copyright (c) 2023 zimmerframe's contributors |
| `devalue` | Svelte's and Astro's values | MIT | Copyright (c) 2018-19 devalue's contributors |
| `magic-string` (1.4.5, and 0.30.21 under svelte), `is-reference`, `locate-character` | Svelte's and Astro's code edits | MIT | Copyright 2018 Rich Harris (is-reference and locate-character: no licence file; their author: Rich Harris) |
| `aria-query` (5.3.2, and 5.3.1 under svelte), `axobject-query` | the accessibility checks of Svelte's and Astro's compilers | Apache-2.0 | no copyright line; their author: Jesse Beach |
| `clsx`, `dequal`, `dset`, `flattie`, `mri`, `mrmime` | Svelte's and Astro's | MIT | Copyright (c) Luke Edwards <luke.edwards05@gmail.com> (lukeed.com) |
| `esm-env` | Svelte's | MIT | Copyright 2022 Benjamin McCann |
| `dedent-js` | svelte2tsx's | MIT | Copyright (c) 2015 Martin Kolárik |
| `vite` | Vite, which Astro builds with | MIT | Copyright (c) 2019-present, VoidZero Inc. and Vite contributors |
| `rolldown`, `@rolldown/pluginutils` | Vite's bundler | MIT | Copyright (c) 2024-present VoidZero Inc. & Contributors; Copyright (c) 2026-present, rolldown/plugins repository contributors |
| `@rolldown/binding-android-arm-eabi`, `@rolldown/binding-android-arm64`, `@rolldown/binding-darwin-arm64`, `@rolldown/binding-darwin-x64`, `@rolldown/binding-freebsd-x64`, `@rolldown/binding-linux-arm-gnueabihf`, `@rolldown/binding-linux-arm64-gnu`, `@rolldown/binding-linux-arm64-musl`, `@rolldown/binding-linux-ppc64-gnu`, `@rolldown/binding-linux-s390x-gnu`, `@rolldown/binding-linux-x64-gnu`, `@rolldown/binding-linux-x64-musl`, `@rolldown/binding-openharmony-arm64`, `@rolldown/binding-wasm32-wasi`, `@rolldown/binding-win32-arm64-msvc`, `@rolldown/binding-win32-x64-msvc` | Rolldown's native code, each for one system | MIT | no licence file or author; its repository is rolldown/rolldown, as `rolldown`'s |
| `@oxc-project/types` | Rolldown's syntax tree | MIT | Copyright (c) 2024-present VoidZero Inc. & Contributors; Copyright (c) 2023 Boshen |
| `@napi-rs/wasm-runtime`, `@emnapi/core`, `@emnapi/runtime`, `@emnapi/wasi-threads`, `@tybys/wasm-util` (each also under @bruits/satteri-wasm32-wasi) | the WebAssembly builds' runtime, for a system with no native build | MIT | no licence file restored here; their repositories are napi-rs/napi-rs and toyobayashi/emnapi |
| `tslib` | the WebAssembly runtime's | 0BSD | no licence file restored here; its author: Microsoft Corp. |
| `napi-windows-process-start-time` | Vite's on Windows | MIT | no licence file restored here; its repository is vitejs/vite |
| `lightningcss` | Vite's CSS tool, which the site's build never runs on its CSS (style.css is written by hand); a build-time tool that never ships, taken as the owner chose | MPL-2.0 | no copyright line or author; its repository is parcel-bundler/lightningcss |
| `lightningcss-android-arm64`, `lightningcss-darwin-arm64`, `lightningcss-darwin-x64`, `lightningcss-freebsd-x64`, `lightningcss-linux-arm-gnueabihf`, `lightningcss-linux-arm64-gnu`, `lightningcss-linux-arm64-musl`, `lightningcss-linux-x64-gnu`, `lightningcss-linux-x64-musl`, `lightningcss-win32-arm64-msvc`, `lightningcss-win32-x64-msvc` | Lightning CSS's native code, each for one system | MPL-2.0 | no copyright line; its repository is parcel-bundler/lightningcss, as `lightningcss`'s |
| `detect-libc` | Lightning CSS's choice of its native code | Apache-2.0 | no copyright line; its author: Lovell Fuller |
| `postcss` | Vite's CSS | MIT | Copyright 2013 Andrey Sitnik <andrey@sitnik.es> |
| `nanoid` | PostCSS's | MIT | Copyright 2017 Andrey Sitnik <andrey@sitnik.ru> |
| `source-map-js` | PostCSS's | BSD-3-Clause | Copyright (c) 2009-2011, Mozilla Foundation and contributors |
| `picocolors` | PostCSS's and Astro's colored words | ISC | Copyright (c) 2021-2024 Oleksii Raspopov, Kostiantyn Denysov, Anton Verinov |
| `picomatch` (4.0.7, and 2.3.2 under anymatch), `normalize-path` | Vite's and Astro's globs | MIT | Copyright (c) 2017-present, Jon Schlinkert. (normalize-path: Copyright (c) 2014-2018, Jon Schlinkert.) |
| `anymatch` | the watcher's | ISC | Copyright (c) 2019 Elan Shanker, Paul Miller (https://paulmillr.com) |
| `tinyglobby` | Vite's and Astro's globs | MIT | Copyright (c) 2024 Madeline Gurriarán |
| `fdir` | tinyglobby's | MIT | Copyright 2023 Abdullah Atta |
| `fsevents` | the watcher of macOS's file events | MIT | Copyright (C) 2010-2020 by Philipp Dunkel, Ben Noordhuis, Elan Shankar, Paul Miller |
| `chokidar`, `readdirp` | Astro's watcher | MIT | Copyright (c) 2012 Paul Miller (https://paulmillr.com), Elan Shanker (readdirp: Copyright (c) 2012-2019 Thorsten Lorenz, Paul Miller) |
| `vitefu` | Astro's Vite | MIT | Copyright (c) 2026 Bjorn and Dominik |
| `es-module-lexer` | Astro's | MIT | Copyright (C) 2018-2022 Guy Bedford |
| `acorn` | Astro's and Svelte's parser | MIT | Copyright (C) 2012-2022 by various contributors (see AUTHORS) |
| `@babel/parser`, `@babel/types`, `@babel/helper-string-parser`, `@babel/helper-validator-identifier` | Astro's code edits | MIT | Copyright (c) 2014-present Sebastian McKenzie and other contributors (@babel/parser: Copyright (C) 2012-2014 by various contributors (see AUTHORS)) |
| `@jridgewell/gen-mapping`, `@jridgewell/remapping`, `@jridgewell/resolve-uri`, `@jridgewell/sourcemap-codec`, `@jridgewell/trace-mapping` | source maps | MIT | Copyright 2024 Justin Ridgewell <justin@ridgewell.name> (@jridgewell/resolve-uri: Copyright 2019 Justin Ridgewell <jridgewell@google.com>) |
| `magicast`, `defu`, `destr`, `h3`, `node-fetch-native`, `ofetch`, `radix3`, `scule`, `ufo`, `uncrypto`, `unstorage` | Astro's configuration, server and storage | MIT | Copyright (c) Pooya Parsa <pooya@pi0.io> (magicast: and Anthony Fu) |
| `cookie-es`, `crossws`, `iron-webcrypto`, `node-mock-http` | h3's | MIT | Copyright (c) 2012-2014 Roman Shtylman <shtylman@gmail.com> (cookie-es); Copyright (c) Pooya Parsa <pooya@pi0.io> (crossws); Copyright (c) 2021 Divyansh Singh (iron-webcrypto); no copyright holder named, its repository unjs/node-mock-http (node-mock-http) |
| `cookie` | Astro's cookies | MIT | Copyright (c) 2012-2014 Roman Shtylman <shtylman@gmail.com>; Copyright (c) 2015 Douglas Christopher Wilson |
| `undici` | Astro's requests | MIT | Copyright (c) Matteo Collina and Undici contributors |
| `zod` | Astro's configuration's schema | MIT | Copyright (c) 2025 Colin McDonnell |
| `smol-toml` | Astro's TOML | BSD-3-Clause | Copyright (c) Squirrel Chat et al., All rights reserved. |
| `yaml` | Astro's YAML | ISC | Copyright Eemeli Aro <eemeli@gmail.com> |
| `jsonc-parser` | Astro's tsconfig | MIT | Copyright (c) Microsoft |
| `get-tsconfig`, `resolve-pkg-maps` | Astro's tsconfig | MIT | Copyright (c) Hiroki Osame <hiroki.osame@gmail.com> |
| `typescript` | svelte2tsx's | Apache-2.0 | no copyright line; its author: Microsoft Corp. |
| `@types/estree`, `@types/estree-jsx`, `@types/hast`, `@types/mdast`, `@types/nlcst`, `@types/unist` | the syntax trees' types | MIT | Copyright (c) Microsoft Corporation. |
| `shiki`, `@shikijs/core`, `@shikijs/engine-javascript`, `@shikijs/engine-oniguruma`, `@shikijs/langs`, `@shikijs/primitive`, `@shikijs/themes`, `@shikijs/types` | Astro's code highlighter, which the site does not use | MIT | Copyright (c) 2021 Pine Wu; Copyright (c) 2023 Anthony Fu <https://github.com/antfu> |
| `@shikijs/vscode-textmate` | Shiki's grammars | MIT | Copyright (c) Microsoft Corporation |
| `oniguruma-parser`, `oniguruma-to-es`, `regex`, `regex-recursion`, `regex-utilities` | Shiki's regular expressions | MIT | Copyright (c) 2024-2026 Steven Levithan |
| `prismjs` | Astro's Prism highlighter, which the site does not use | MIT | Copyright (c) 2012 Lea Verou |
| `satteri` | Astro's Markdown, which the site does not use | MIT | Copyright (c) 2026 Bruits |
| `@bruits/satteri-android-arm64`, `@bruits/satteri-darwin-arm64`, `@bruits/satteri-darwin-x64`, `@bruits/satteri-freebsd-x64`, `@bruits/satteri-linux-arm64-gnu`, `@bruits/satteri-linux-arm64-musl`, `@bruits/satteri-linux-x64-gnu`, `@bruits/satteri-linux-x64-musl`, `@bruits/satteri-wasm32-wasi`, `@bruits/satteri-win32-arm64-msvc`, `@bruits/satteri-win32-x64-msvc` | satteri's native code, each for one system | MIT | no licence file or author; its repository is bruits/satteri, as `satteri`'s |
| `unified`, `bail`, `ccount`, `character-entities-html4`, `character-entities-legacy`, `comma-separated-tokens`, `devlop`, `hast-util-to-html`, `hast-util-whitespace`, `html-void-elements`, `mdast-util-to-hast`, `micromark-util-character`, `micromark-util-encode`, `micromark-util-sanitize-uri`, `micromark-util-symbol`, `micromark-util-types`, `nlcst-to-string`, `property-information`, `retext-smartypants`, `space-separated-tokens`, `stringify-entities`, `trim-lines`, `trough`, `unist-util-is`, `unist-util-position`, `unist-util-stringify-position`, `unist-util-visit`, `unist-util-visit-parents`, `vfile`, `vfile-message`, `zwitch` | Astro's Markdown and HTML trees | MIT | Copyright (c) 2015 Titus Wormer <tituswormer@gmail.com> |
| `is-plain-obj`, `is-docker`, `p-limit`, `p-queue`, `yocto-queue` | Astro's | MIT | Copyright (c) Sindre Sorhus <sindresorhus@gmail.com> (https://sindresorhus.com) |
| `extend` | unified's | MIT | Copyright (c) 2014 Stefan Thomas |
| `@ungap/structured-clone` | Astro's | ISC | Copyright (c) 2021, Andrea Giammarchi, @WebReflection |
| `html-escaper` | Astro's | MIT | Copyright (C) 2017-present by Andrea Giammarchi - @WebReflection |
| `ultrahtml` | Astro's HTML | MIT | Copyright (c) 2013 Jason Miller |
| `github-slugger` | Astro's headings' ids | ISC | Copyright (c) 2015, Dan Flettre <fletd01@yahoo.com> |
| `svgo`, `css-tree` (3.2.1, and 2.2.1 under csso), `csso`, `mdn-data` (2.27.1, and 2.0.28 under csso) | Astro's SVG optimizer, which the site does not use | MIT (mdn-data: CC0-1.0) | Copyright (c) Kir Belevich (svgo); Copyright (C) 2016-2026 by Roman Dvornov (css-tree); Copyright (C) 2015-2021 by Roman Dvornov (csso); mdn-data: dedicated to the public domain by the Mozilla Developer Network |
| `sax` | svgo's | BlueOak-1.0.0 | no copyright line; its author: Isaac Z. Schlueter <i@izs.me> |
| `css-select`, `css-what`, `domelementtype`, `domhandler`, `domutils`, `entities`, `nth-check` | svgo's selectors | BSD-2-Clause | Copyright (c) Felix Böhm |
| `boolbase` | css-select's | ISC | no copyright line; its author: Felix Boehm |
| `dom-serializer` | domutils' | MIT | Copyright (c) 2014 The cheeriojs contributors |
| `commander` | svgo's | MIT | Copyright (c) 2011 TJ Holowaychuk <tj@vision-media.ca> |
| `lru-cache`, `common-ancestor-path` | Astro's | BlueOak-1.0.0 | no copyright line; its author: Isaac Z. Schlueter <i@izs.me> |
| `diff` | Astro's | BSD-3-Clause | Copyright (c) 2009-2015, Kevin Decker <kpdecker@gmail.com> |
| `http-cache-semantics` | Astro's | BSD-2-Clause | Copyright 2016-2018 Kornel Lesiński |
| `ci-info` | Astro's | MIT | Copyright (c) 2016 Thomas Watson Steen |
| `am-i-vibing`, `process-ancestry` | Astro's | MIT | no licence file; their author: Matt Kane |
| `@clack/core`, `@clack/prompts`, `sisteransi` | Astro's command line | MIT | no copyright line; its author: Nate Moore (sisteransi: Copyright (c) 2018 Terkel Gjervig Nielsen) |
| `fast-string-truncated-width`, `fast-string-width` | the command line's | MIT | Copyright (c) 2024-present Fabio Spampinato |
| `fast-wrap-ansi` | the command line's | MIT | Copyright (c) 2025 James Garbutt; Copyright (c) Sindre Sorhus |
| `tinyclip`, `tinyexec`, `tinyps` | Astro's | MIT | Copyright (c) 2024-2026 Tinylibs |
| `piccolore` | Astro's colored words | ISC | no licence file or author; its repository is delucis/piccolore |
| `obug`, `verkit` | Astro's | MIT | Copyright © 2025-PRESENT Kevin Deng (https://github.com/sxzz) |
| `package-manager-detector` | Astro's | MIT | Copyright (c) 2020-PRESENT Anthony Fu <https://github.com/antfu> |
| `neotraverse` | Astro's | MIT | Copyright (c) Puru Vijay |
| `xxhash-wasm` | Astro's hashes | MIT | Copyright © 2017 Michael Jungo |
| `fnv1a-64`, `unifont` | Astro's fonts, which the site does not use | MIT | Copyright (c) 2024 Daniel Roe |
| `fontace` | Astro's fonts | MIT | Copyright (c) 2025 Chris Swithinbank |
| `fontkitten` | fontace's | MIT | Copyright © 2025 Chris Swithinbank; Copyright (c) 2014 Devon Govett |
| `@capsizecss/unpack` | Astro's fonts | MIT | Copyright (c) 2021 SEEK |
| `tiny-inflate` | the fonts' | MIT | Copyright (c) 2015-present Devon Govett |
| `@oslojs/encoding` | Astro's | MIT | Copyright (c) 2024 pilcrowOnPaper |

## Licence texts

`tools/Passenger.Notices/Licenses/` holds the texts of the licences packages name by SPDX identifier (`MIT.txt`,
`Apache-2.0.txt`, `ISC.txt`, `BSD-3-Clause.txt`, `MS-PL.txt`), from the SPDX License List 3.29.0 (https://github.com/spdx/license-list-data), unchanged; its README
says where each came from. The app's notices, `THIRD-PARTY-NOTICES.txt` beside it, are written from them, from the
packages themselves and from this file: Roslyn's server's table above, and everything below; the container tools' carry
the debugger's two sections below.

<!-- The app's notices (THIRD-PARTY-NOTICES.txt) carry everything below this line as it is. -->

## Roslyn Code Metrics

The files below are copied into `src/Passenger.Roslyn.Extension/Roslyn/CodeMetrics/` from
[dotnet/roslyn at c0573ed0a7dc](https://github.com/dotnet/roslyn/tree/c0573ed0a7dc3e3b4d2e70da47f97cc51a35524f/src/RoslynAnalyzers/Utilities/Compiler/CodeMetrics).
Passenger uses its compiler's public APIs for the two generated-code attribute checks and a local set for attribute nodes.
The copy enables nullable annotations and handles missing types in incomplete code.

- [`CodeAnalysisMetricData.AssemblyMetricData.cs`](https://github.com/dotnet/roslyn/blob/c0573ed0a7dc3e3b4d2e70da47f97cc51a35524f/src/RoslynAnalyzers/Utilities/Compiler/CodeMetrics/CodeAnalysisMetricData.AssemblyMetricData.cs)
- [`CodeAnalysisMetricData.EventMetricData.cs`](https://github.com/dotnet/roslyn/blob/c0573ed0a7dc3e3b4d2e70da47f97cc51a35524f/src/RoslynAnalyzers/Utilities/Compiler/CodeMetrics/CodeAnalysisMetricData.EventMetricData.cs)
- [`CodeAnalysisMetricData.FieldMetricData.cs`](https://github.com/dotnet/roslyn/blob/c0573ed0a7dc3e3b4d2e70da47f97cc51a35524f/src/RoslynAnalyzers/Utilities/Compiler/CodeMetrics/CodeAnalysisMetricData.FieldMetricData.cs)
- [`CodeAnalysisMetricData.MethodMetricData.cs`](https://github.com/dotnet/roslyn/blob/c0573ed0a7dc3e3b4d2e70da47f97cc51a35524f/src/RoslynAnalyzers/Utilities/Compiler/CodeMetrics/CodeAnalysisMetricData.MethodMetricData.cs)
- [`CodeAnalysisMetricData.NamedTypeMetricData.cs`](https://github.com/dotnet/roslyn/blob/c0573ed0a7dc3e3b4d2e70da47f97cc51a35524f/src/RoslynAnalyzers/Utilities/Compiler/CodeMetrics/CodeAnalysisMetricData.NamedTypeMetricData.cs)
- [`CodeAnalysisMetricData.NamespaceMetricData.cs`](https://github.com/dotnet/roslyn/blob/c0573ed0a7dc3e3b4d2e70da47f97cc51a35524f/src/RoslynAnalyzers/Utilities/Compiler/CodeMetrics/CodeAnalysisMetricData.NamespaceMetricData.cs)
- [`CodeAnalysisMetricData.PropertyMetricData.cs`](https://github.com/dotnet/roslyn/blob/c0573ed0a7dc3e3b4d2e70da47f97cc51a35524f/src/RoslynAnalyzers/Utilities/Compiler/CodeMetrics/CodeAnalysisMetricData.PropertyMetricData.cs)
- [`CodeAnalysisMetricData.cs`](https://github.com/dotnet/roslyn/blob/c0573ed0a7dc3e3b4d2e70da47f97cc51a35524f/src/RoslynAnalyzers/Utilities/Compiler/CodeMetrics/CodeAnalysisMetricData.cs)
- [`CodeMetricsAnalysisContext.cs`](https://github.com/dotnet/roslyn/blob/c0573ed0a7dc3e3b4d2e70da47f97cc51a35524f/src/RoslynAnalyzers/Utilities/Compiler/CodeMetrics/CodeMetricsAnalysisContext.cs)
- [`ComputationalComplexityMetrics.cs`](https://github.com/dotnet/roslyn/blob/c0573ed0a7dc3e3b4d2e70da47f97cc51a35524f/src/RoslynAnalyzers/Utilities/Compiler/CodeMetrics/ComputationalComplexityMetrics.cs)
- [`MetricsHelper.cs`](https://github.com/dotnet/roslyn/blob/c0573ed0a7dc3e3b4d2e70da47f97cc51a35524f/src/RoslynAnalyzers/Utilities/Compiler/CodeMetrics/MetricsHelper.cs)

```
The MIT License (MIT)

Copyright (c) .NET Foundation and Contributors

All rights reserved.

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.
```

## Aspire dashboard protocol

`src/Passenger.App/Aspire/Protocol/dashboard_service.proto` is copied from
https://github.com/microsoft/aspire, tag v13.6.2, commit af07e33,
`src/Aspire.Hosting/Dashboard/proto/dashboard_service.proto`. Only the generated C# namespace is changed. The C# protoc
generates from it, `DashboardService.cs` and `DashboardServiceGrpc.cs` beside it (`just aspire-protocol`), is under its
licence too.

```
MIT License (MIT)

Copyright (c) .NET Foundation and Contributors

All rights reserved.

Permission is hereby granted, free of charge, to any person obtaining a copy of
this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.
```

## The debug relay's linked objects

The debug relay under `debugger/relay/<rid>/` (`libpassenger-debug.so`, Passenger's own `src/Passenger.DebugRelay`,
which a Debug app on an Android device loads) is linked by its project (`Passenger.DebugRelay.proj`, which
`tools/debug-relay.sh` runs) with objects from .NET's Android workload, its runtime packs
`Microsoft.Android.Runtime.CoreCLR.37.android-arm64` and `Microsoft.Android.Runtime.CoreCLR.37.android-x64` (MIT,
© Microsoft Corporation. All rights reserved.), which carry them under their own notices:

- `crtbegin_so.o` and `crtend_so.o`, Android's C library start and end of a shared library (google/bionic,
  https://android.googlesource.com/platform/bionic/): Copyright (C) 2006 The Android Open Source Project, Apache-2.0.

## The recorder's and the debug relay's Rust standard library

The recorder under `debugger/recorder/` (Passenger's own `src/Passenger.Recorder`, which a program Passenger debugs loads
to record its calls) and the debug relay under `debugger/relay/<rid>/` (Passenger's own `src/Passenger.DebugRelay`,
which a Debug app on a device loads) carry the parts of the Rust standard library they are built with (the recorder
`std`, `core`, `alloc` and `compiler_builtins`, the relay `core`, `alloc` and `compiler_builtins`,
https://github.com/rust-lang/rust), MIT or Apache 2.0 at one's choice, here under the MIT licence:

```
Copyright (c) The Rust Project Contributors

Permission is hereby granted, free of charge, to any person obtaining a copy of this
software and associated documentation files (the "Software"), to deal in the Software
without restriction, including without limitation the rights to use, copy, modify, merge,
publish, distribute, sublicense, and/or sell copies of the Software, and to permit persons
to whom the Software is furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all copies or
substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR IMPLIED,
INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY, FITNESS FOR A PARTICULAR
PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE AUTHORS OR COPYRIGHT HOLDERS BE LIABLE
FOR ANY CLAIM, DAMAGES OR OTHER LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR
OTHERWISE, ARISING FROM, OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER
DEALINGS IN THE SOFTWARE.
```

## SharpDbg and ICorDebugSharp

Passenger's debugger began as a copy of two MIT-licensed projects by Matthew Parker (MattParkerDev), and is
Passenger's own from there:

- `src/Passenger.Debugger` (the engine), `src/Passenger.DebugAdapter` (its adapter), `tests/Debuggees` and the tests
  under `tests/Passenger.Tests/Debugging` started from SharpDbg, https://github.com/MattParkerDev/sharpdbg, at commit
  93b25ac (September 15, 2026).
- `src/Passenger.Debugger.Interop` (the ICorDebug, IMetaDataImport and dbgshim declarations) started from ICorDebugSharp
  0.1.8, whose package declares the MIT licence. Its source is not published, so this copy was recovered from the
  package's assembly with ILSpy, keeping only what its author wrote: the source generators' output was dropped, since
  the build generates it again. It has since been cut to what Passenger's debugger uses: the declarations the engine
  names, and those they name in turn. Its declarations were generated from Microsoft's MIT-licensed `cordebug.h` and
  `cor.h` (https://github.com/dotnet/runtime), and its documentation comments are adapted from the Microsoft .NET
  documentation (https://github.com/dotnet/docs), licensed under the Creative Commons Attribution 4.0 International
  Public License (https://creativecommons.org/licenses/by/4.0/), changed from Markdown into XML documentation comments,
  a reference to a declaration cut since left as plain text.

```
MIT License

Copyright (c) 2026 Matthew Parker

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.
```

## Code from ILSpy and ClrDebug

Two of the debugger's files came with SharpDbg from projects of their own:

- `src/Passenger.Debugger/Decompilation/PortablePdbWriter2.cs` is ILSpy's `PortablePdbWriter`
  (`ICSharpCode.Decompiler/DebugInfo/PortablePdbWriter.cs`, https://github.com/icsharpcode/ILSpy), changed to decompile
  its files in parallel and return their text: MIT, Copyright (c) 2018 Siegfried Pammer, as the file's header in ILSpy
  says.
- `src/Passenger.Debugger/ClrDebugExtensions.cs` began as ClrDebug's .NET Core sample (`Samples/NetCore/Program.cs` at
  commit 5f46218, https://github.com/lordmilko/ClrDebug): its automatic attach, and its manual one kept in comments.
  MIT, Copyright (c) 2022 lordmilko.

```
Copyright (c) 2018 Siegfried Pammer

Permission is hereby granted, free of charge, to any person obtaining a copy of this
software and associated documentation files (the "Software"), to deal in the Software
without restriction, including without limitation the rights to use, copy, modify, merge,
publish, distribute, sublicense, and/or sell copies of the Software, and to permit persons
to whom the Software is furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all copies or
substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR IMPLIED,
INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY, FITNESS FOR A PARTICULAR
PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE AUTHORS OR COPYRIGHT HOLDERS BE LIABLE
FOR ANY CLAIM, DAMAGES OR OTHER LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR
OTHERWISE, ARISING FROM, OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER
DEALINGS IN THE SOFTWARE.
```

```
MIT License

Copyright (c) 2022 lordmilko

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.
```

## Godot's GDScript tokenizer, parser and analyzer

`src/Passenger.Workspace/GDScript/` (`GDScriptToken.cs`, `GDScriptTokenizer.cs`, `GDScriptNodes.cs` and the
`GDScriptParser` files) is a port to C# of the Godot Engine's GDScript tokenizer and parser,
`modules/gdscript/gdscript_tokenizer.cpp`, `gdscript_tokenizer.h`, `gdscript_parser.cpp` and `gdscript_parser.h` at
commit 6b1d9928daae3867beddb1110a99468b4b09cf34 (4.8-stable) of https://github.com/godotengine/godot: their tokens,
nodes, parse rules and error messages, kept as Godot words them. `GDScriptAnalyzer` (with `GDScriptType`,
`GDScriptAnalysis` and `GodotEngineApi`) ports the typing of `modules/gdscript/gdscript_analyzer.cpp` and
`gdscript_analyzer.h` at the same commit (its data types, how a declaration, an override's return and each expression
are typed), with the return types of `gdscript_utility_functions.cpp`'s functions and the symbols' wording of
`language_server/gdscript_extend_parser.cpp`; its warnings and errors (`GDScriptAnalyzer.Warnings.cs`, `.Expressions.cs`,
`.Operations.cs`, `.Statics.cs`, `.Containers.cs`, `.Declarations.cs`, `.Names.cs`, `.Constants.cs`, `.Cycles.cs`,
`.Evaluated.cs` and `.Inheritance.cs`, `GDScriptWarnings.cs` and `GDScriptAnalysis`'s filtering by a project's settings
and `@warning_ignore`) port where `gdscript_analyzer.cpp` and `gdscript_parser.cpp` (its export and `@onready`
annotations among them) push them, the same at 4.7.2-stable but where its words differ, which an API of 4.7's is given,
with `gdscript_warning.cpp` and `gdscript_warning.h`'s names, default levels and words; `.Evaluated.cs` also ports the argument checks and words of
`core/variant/variant_utility.cpp`'s floor, ceil, round, abs, sign, snapped and lerp, of
`modules/gdscript/gdscript_utility_functions.cpp`'s len, char and ord, and `core/math/color.cpp`'s `html_is_valid` and
`find_named_color`'s reading of a colour's name, at both commits.
`GDScript/GodotRenames.json` is the table of the Godot 3 names Godot 4 renamed that the analyzer's errors hint at (its
`renamed_in_godot_4_hint`), written by `just godot-renames` (`tools/godot-renames.py`) from
`editor/project_upgrade/renames_map_3_to_4.cpp` at the same commit: the maps `check_for_renamed_identifier` reads.
`GDScriptConversions.cs` is the table of `Variant::can_convert_strict` in `core/variant/variant.cpp` at the same commit
(the same at 4.7.2-stable, ed1daf0bf001b61586d9930840f2f1394092c079), which a built-in type's constructor's warnings read,
with `Variant::can_convert`'s for a cast's errors, and the Object rows of `core/variant/variant_op.cpp`'s operator table,
which the API's dump leaves out, beside the dump's own operators for an operand's errors; `GDScriptAnalyzer.Operations.cs`
also takes `Variant::is_type_shared`'s types from `variant.cpp` and its evaluators' failure words (division and modulo by
zero, a negative shift) from `core/variant/variant_op.h`.
The scripts of the parser's and warnings' unit tests (`tests/Passenger.UnitTests/Godot/GDScriptParserTests.cs`,
`GDScriptWarningsTests.cs`) are in part Godot's own, `modules/gdscript/tests/scripts/parser/errors`, `parser/warnings`
and `analyzer/warnings`, at the same commit.

```
Copyright (c) 2014-present Godot Engine contributors (see AUTHORS.md).
Copyright (c) 2007-2014 Juan Linietsky, Ariel Manzur.

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.
```

## Reqnroll's step matching

`src/Passenger.Workspace/Gherkin/StepExpressions.cs` is a port to C# of how Reqnroll makes a step definition's expression
into the regular expression it matches a step with, from https://github.com/reqnroll/Reqnroll at its tag v3.3.4 (commit
33eeea2298e62d53355ecc36e487b1fcbc0d9270): `Reqnroll/Bindings/CucumberExpressions/CucumberExpressionDetector.cs` (whether an
expression is a Cucumber Expression), `ReqnrollCucumberExpression.cs` (its `{string}`),
`CucumberExpressionParameterTypeRegistry.cs` and `UserDefinedCucumberExpressionParameterTypeTransformation.cs` (the
parameter types, a transformation's regular expression), `Reqnroll/Bindings/RegexFactory.cs` (a regular expression
anchored to the whole step) and `Reqnroll/Bindings/StepDefinitionRegexCalculator.cs` (a method named for its step).
`StepMatcher.cs` beside it follows the matching rules of `Reqnroll/Infrastructure/StepDefinitionMatchService.cs` and
`Reqnroll/Bindings/BindingScope.cs` at the same commit: the order of its checks and how a scope's fit is counted.
`GherkinDialects.cs` beside them holds `ReqnrollProvider`, a port of `Reqnroll/Parser/ReqnrollGherkinDialectProvider.cs` at
the same commit: a `# language:` naming a region Gherkin lacks read in its language's keywords under the name written.
`FeatureReading.cs` beside them tells a scenario an outline as `Reqnroll.Parser/ReqnrollGherkinParser.cs`'s
`CreateScenario` builds one at the same commit: wherever it has examples, whatever its keyword. `GeneratorChecks.cs`
beside them refuses a feature Gherkin reads as that file's `CheckSemanticErrors` does at the same commit, by its four
checks in `Reqnroll.Parser/SemanticValidators/` (`DuplicateScenariosValidator.cs`, `DuplicateExamplesValidator.cs`,
`MissingExamplesValidator.cs` and `DuplicateExamplesColumnHeadersValidator.cs`), in their words at the places they name.
`StepConversions.cs` beside them is a port of `Reqnroll/Bindings/StepArgumentTypeConverter.cs` at the same commit (which
text a step definition's parameter takes: its transformations, an enum, a Guid as
`Reqnroll/Assist/ValueRetrievers/GuidValueRetriever.cs` reads one, and .NET's own converters in the binding culture).
`TableColumns.cs` beside them is a port of `Reqnroll/Assist/TEHelpers.cs` and `Reqnroll/Assist/TableExtensionMethods.cs`
at the same commit (which of a table's names a member takes, a table read by its header or its first column), with
`ToIdentifier` and its table of accented letters from `Reqnroll/Tracing/CodeFormattingExtensions.cs`.

```
BSD 3-Clause License

Copyright (c) 2024-2025, Reqnroll

Redistribution and use in source and binary forms, with or without
modification, are permitted provided that the following conditions are met:

1. Redistributions of source code must retain the above copyright notice, this
   list of conditions and the following disclaimer.

2. Redistributions in binary form must reproduce the above copyright notice,
   this list of conditions and the following disclaimer in the documentation
   and/or other materials provided with the distribution.

3. Neither the name of the copyright holder nor the names of its
   contributors may be used to endorse or promote products derived from
   this software without specific prior written permission.

THIS SOFTWARE IS PROVIDED BY THE COPYRIGHT HOLDERS AND CONTRIBUTORS "AS IS"
AND ANY EXPRESS OR IMPLIED WARRANTIES, INCLUDING, BUT NOT LIMITED TO, THE
IMPLIED WARRANTIES OF MERCHANTABILITY AND FITNESS FOR A PARTICULAR PURPOSE ARE
DISCLAIMED. IN NO EVENT SHALL THE COPYRIGHT HOLDER OR CONTRIBUTORS BE LIABLE
FOR ANY DIRECT, INDIRECT, INCIDENTAL, SPECIAL, EXEMPLARY, OR CONSEQUENTIAL
DAMAGES (INCLUDING, BUT NOT LIMITED TO, PROCUREMENT OF SUBSTITUTE GOODS OR
SERVICES; LOSS OF USE, DATA, OR PROFITS; OR BUSINESS INTERRUPTION) HOWEVER
CAUSED AND ON ANY THEORY OF LIABILITY, WHETHER IN CONTRACT, STRICT LIABILITY,
OR TORT (INCLUDING NEGLIGENCE OR OTHERWISE) ARISING IN ANY WAY OUT OF THE USE
OF THIS SOFTWARE, EVEN IF ADVISED OF THE POSSIBILITY OF SUCH DAMAGE.
```

## Reqnroll for Visual Studio's table layout

`src/Passenger.Workspace/Gherkin/GherkinFormatter.cs` keeps the text a table's row holds after its last bar after its
aligned cells, trimmed and one cell padding from the bar, as `GetUnfinishedTableCell` and `FormatTable` of
`Reqnroll.VisualStudio/Editor/Services/Formatting/GherkinDocumentFormatter.cs` keep it, from
https://github.com/reqnroll/Reqnroll.VisualStudio at its tag v2026.1.477 (commit
fb6134a5d5ebe8a98b681d7669a51f40c73e3ab6); `tests/Passenger.UnitTests/Gherkin/GherkinFormatterTests.cs` takes its rows
for that from `Should_not_remove_unfinished_cells_when_formatting_table` in
`Tests/Reqnroll.VisualStudio.Tests/Editor/Services/GherkinDocumentFormatterTests.cs` at the same commit.

```
BSD 3-Clause License

Copyright (c) 2019-2024, Gaspar Nagy (Spec Solutions), Reqnroll

Redistribution and use in source and binary forms, with or without
modification, are permitted provided that the following conditions are met:

1. Redistributions of source code must retain the above copyright notice, this
   list of conditions and the following disclaimer.

2. Redistributions in binary form must reproduce the above copyright notice,
   this list of conditions and the following disclaimer in the documentation
   and/or other materials provided with the distribution.

3. Neither the name of the copyright holder nor the names of its
   contributors may be used to endorse or promote products derived from
   this software without specific prior written permission.

THIS SOFTWARE IS PROVIDED BY THE COPYRIGHT HOLDERS AND CONTRIBUTORS "AS IS"
AND ANY EXPRESS OR IMPLIED WARRANTIES, INCLUDING, BUT NOT LIMITED TO, THE
IMPLIED WARRANTIES OF MERCHANTABILITY AND FITNESS FOR A PARTICULAR PURPOSE ARE
DISCLAIMED. IN NO EVENT SHALL THE COPYRIGHT HOLDER OR CONTRIBUTORS BE LIABLE
FOR ANY DIRECT, INDIRECT, INCIDENTAL, SPECIAL, EXEMPLARY, OR CONSEQUENTIAL
DAMAGES (INCLUDING, BUT NOT LIMITED TO, PROCUREMENT OF SUBSTITUTE GOODS OR
SERVICES; LOSS OF USE, DATA, OR PROFITS; OR BUSINESS INTERRUPTION) HOWEVER
CAUSED AND ON ANY THEORY OF LIABILITY, WHETHER IN CONTRACT, STRICT LIABILITY,
OR TORT (INCLUDING NEGLIGENCE OR OTHERWISE) ARISING IN ANY WAY OUT OF THE USE
OF THIS SOFTWARE, EVEN IF ADVISED OF THE POSSIBILITY OF SUCH DAMAGE.
```

## .NET MAUI's SceneDelegate

The SceneDelegate Make the Mobile Edits writes beside a .NET MAUI app's Apple head's Info.plist
(`MobileHeads.DelegateText` in `src/Passenger.App/Mobile/MobileHeads.cs`), and the scene configuration it names there, are
those of .NET MAUI's own templates, `content/templates/maui-mobile/Platforms/iOS/SceneDelegate.cs` and its `Info.plist` in
Microsoft.Maui.Templates.net11 11.0.0, from https://github.com/dotnet/maui (commit
4e6582f7397a5736bc85984228c549d09a85a1de), under the MIT License below.

```
The MIT License (MIT)

Copyright (c) .NET Foundation and Contributors

All rights reserved.

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.
```

## .NET MAUI's XAML generator's file names

The names Passenger finds what .NET MAUI's XAML source generator wrote of a XAML file by, its InitializeComponent and its
Hot Reload patch (`GeneratedMarkup.HintOf` in `src/Passenger.Roslyn.Extension/GeneratedMarkup.cs`), are made as that
generator's own `GetHintName` makes them, ported from `src/Controls/src/SourceGen/XamlGenerator.cs` in
https://github.com/dotnet/maui at tag 11.0.0 (commit d153424cc4c11f1825691857b2b9cedb7fc90e5f), under the MIT License below.

```
The MIT License (MIT)

Copyright (c) .NET Foundation and Contributors

All rights reserved.

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.
```

## .NET MAUI's C# expressions' prefixed types and interpolation holes

Which hole of a C# expression in a .NET MAUI page's XAML is put in parentheses for an alias's member it names
(`global::`), and where its alignment or format starts (`MauiExpressionCode.Aliased` in
`src/Passenger.Xaml/Dialects/MauiExpressionCode.cs`), are found as MAUI's XAML source generator's own
`WrapHoleGlobalAlias`, `TryFindInterpolationClauseIndex`, `MaskAliasQualifiers`, `FindInterpolationClauseIndexFallback`
and `TrySkipBalancedGenericArguments` find them; which type named by a XAML prefix is written as its C# name, read again
until nothing changes (`MauiExpressionCode.Prefixed`, `ReadOtherwise`), as its `ResolveXmlnsPrefixes`,
`ResolveXmlnsPrefixesPass`, `GetLiteralSegmentSpans`, `OverlapsLiteralSegment`, `SpansFormatClauseStartBoundary`,
`IsPrecededByMemberAccess`, `IsFollowedByMemberAccess`, `IsConditionalSeparatorColon` and `IsTupleElementLabelSyntax`
read them, and an argument's name as its `IsNamedArgumentSyntax` reads one; what a name reaches from the page
(`MauiExpressionScope` in `src/Passenger.Xaml/Dialects/MauiExpressionScope.cs`) as its `HasMemberInExpressionScope`,
`HasExpressionRootInScope`, `HasNamespaceOrTypeInCompilationScope`, `TryCollectAccessibleNestedTypes`,
`HasStaticOrNestedMember`, `HasImportedStaticMemberInCompilationScope`, `ResolveNamespaceSymbol` and
`MemberResolver.HasMember` ask it; the call an argument stands in and the types its target and a member chain step
through (`MauiExpressionScope.TakesParameter`, `PrefersPrefixedType`, and `src/Passenger.Xaml/Dialects/MauiCallText.cs`)
as its `TryFindEnclosingArgumentListOpener`, `TryExtractInvocationTarget`, `TryHasMatchingParameterOnEnclosingCall`,
`TryResolveExpressionTargetTypes`, `ShouldPreferXmlnsTypeOverExpressionRoot`, `CanExpressionRootStepMemberChain`,
`StepReceiversForSegment`, `TryExtractMemberAccessSegments`, `ParseSegment` and the helpers they call find them, with
`GetAllMembers` of `ITypeSymbolExtensions.cs`; the names an expression declares itself
(`src/Passenger.Xaml/Dialects/MauiExpressionNames.cs`) as its `HasEnclosingLocalOrParameter`,
`HasShallowVariableDeclaration` and `HasShallowStatementDeclaration` find them; and the C# name of a prefixed type no
type has (`XamlExpressions` in `src/Passenger.Xaml/Features/XamlExpressions.cs`) as `ResolveXmlnsPrefixesPass` and
`GetClrNamespace` of `XmlTypeExtensions.cs` write it. Each is ported from `src/Controls/src/SourceGen/` in
https://github.com/dotnet/maui at tag 11.0.20 (commit 85a476d96bf7ec229fc2101ac8eb7e57fa7cf806), under the MIT License
below.

```
The MIT License (MIT)

Copyright (c) .NET Foundation and Contributors

All rights reserved.

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.
```

## dotnet new's template constraints

How New Item reads a template's constraints before dotnet new would refuse it (`TemplateConstraints` in
`src/Passenger.App/Templates/TemplateConstraints.cs`) follows the .NET SDK's own readers in https://github.com/dotnet/sdk
at commit 8cb73f9103d817fba5ef6473dd199226310ea9c9: its project-capability constraint and capability expressions as
`src/Cli/dotnet/Commands/New/MSBuildEvaluation/ProjectCapabilityConstraint.cs`, `CapabilityExpressionEvaluator.cs` (ported)
and `MSBuildEvaluator.cs` read them; its os, host, sdk-version and workload constraints and their arguments as
`src/TemplateEngine/Microsoft.TemplateEngine.Edge/Constraints/` reads them (`OSConstraint.cs`, `HostConstraint.cs`,
`SdkVersionConstraintFactory.cs`, `WorkloadConstraintFactory.cs`, `ConstraintsExtensions.cs`); and the installed workloads
as `src/Cli/dotnet/Commands/Workload/` records them, under the MIT License below.

```
The MIT License (MIT)

Copyright (c) .NET Foundation and Contributors

All rights reserved.

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.
```

## WinUI's XAML diagnostics

The declarations through which Passenger's WinUI inspector calls WinUI's XAML diagnostics in a WinUI app
(`src/Passenger.Inspector.WinUI/Diagnostics.cs`, `VisualTree.cs` and `Tap.cs`: the interface ids and method slots of
IXamlDiagnostics, IVisualTreeService and IVisualTreeServiceCallback, the SourceInfo, VisualElement, ParentChildRelation,
PropertyChainSource and PropertyChainValue structs, and BaseValueSource's values) follow
`Samples/WinUISnoop/WinUISnoopTap/xamlOM.h` of the Windows UI Library, https://github.com/microsoft/microsoft-ui-xaml
(commit edd107d4f7312f6dad40c4bc797f4c1b290d0143), under the MIT License below.

```
MIT License

Copyright (c) Microsoft Corporation. All rights reserved.

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE
```

## Windows Forms' designer code as CodeDOM and the classic designer write it

`src/Passenger.Workspace/WinForms/FormCode.cs` writes a string's and a number's literal as CodeDOM's C# generator does,
ported from `QuoteSnippetString`, `QuoteSnippetStringCStyle` and `GeneratePrimitiveExpression` of
`src/libraries/System.CodeDom/src/Microsoft/CSharp/CSharpCodeGenerator.cs` in https://github.com/dotnet/runtime (commit
ae989d4dc9599943d80ff5ba833ec07eead71a11), and flags ored as its `GenerateBinaryOperatorExpression` breaks them.
`src/Passenger.Workspace/WinForms/FormModel.cs` and `FormEdits.cs` place InitializeComponent's parts in the order
`CodeMethodMap.cs`, `ComponentCodeDomSerializer.cs`, `CodeDomSerializerBase.cs` and `ControlCodeDomSerializer.cs` of
https://github.com/dotnet/winforms (commit 8b8398f0dfb4e6c7ffabc4008c8e30317a781aa0) write them, and `FormEdits.cs`
places a pasted control as `UpdatePastePositions` and `UpdatePasteTabIndex` of that repository's `CommandSet.cs` do.
`src/Passenger.Xaml/Localization/ResourceFiles.cs` begins a .resx it makes with the schema and headers that repository's
`ResXResourceWriter` writes. `src/Passenger.Workspace/WinForms/FormScale.cs` ports, from that repository's release/10.0
(commit 5e14dc56b1ce1130a823f46bd633fde4140121f3), `GetScaledBounds`, `ScaleControl` and `ScaleSize` of
`src/System.Windows.Forms/System/Windows/Forms/Control.cs`, all under the MIT License below.

```
The MIT License (MIT)

Copyright (c) .NET Foundation and Contributors

All rights reserved.

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.
```

## Avalonia's Fluent check box and radio button

The check box's and the radio button's templates in `src/Passenger.App/Theme/Shell.axaml` are those of Avalonia's Fluent
theme, `src/Avalonia.Themes.Fluent/Controls/CheckBox.xaml` and `RadioButton.xaml` in https://github.com/AvaloniaUI/Avalonia
at tag 12.2.0 (commit 5d9e6d1b0e87337f74f233bead580db186412357), their presenter's words laid out as Passenger's own
WrappingWords, under the MIT License below.

```
The MIT License (MIT)

Copyright (c) AvaloniaUI OÜ
All Rights Reserved

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.
```

## JetBrains Mono

`src/Passenger.Editor/Fonts/` holds JetBrains Mono 2.304 (Regular, Bold, Italic, Bold Italic), the
editor's font, from https://github.com/JetBrains/JetBrainsMono under the SIL Open Font License 1.1,
whose full text is beside the fonts (`OFL.txt`). The fonts are unmodified.

## Inter

`src/Passenger.App/Fonts/` holds Inter 4.1's hinted faces, the window's font, from `extras/ttf/` of
`Inter-4.1.zip` (https://github.com/rsms/inter/releases/tag/v4.1), Copyright (c) 2016 The Inter Project
Authors, under the SIL Open Font License 1.1, whose full text is beside the fonts (`OFL.txt`, the release's
`LICENSE.txt`). The fonts are unmodified; their SHA-256:

| File | SHA-256 |
|---|---|
| `Inter-Regular.ttf` | `40d692fce188e4471e2b3cba937be967878f631ad3ebbbdcd587687c7ebe0c82` |
| `Inter-Medium.ttf` | `97ad806f526e41546d46365bb3a393145f75b7b1568913db74549ad8b8dba872` |
| `Inter-SemiBold.ttf` | `78a843fade9d4612a5567302fb595b56976eb5fcebf4fea5a5912d638bafcde3` |
| `Inter-Bold.ttf` | `288316099b1e0a47a4716d159098005eef7c0066921f34e3200393dbdb01947f` |

## Selawik

`src/Passenger.Win32/Text/` holds Selawik 1.01 (Regular and Bold), an open face of Segoe UI's widths, in which Windows
Forms draws a form's text on a system that has no Segoe UI of its own, and Passenger the text typed on its design, from
`Selawik_Release.zip`
(https://github.com/microsoft/Selawik/releases/tag/1.01), Copyright 2015 Microsoft Corporation, with Reserved Font Name
Selawik, under the SIL Open Font License 1.1, whose full text is beside the fonts (`OFL.txt`, the repository's
`LICENSE.txt`). The fonts are unmodified; their SHA-256:

| File | SHA-256 |
|---|---|
| `selawk.ttf` | `e9d98518d8ac2817782a9a382430463a2e0793ea68350b695bb727d9a830ee1c` |
| `selawkb.ttf` | `f0db5e174a90e0956ad7d2844bdca1d5e6da92ec65b2c04e57ba9b180668c904` |

## Noto Emoji and Noto Sans Symbols 2

`src/Passenger.Win32/Text/` holds two fonts of Google Fonts (https://github.com/google/fonts at
`d50d12f162efc7bde4ce60f64b03949c56c9f317`, `ofl/notoemoji` and `ofl/notosanssymbols2`), by which Windows Forms draws the
emoji and signs that no font of a system has as outlines: Noto Emoji 3.002, Copyright 2013 Google LLC, and Noto Sans
Symbols 2 2.008, Copyright 2022 The Noto Project Authors (https://github.com/notofonts/symbols), both under the SIL Open
Font License 1.1, whose full text is beside the fonts (`OFL-Noto.txt`). Neither reserves a font name. Noto Sans Symbols 2
is unmodified; Noto Emoji is changed: it is its default weight alone, the tables that vary it taken out by
`tools/one-weight.py` from `NotoEmoji[wght].ttf`
(SHA-256 `de6c18832938afc99caf132b39d6a30a19bac7f2e812e28db2535b4608d27551`). Their SHA-256:

| File | SHA-256 |
|---|---|
| `NotoEmoji.ttf` | `65d8794d403b609345baaf7a656608990a836b27af5650f6cc921088b0b026d6` |
| `NotoSansSymbols2.ttf` | `7d5fb73b7ca67a6798101741f5d280a3d016a56a197afcd4199dbb57b4b82a21` |

## Fluent UI System Icons

`src/Passenger.App/Theme/Icons.axaml` holds path data from Microsoft's Fluent UI System Icons
(https://github.com/microsoft/fluentui-system-icons), written by `tools/icons.py`, which lists every
icon used. A project's web root folder is drawn with Folder Globe, and its Properties folder with Folder
Globe's folder and Calendar Settings' gear, put together by the script.

```
MIT License

Copyright (c) 2020 Microsoft Corporation

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.
```

## Codicons

`src/Passenger.App/Theme/Icons.axaml`'s `Icon.Preview` and `Icon.Selection` are the path data of the `open-preview` and
`list-selection` icons from Visual Studio Code's Codicons (https://github.com/microsoft/vscode-codicons, `src/icons/` at
commit 8d1826a9), unchanged, written by `tools/icons.py`. Copyright (c) Microsoft Corporation. It is licensed under the Creative Commons
Attribution 4.0 International License (CC BY 4.0, https://creativecommons.org/licenses/by/4.0/).

## File Icons

`src/Passenger.App/Theme/FileIconSet.axaml` holds path data written by `tools/file-icons.py`, which lists every
icon used, from three sets the file-icons package (https://github.com/file-icons) draws with: file-icons' own icons
(https://github.com/file-icons/icons, ISC), MFixx, its fork of Font Mfizz (https://github.com/file-icons/MFixx, MIT),
and GitHub's Octicons (https://github.com/primer/octicons, MIT). Which file takes which icon and colour family
(`src/Passenger.App/Explorer/FileIconSet.cs`) follows the file-icons package's own rules
(https://github.com/file-icons/atom, MIT). The F#, Visual Basic, Rust, Swift, Dart, npm, Racket and Haxe icons are
Passenger's own, and the script draws the sets' solid badges (dotenv, Markdown, HTML, PowerShell and the like) as
outlines.

file-icons' icons:

```
Copyright (c) 2016-2021, John Gardner

Permission to use, copy, modify, and/or distribute this software for any
purpose with or without fee is hereby granted, provided that the above
copyright notice and this permission notice appear in all copies.

THE SOFTWARE IS PROVIDED "AS IS" AND THE AUTHOR DISCLAIMS ALL WARRANTIES
WITH REGARD TO THIS SOFTWARE INCLUDING ALL IMPLIED WARRANTIES OF
MERCHANTABILITY AND FITNESS. IN NO EVENT SHALL THE AUTHOR BE LIABLE FOR
ANY SPECIAL, DIRECT, INDIRECT, OR CONSEQUENTIAL DAMAGES OR ANY DAMAGES
WHATSOEVER RESULTING FROM LOSS OF USE, DATA OR PROFITS, WHETHER IN AN
ACTION OF CONTRACT, NEGLIGENCE OR OTHER TORTIOUS ACTION, ARISING OUT OF
OR IN CONNECTION WITH THE USE OR PERFORMANCE OF THIS SOFTWARE.
```

MFixx:

```
Copyright (c) 2013-2015 Fizzed, Inc.
Copyright (c) 2016-2025 John Gardner

Permission is hereby granted, free of charge, to any person obtaining
a copy of this software and associated documentation files (the
"Software"), to deal in the Software without restriction, including
without limitation the rights to use, copy, modify, merge, publish,
distribute, sublicense, and/or sell copies of the Software, and to
permit persons to whom the Software is furnished to do so, subject to
the following conditions:

The above copyright notice and this permission notice shall be
included in all copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND,
EXPRESS OR IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF
MERCHANTABILITY, FITNESS FOR A PARTICULAR PURPOSE AND
NONINFRINGEMENT. IN NO EVENT SHALL THE AUTHORS OR COPYRIGHT HOLDERS BE
LIABLE FOR ANY CLAIM, DAMAGES OR OTHER LIABILITY, WHETHER IN AN ACTION
OF CONTRACT, TORT OR OTHERWISE, ARISING FROM, OUT OF OR IN CONNECTION
WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE SOFTWARE.
```

Octicons:

```
MIT License

Copyright (c) 2026 GitHub Inc.

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.
```

The file-icons package:

```
Copyright (c) 2014-2016 Daniel Brooker
Copyright (c) 2016-2026 John Gardner

Permission is hereby granted, free of charge, to any person obtaining
a copy of this software and associated documentation files (the
"Software"), to deal in the Software without restriction, including
without limitation the rights to use, copy, modify, merge, publish,
distribute, sublicense, and/or sell copies of the Software, and to
permit persons to whom the Software is furnished to do so, subject to
the following conditions:

The above copyright notice and this permission notice shall be
included in all copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND,
EXPRESS OR IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF
MERCHANTABILITY, FITNESS FOR A PARTICULAR PURPOSE AND
NONINFRINGEMENT. IN NO EVENT SHALL THE AUTHORS OR COPYRIGHT HOLDERS BE
LIABLE FOR ANY CLAIM, DAMAGES OR OTHER LIABILITY, WHETHER IN AN ACTION
OF CONTRACT, TORT OR OTHERWISE, ARISING FROM, OUT OF OR IN CONNECTION
WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE SOFTWARE.
```

## Unicode Character Database and CLDR

`src/Passenger.Text/WideCharacters.cs`, the characters the terminal and Vim mode count two columns wide, is derived from the
Unicode Character Database 16.0.0's `EastAsianWidth.txt` and `emoji/emoji-data.txt`
(https://www.unicode.org/Public/16.0.0/ucd/), written by `tools/unicode-widths.py`.
`src/Passenger.Terminal/CursiveJoining.cs`, how each letter of a cursive script joins its neighbours, by which the terminal
places the kashidas that widen an Arabic word, is derived from the Unicode Character Database 16.0.0's `ArabicShaping.txt`
(https://www.unicode.org/Public/16.0.0/ucd/), written by `tools/unicode-joining.py`.
`src/Passenger.Workspace/GDScript/UnicodeIdentifiers.cs`, the characters a GDScript identifier is made of and what its
spoof check reads, is derived from Unicode 18.0.0's `security/IdentifierStatus.txt` and `security/confusables.txt` (UTS
#39) and its Character Database's `Scripts.txt`, `ScriptExtensions.txt`, `PropertyValueAliases.txt`, `UnicodeData.txt`,
`PropList.txt` and `DerivedCoreProperties.txt` (https://www.unicode.org/Public/18.0.0/), written by
`tools/unicode-identifiers.py`.
`src/Passenger.Core/PluralRules.Cldr.cs`, each language's plural rules, `src/Passenger.Core/LikelyScripts.Cldr.cs`, the
script each language is likely written in, and `src/Passenger.Core/LanguagePatterns.Cldr.cs`, how each language Passenger
carries joins a list and writes the units of a while and a size, are derived from the Unicode CLDR 49's
`supplemental/plurals.xml`, `supplemental/likelySubtags.xml` and `main/<language>.xml`
(https://github.com/unicode-org/cldr at tag release-49), written by `tools/cldr.py`.
`src/Passenger.Workspace/GDScript/IdentifierSpoofing.cs` is a port to C# of International Components for Unicode (ICU)
79.1's spoof check, `icu4c/source/i18n/uspoof.cpp` (`checkImpl`) and `uspoof_impl.cpp` (its script sets, restriction
level, numerics and hidden overlay) of https://github.com/unicode-org/icu at tag release-79.1, under the same licence.

```
UNICODE LICENSE V3

COPYRIGHT AND PERMISSION NOTICE

Copyright © 1991-2026 Unicode, Inc.

NOTICE TO USER: Carefully read the following legal agreement. BY
DOWNLOADING, INSTALLING, COPYING OR OTHERWISE USING DATA FILES, AND/OR
SOFTWARE, YOU UNEQUIVOCALLY ACCEPT, AND AGREE TO BE BOUND BY, ALL OF THE
TERMS AND CONDITIONS OF THIS AGREEMENT. IF YOU DO NOT AGREE, DO NOT
DOWNLOAD, INSTALL, COPY, DISTRIBUTE OR USE THE DATA FILES OR SOFTWARE.

Permission is hereby granted, free of charge, to any person obtaining a
copy of data files and any associated documentation (the "Data Files") or
software and any associated documentation (the "Software") to deal in the
Data Files or Software without restriction, including without limitation
the rights to use, copy, modify, merge, publish, distribute, and/or sell
copies of the Data Files or Software, and to permit persons to whom the
Data Files or Software are furnished to do so, provided that either (a)
this copyright and permission notice appear with all copies of the Data
Files or Software, or (b) this copyright and permission notice appear in
associated Documentation.

THE DATA FILES AND SOFTWARE ARE PROVIDED "AS IS", WITHOUT WARRANTY OF ANY
KIND, EXPRESS OR IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF
MERCHANTABILITY, FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT OF
THIRD PARTY RIGHTS.

IN NO EVENT SHALL THE COPYRIGHT HOLDER OR HOLDERS INCLUDED IN THIS NOTICE
BE LIABLE FOR ANY CLAIM, OR ANY SPECIAL INDIRECT OR CONSEQUENTIAL DAMAGES,
OR ANY DAMAGES WHATSOEVER RESULTING FROM LOSS OF USE, DATA OR PROFITS,
WHETHER IN AN ACTION OF CONTRACT, NEGLIGENCE OR OTHER TORTIOUS ACTION,
ARISING OUT OF OR IN CONNECTION WITH THE USE OR PERFORMANCE OF THE DATA
FILES OR SOFTWARE.

Except as contained in this notice, the name of a copyright holder shall
not be used in advertising or otherwise to promote the sale, use or other
dealings in these Data Files or Software without prior written
authorization of the copyright holder.
```

## XAML Styler

The attribute ordering rule groups Reformat Code puts XAML's attributes in when asked
(`XamlFormatSettings.DefaultAttributeOrder` in `src/Passenger.Xaml/Features/XamlFormatSettings.cs`) are XAML Styler's
defaults, its `AttributeOrderingRuleGroups` in `src/XamlStyler/Options/StylerOptions.cs`
(https://github.com/Xavalon/XamlStyler), as are the names of the options Passenger shares with it (Enable attribute
reordering, Remove ending tag of empty element); (c) Xavalon. All rights reserved., under the Apache License 2.0 below.

## Rust's batch file command line

How `WindowsCommandLine.ThroughCmd` (`src/Passenger.Core/WindowsCommandLine.cs`) runs a .cmd or .bat through cmd.exe
follows the Rust standard library's `make_bat_command_line` (https://github.com/rust-lang/rust): cmd's switches, a word
quoted where cmd would read it, a quote in it doubled, each `%` followed by `%cd:~,%`, and a line break refused.
Under the MIT licence (Rust's is MIT or Apache 2.0, at one's choice):

```
Copyright (c) The Rust Project Contributors

Permission is hereby granted, free of charge, to any person obtaining a copy of this
software and associated documentation files (the "Software"), to deal in the Software
without restriction, including without limitation the rights to use, copy, modify, merge,
publish, distribute, sublicense, and/or sell copies of the Software, and to permit persons
to whom the Software is furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all copies or
substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR IMPLIED,
INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY, FITNESS FOR A PARTICULAR
PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE AUTHORS OR COPYRIGHT HOLDERS BE LIABLE
FOR ANY CLAIM, DAMAGES OR OTHER LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR
OTHERWISE, ARISING FROM, OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER
DEALINGS IN THE SOFTWARE.
```

## MSBuild's schemas

`src/Passenger.App/MSBuild/Schemas/` holds `Microsoft.Build.Core.xsd` and `Microsoft.Build.CommonTypes.xsd`, MSBuild's own
schemas of its elements, properties, items, metadata and tasks (`src/MSBuild/MSBuild/` of https://github.com/dotnet/msbuild
at commit c749ea6, November 3, 2026), unchanged but for `AnalysisLevel` in `Microsoft.Build.CommonTypes.xsd`, which also
lists the levels of .NET 7 to 11 (`7.0` to `11.0`, each with `-minimum`, `-recommended` and `-all`) that the SDKs take.
The app embeds them for the code help in project files, which offers and describes what they declare; the .NET SDK does
not carry them.

```
The MIT License (MIT)

Copyright (c) .NET Foundation and contributors

All rights reserved.

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.
```

## Godot's shading language

`src/Passenger.Workspace/GodotShaderTypes.json` is a table of Godot's shading language, written by `just godot-shader-types`
(`tools/godot-shader-types.py`) from two files of the Godot Engine (https://github.com/godotengine/godot) at commit
6b1d9928daae3867beddb1110a99468b4b09cf34, which Godot 4.8 was released from: `servers/rendering/shader_types.cpp`
(each shader type's processor functions, the built-ins each offers, the stage functions each may call, its render and
stencil modes) and `servers/rendering/shader_language.cpp` (the uniform hints of its keyword list, its built-in
functions with their arguments' names, and every entry of its built-in function table in order, constructors too). The
app embeds it for completion, the hover card and the compiler's port in shaders, each candidate offered only where the
Godot found takes it.

`src/Passenger.Workspace/GodotDefaultTheme.json` is a table of Godot's default theme, written by `just godot-theme`
(`tools/godot-theme.py`) from files of the Godot Engine at the same commit: `scene/theme/default_theme.cpp` (each theme
type's items by their kind, and its type variations), `scene/scene_string_names.h` and `core/core_string_names.h` (the
names its constants stand for), the headers of `scene/gui` and `scene/main` (each control's and window's base class),
and `doc/classes` (the class reference's description of each theme item a class documents). The app embeds it to
complete, check and describe the theme items a Godot game's C# names.

`src/Passenger.Workspace/GodotShader/` is a port to C# of the Godot Engine's shader language front end, by which
Passenger checks a shader as Godot reads it: `GodotShaderPreprocessor.cs` ports `servers/rendering/shader_preprocessor.cpp`
and `shader_preprocessor.h` (its directives, macro expansion, includes and error messages, with 4.7.2-stable's reading of
line continuations, at commit ed1daf0bf001b61586d9930840f2f1394092c079, beside 4.8's); `GodotShaderExpression.cs`
ports the tokenizer of `servers/rendering/shader_expression.cpp` and the parser of `core/math/expression.cpp` it runs
on; `GodotPathStrings.cs` ports `simplify_path`, `is_absolute_path`, `get_base_dir` and `path_join` of
`core/string/ustring.cpp`; the `GodotShaderLanguage` files and `GodotShaderNodes.cs` port
`servers/rendering/shader_language.cpp` and `shader_language.h` (its tokenizer, node tree, parser, checks of types,
names, calls and assignments, constant folding, built-in function tables and messages); `GodotShaderWarnings.cs`
ports `servers/rendering/shader_warnings.cpp` and `shader_warnings.h`; `GodotShaderCheck.cs` follows
`editor/shader/shader_text_editor.cpp`'s validation of a shader and an include; and
`src/Passenger.App/Godot/GodotShaderChecker.cs` ports `uniform_to_property_info` of `shader_language.cpp` and `rtos`'s
writing of a number (`String::num` of `core/string/ustring.cpp`); all at commit
6b1d9928daae3867beddb1110a99468b4b09cf34 (4.8-stable), their words kept as Godot words them.

```
Copyright (c) 2014-present Godot Engine contributors (see AUTHORS.md).
Copyright (c) 2007-2014 Juan Linietsky, Ariel Manzur.

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.
```

## TextMate grammars

`src/Passenger.Languages/TextMate/Grammars/` holds the TextMate grammars that colour the files beside the C#, each a
file of Visual Studio Code's own extensions (https://github.com/microsoft/vscode, MIT, Copyright (c) 2015 - present
Microsoft Corporation), unchanged, from the project its header names:

- `xml.tmLanguage.json` (VS Code 1.148.0, `extensions/xml`): from atom/language-xml
  (https://github.com/atom/language-xml), MIT, Copyright (c) 2014 GitHub Inc., which was converted from the TextMate
  bundle textmate/xml.tmbundle, under the TextMate bundle licence below.
- `JSON.tmLanguage.json` (VS Code 1.148.0, `extensions/json`): from microsoft/vscode-JSON.tmLanguage
  (https://github.com/microsoft/vscode-JSON.tmLanguage), MIT, Copyright (c) 2015 simonzack, zertosh, benvie.
- `yaml.tmLanguage.json`, with `yaml-1.0.tmLanguage.json`, `yaml-1.1.tmLanguage.json`, `yaml-1.2.tmLanguage.json`,
  `yaml-1.3.tmLanguage.json` and `yaml-embedded.tmLanguage.json`, which it reads by (VS Code 1.148.0,
  `extensions/yaml`): from RedCMD/YAML-Syntax-Highlighter (https://github.com/RedCMD/YAML-Syntax-Highlighter) at
  commit 53d38bbc, its 1.3.2, MIT, Copyright 2024 RedCMD: a grammar for each version of YAML, a file read by the one
  its `%YAML` directive names and by 1.2's where it names none.
- `markdown.tmLanguage.json` (VS Code 1.148.0, `extensions/markdown-basics`): from microsoft/vscode-markdown-tm-grammar
  (https://github.com/microsoft/vscode-markdown-tm-grammar), MIT, Copyright (c) Microsoft 2018, derived from
  textmate/markdown.tmbundle, under the TextMate bundle licence below.
- `html.tmLanguage.json` (VS Code 1.148.0, `extensions/html`): converted from textmate/html.tmbundle
  (https://github.com/textmate/html.tmbundle), under the TextMate bundle licence below.
- `css.tmLanguage.json` (VS Code 1.148.0, `extensions/css`): from microsoft/vscode-css
  (https://github.com/microsoft/vscode-css), MIT, Copyright (c) Microsoft Corporation, derived from atom/language-css
  and the TextMate bundle textmate/css.tmbundle, under the TextMate bundle licence below.
- `scss.tmLanguage.json` (VS Code 1.148.0, `extensions/scss`): from atom/language-sass
  (https://github.com/atom/language-sass), MIT, Copyright (c) 2014 GitHub Inc., derived from the TextMate bundle
  alexsancho/Sass.tmbundle (https://github.com/alexsancho/Sass.tmbundle), MIT, Copyright (c) 2012 Alex Sancho, as
  atom/language-sass's `LICENSE.md` says.
- `less.tmLanguage.json` (VS Code 1.148.0, `extensions/less`): from radium-v/Better-Less
  (https://github.com/radium-v/Better-Less), MIT, Copyright (c) 2017 John Kreitlow.
- `JavaScript.tmLanguage.json` (VS Code 1.148.0, `extensions/javascript`), and `TypeScript.tmLanguage.json` and
  `TypeScriptReact.tmLanguage.json` (VS Code 1.148.0, `extensions/typescript-basics`): from
  microsoft/TypeScript-TmLanguage (https://github.com/microsoft/TypeScript-TmLanguage), MIT, Copyright (c) Microsoft
  Corporation; VS Code names textmate/javascript.tmbundle, under the TextMate bundle licence below, among the JavaScript
  grammar's sources too.
- `shell-unix-bash.tmLanguage.json` (VS Code 1.148.0, `extensions/shellscript`): from jeff-hykin/better-shell-syntax
  (https://github.com/jeff-hykin/better-shell-syntax), MIT, Copyright (c) 2019 Jeff Hykin.
- `docker.tmLanguage.json` (VS Code 1.148.0, `extensions/docker`): from moby/moby's
  `contrib/syntax/textmate/Docker.tmbundle` (https://github.com/moby/moby), under the Apache License 2.0 below, with
  Docker's NOTICE.
- `ini.tmLanguage.json` (VS Code 1.148.0, `extensions/ini`): converted from textmate/ini.tmbundle
  (https://github.com/textmate/ini.tmbundle), under the TextMate bundle licence below; it colours .editorconfig files.
- `asp-vb-net.tmLanguage.json` (VS Code 1.148.0, `extensions/vb`): converted from textmate/asp.vb.net.tmbundle
  (https://github.com/textmate/asp.vb.net.tmbundle) at commit 72d44550, under the TextMate bundle licence below; it
  colours .vb files before the language server answers.
- `sql.tmLanguage.json` (VS Code 1.144.0, `extensions/sql`): converted from microsoft/vscode-mssql's
  `extensions/mssql/syntaxes/SQL.plist` (https://github.com/microsoft/vscode-mssql) at commit 684648ee, MIT,
  Copyright (c) Microsoft Corporation; it colours .sql files and the database tools' consoles.
- `MagicPython.tmLanguage.json` (VS Code 1.148.0, `extensions/python`): converted from MagicStack/MagicPython
  (https://github.com/MagicStack/MagicPython) at commit 7d0f2b22, its 1.1.1, MIT, Copyright (c) 2015-present MagicStack
  Inc.

The `proto3.tmLanguage.json` grammar comes unchanged from zxh0/vscode-proto3
(https://github.com/zxh0/vscode-proto3/tree/5563d58bc5935213a41ab168f321cf9d99c34fcb), MIT, "Copyright (c) 2016" as its
LICENSE.txt states it, naming no holder; the repository is zxh0's.

And two that colour Razor's .razor and .cshtml files before the language server answers, files of Razor's tooling in
dotnet/roslyn (https://github.com/dotnet/roslyn, where Razor's tooling moved from dotnet/razor; MIT, Copyright (c) .NET
Foundation and Contributors) at the 5.13.0-1.26514.10 server's commit (d82b7f7d), unchanged, under
`src/Razor/src/Razor/src/Microsoft.VisualStudio.RazorExtension/EmbeddedGrammars/`:

- `aspnetcorerazor.tmLanguage.json`: Razor's own grammar, which embeds HTML's and C#'s.
- `csharp.tmLanguage.json`: converted from dotnet/csharp-tmLanguage (https://github.com/dotnet/csharp-tmLanguage), MIT,
  Copyright (c) 2016 .NET Foundation, as its header says; it colours a Markdown file's C# code blocks too.

And one that colours .http and .rest files: `http.tmLanguage.json`, REST Client's grammar, the file
`syntaxes/http.tmLanguage.json` of Huachao/vscode-restclient (https://github.com/Huachao/vscode-restclient, MIT,
Copyright (c) 2016 - present Huachao Mao) at commit 0773d56b, unchanged.

And one that colours Gherkin's .feature files (Reqnroll's and SpecFlow's tests): `feature.tmLanguage.json`, the file
`syntaxes/feature.tmLanguage.json` of the Cucumber (Gherkin) Full Support extension, alexkrechik/VSCucumberAutoComplete
(https://github.com/alexkrechik/VSCucumberAutoComplete, MIT, Copyright (c) 2018 Alexander Krechik) at commit 7722cc93,
its 3.1.1, unchanged.

And three that colour Godot's files, from the Godot Engine's own VS Code extension, godotengine/godot-vscode-plugin
(https://github.com/godotengine/godot-vscode-plugin, MIT, Copyright (c) 2016-2022 The Godot Engine community) at its
tag 2.7.1 (commit 7317ea20), its `syntaxes/` folder, unchanged: `GDScript.tmLanguage.json` (GDScript's .gd files),
`GDResource.tmLanguage.json` (scenes, resources and project.godot, which embeds the other two) and
`GDShader.tmLanguage.json` (Godot's shaders).

And one that colours GraphQL's .graphql, .gql and .graphqls files and an .http file's GraphQL body:
`graphql.tmLanguage.json`, GraphQL's own grammar, the file `packages/vscode-graphql-syntax/grammars/graphql.json` of
graphql/graphiql (https://github.com/graphql/graphiql, MIT, Copyright (c) 2021 GraphQL Contributors, as that package's
`LICENSE` says) at commit 53c2c605, its vscode-graphql-syntax 2.0.0, unchanged.

And one that colours F#'s .fs, .fsi and .fsx files: `fsharp.tmLanguage.json`, the Ionide project's F# grammar, the file
`grammars/fsharp.json` of ionide/ionide-fsgrammar (https://github.com/ionide/ionide-fsgrammar, MIT, Copyright (c) 2015
Krzysztof Cieslak) at commit 0cb968a4, changed only so that a number takes its F# type suffix (`3.5m`, `2uy`, `10L`) in its
colour; it colours a doc comment's Markdown by the Markdown grammar here.

And two that colour Unity's shaders, from tgjones/shaders-tmLanguage (https://github.com/tgjones/shaders-tmLanguage, MIT,
Copyright (c) 2017 Tim Jones) at commit 87c0dca3, its `grammars/` folder, unchanged: `shaderlab.tmLanguage.json`
(`grammars/shaderlab.json`, ShaderLab's .shader files, which embeds the other) and `hlsl.tmLanguage.json`
(`grammars/hlsl.json`, HLSL's .hlsl, .cginc and .compute files and a shader's programs), the grammar VS Code's own HLSL
colouring is converted from.

And one that colours Mermaid's .mmd and .mermaid files and Markdown's Mermaid code blocks: `mermaid.tmLanguage.json`,
the file `packages/tm-grammars/grammars/mermaid.json` of shikijs/textmate-grammars-themes
(https://github.com/shikijs/textmate-grammars-themes) at commit 2efe13e5, built from
bpruitt-goddard/vscode-mermaid-syntax-highlight (https://github.com/bpruitt-goddard/vscode-mermaid-syntax-highlight,
MIT, Copyright (c) 2018 Brian Pruitt-Goddard), its 1.8.1, unchanged.

`gitattributes.tmLanguage.json`, which colours .gitattributes files, is Passenger's own, under Passenger's licence, as is
`datetime-format.tmLanguage.json`, which colours a C# string's date and time format.

Reading them, Passenger leaves out what VS Code's reader passes over (a capture that is not a rule) and lets a rule
that begins with no end never end, as VS Code does, takes YAML's typed scalars (booleans, numbers, null) out of a block
or flow mapping's keys, so a key such as a workflow's `on` is read as a key, ends a shell heredoc only at a line that is
its delimiter alone, as bash does, a C# raw string only at as many quotes as it opened with, as C# does, reads a
Python f-string's format spec as text up to its field's closing brace, a comment in a triple-quoted f-string's field as a
comment, and a statement's opening string past a backslash ending its line, as Python does, and reads Mermaid's
`%%{...}%%` directives, front matter and leading `%%` comments and the kinds of diagram its grammar has no rules for, and
embeds Mermaid in Markdown's `mermaid` and `mmd` fenced code blocks. Where Markdown embeds JSON with comments or JSON Lines, or HTML inside its text, it reads them by the JSON and HTML grammars
here.

```
MIT License

Copyright (c) 2015 - present Microsoft Corporation
Copyright (c) 2014 GitHub Inc.
Copyright (c) 2015 simonzack, zertosh, benvie
Copyright 2024 RedCMD
Copyright (c) Microsoft 2018
Copyright (c) Microsoft Corporation
Copyright (c) 2012 Alex Sancho, http://alexsancho.name/
Copyright (c) 2017 John Kreitlow
Copyright (c) 2019 Jeff Hykin
Copyright (c) .NET Foundation and Contributors
Copyright (c) 2016 .NET Foundation
Copyright (c) 2016 - present Huachao Mao
Copyright (c) 2016-2022 The Godot Engine community
Copyright (c) 2015-present MagicStack Inc.  http://magic.io
Copyright (c) 2018 Alexander Krechik
Copyright (c) 2018 Brian Pruitt-Goddard

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.
```

The TextMate bundles textmate/xml.tmbundle, textmate/markdown.tmbundle, textmate/html.tmbundle,
textmate/css.tmbundle and textmate/javascript.tmbundle, each in its README:

```
If not otherwise specified (see below), files in this repository fall under the following license:

	Permission to copy, use, modify, sell and distribute this
	software is granted. This software is provided "as is" without
	express or implied warranty, and with no claim as to its
	suitability for any purpose.

An exception is made for files in readable text which contain their own license information, or files where an
accompanying file exists (in the same directory) with a "-license" suffix added to the base-name name of the original
file, and an extension of txt, html, or similar. For example "tidy" is accompanied by "tidy-license.txt".
```

moby/moby's NOTICE:

```
Docker
Copyright 2012-2017 Docker, Inc.

This product includes software developed at Docker, Inc. (https://www.docker.com).
```

The Apache License 2.0:

```
Apache License
Version 2.0, January 2004
http://www.apache.org/licenses/

TERMS AND CONDITIONS FOR USE, REPRODUCTION, AND DISTRIBUTION

1. Definitions.

"License" shall mean the terms and conditions for use, reproduction, and distribution as defined by Sections 1 through 9 of this document.

"Licensor" shall mean the copyright owner or entity authorized by the copyright owner that is granting the License.

"Legal Entity" shall mean the union of the acting entity and all other entities that control, are controlled by, or are under common control with that entity. For the purposes of this definition, "control" means (i) the power, direct or indirect, to cause the direction or management of such entity, whether by contract or otherwise, or (ii) ownership of fifty percent (50%) or more of the outstanding shares, or (iii) beneficial ownership of such entity.

"You" (or "Your") shall mean an individual or Legal Entity exercising permissions granted by this License.

"Source" form shall mean the preferred form for making modifications, including but not limited to software source code, documentation source, and configuration files.

"Object" form shall mean any form resulting from mechanical transformation or translation of a Source form, including but not limited to compiled object code, generated documentation, and conversions to other media types.

"Work" shall mean the work of authorship, whether in Source or Object form, made available under the License, as indicated by a copyright notice that is included in or attached to the work (an example is provided in the Appendix below).

"Derivative Works" shall mean any work, whether in Source or Object form, that is based on (or derived from) the Work and for which the editorial revisions, annotations, elaborations, or other modifications represent, as a whole, an original work of authorship. For the purposes of this License, Derivative Works shall not include works that remain separable from, or merely link (or bind by name) to the interfaces of, the Work and Derivative Works thereof.

"Contribution" shall mean any work of authorship, including the original version of the Work and any modifications or additions to that Work or Derivative Works thereof, that is intentionally submitted to Licensor for inclusion in the Work by the copyright owner or by an individual or Legal Entity authorized to submit on behalf of the copyright owner. For the purposes of this definition, "submitted" means any form of electronic, verbal, or written communication sent to the Licensor or its representatives, including but not limited to communication on electronic mailing lists, source code control systems, and issue tracking systems that are managed by, or on behalf of, the Licensor for the purpose of discussing and improving the Work, but excluding communication that is conspicuously marked or otherwise designated in writing by the copyright owner as "Not a Contribution."

"Contributor" shall mean Licensor and any individual or Legal Entity on behalf of whom a Contribution has been received by Licensor and subsequently incorporated within the Work.

2. Grant of Copyright License. Subject to the terms and conditions of this License, each Contributor hereby grants to You a perpetual, worldwide, non-exclusive, no-charge, royalty-free, irrevocable copyright license to reproduce, prepare Derivative Works of, publicly display, publicly perform, sublicense, and distribute the Work and such Derivative Works in Source or Object form.

3. Grant of Patent License. Subject to the terms and conditions of this License, each Contributor hereby grants to You a perpetual, worldwide, non-exclusive, no-charge, royalty-free, irrevocable (except as stated in this section) patent license to make, have made, use, offer to sell, sell, import, and otherwise transfer the Work, where such license applies only to those patent claims licensable by such Contributor that are necessarily infringed by their Contribution(s) alone or by combination of their Contribution(s) with the Work to which such Contribution(s) was submitted. If You institute patent litigation against any entity (including a cross-claim or counterclaim in a lawsuit) alleging that the Work or a Contribution incorporated within the Work constitutes direct or contributory patent infringement, then any patent licenses granted to You under this License for that Work shall terminate as of the date such litigation is filed.

4. Redistribution. You may reproduce and distribute copies of the Work or Derivative Works thereof in any medium, with or without modifications, and in Source or Object form, provided that You meet the following conditions:

     (a) You must give any other recipients of the Work or Derivative Works a copy of this License; and

     (b) You must cause any modified files to carry prominent notices stating that You changed the files; and

     (c) You must retain, in the Source form of any Derivative Works that You distribute, all copyright, patent, trademark, and attribution notices from the Source form of the Work, excluding those notices that do not pertain to any part of the Derivative Works; and

     (d) If the Work includes a "NOTICE" text file as part of its distribution, then any Derivative Works that You distribute must include a readable copy of the attribution notices contained within such NOTICE file, excluding those notices that do not pertain to any part of the Derivative Works, in at least one of the following places: within a NOTICE text file distributed as part of the Derivative Works; within the Source form or documentation, if provided along with the Derivative Works; or, within a display generated by the Derivative Works, if and wherever such third-party notices normally appear. The contents of the NOTICE file are for informational purposes only and do not modify the License. You may add Your own attribution notices within Derivative Works that You distribute, alongside or as an addendum to the NOTICE text from the Work, provided that such additional attribution notices cannot be construed as modifying the License.

     You may add Your own copyright statement to Your modifications and may provide additional or different license terms and conditions for use, reproduction, or distribution of Your modifications, or for any such Derivative Works as a whole, provided Your use, reproduction, and distribution of the Work otherwise complies with the conditions stated in this License.

5. Submission of Contributions. Unless You explicitly state otherwise, any Contribution intentionally submitted for inclusion in the Work by You to the Licensor shall be under the terms and conditions of this License, without any additional terms or conditions. Notwithstanding the above, nothing herein shall supersede or modify the terms of any separate license agreement you may have executed with Licensor regarding such Contributions.

6. Trademarks. This License does not grant permission to use the trade names, trademarks, service marks, or product names of the Licensor, except as required for reasonable and customary use in describing the origin of the Work and reproducing the content of the NOTICE file.

7. Disclaimer of Warranty. Unless required by applicable law or agreed to in writing, Licensor provides the Work (and each Contributor provides its Contributions) on an "AS IS" BASIS, WITHOUT WARRANTIES OR CONDITIONS OF ANY KIND, either express or implied, including, without limitation, any warranties or conditions of TITLE, NON-INFRINGEMENT, MERCHANTABILITY, or FITNESS FOR A PARTICULAR PURPOSE. You are solely responsible for determining the appropriateness of using or redistributing the Work and assume any risks associated with Your exercise of permissions under this License.

8. Limitation of Liability. In no event and under no legal theory, whether in tort (including negligence), contract, or otherwise, unless required by applicable law (such as deliberate and grossly negligent acts) or agreed to in writing, shall any Contributor be liable to You for damages, including any direct, indirect, special, incidental, or consequential damages of any character arising as a result of this License or out of the use or inability to use the Work (including but not limited to damages for loss of goodwill, work stoppage, computer failure or malfunction, or any and all other commercial damages or losses), even if such Contributor has been advised of the possibility of such damages.

9. Accepting Warranty or Additional Liability. While redistributing the Work or Derivative Works thereof, You may choose to offer, and charge a fee for, acceptance of support, warranty, indemnity, or other liability obligations and/or rights consistent with this License. However, in accepting such obligations, You may act only on Your own behalf and on Your sole responsibility, not on behalf of any other Contributor, and only if You agree to indemnify, defend, and hold each Contributor harmless for any liability incurred by, or claims asserted against, such Contributor by reason of your accepting any such warranty or additional liability.

END OF TERMS AND CONDITIONS

APPENDIX: How to apply the Apache License to your work.

To apply the Apache License to your work, attach the following boilerplate notice, with the fields enclosed by brackets "[]" replaced with your own identifying information. (Don't include the brackets!)  The text should be enclosed in the appropriate comment syntax for the file format. We also recommend that a file or class name and description of purpose be included on the same "printed page" as the copyright notice for easier identification within third-party archives.

Copyright [yyyy] [name of copyright owner]

Licensed under the Apache License, Version 2.0 (the "License");
you may not use this file except in compliance with the License.
You may obtain a copy of the License at

http://www.apache.org/licenses/LICENSE-2.0

Unless required by applicable law or agreed to in writing, software
distributed under the License is distributed on an "AS IS" BASIS,
WITHOUT WARRANTIES OR CONDITIONS OF ANY KIND, either express or implied.
See the License for the specific language governing permissions and
limitations under the License.
```

## SchemaStore's JSON schemas

`src/Passenger.Lsp/WebServers/schemas/` holds JSON schemas of the JSON Schema Store
(https://github.com/SchemaStore/schemastore, `src/schemas/json/` at commit 57b2de4b), modified as listed below (each
changed file saying so in its top-level `$comment`), carried
under `web/schemas/`: those the JSON language server checks and completes package.json, tsconfig.json, jsconfig.json,
appsettings.json, launchSettings.json and global.json by (`package.json`, `tsconfig.json`, `jsconfig.json`,
`appsettings.json`, `launchsettings.json`, `global.json`), and those they refer to (`eslintrc.json`, `prettierrc.json`,
`stylelintrc.json`, `ava.json`, `semantic-release.json`, `jscpd.json`, `madge.json`, `nodemon.json`, `quikrun.json`,
`partial-eslint-plugins.json`), under the Apache License 2.0 given under TextMate grammars above, with the Schema
Store's NOTICE:

```
JSON Schema Store
Copyright 2015-Current Mads Kristensen and Contributors
```

Passenger's changes, each where a schema refused what the tool it describes takes or offered what it refuses:

- `appsettings.json`, `launchsettings.json`, `prettierrc.json`: NLog's `internalLogToConsole`,
  `internalLogToConsoleError` and `autoShutdown` default to the booleans their strings named; the defaults their own
  schema refuses are left out (NLog's `targetDefaultWrapper`, rule and filter `{}`, launch settings' `commandName` `""`
  and `ancmHostingModel` `false`, Prettier's `rangeEnd` `null`).
- `appsettings.json`: keys are taken in any case, as .NET's configuration reads them: Serilog's (its section's, a
  minimum level's and a method call's) each also under a pattern of its name that ignores case, and a required key
  (Serilog's `Name`, Kestrel's `Url`, NLog's `type` and `logger`, elmah.io's `ApiKey` and `LogId`) required only where
  no key is it in another case.
- `partial-eslint-plugins.json`: the rules of eslint-plugin-import, eslint-plugin-unicorn and eslint-plugin-vue are
  named by the plugin's short name (`import/no-unresolved`), as ESLint names them, where the package's name led them; a
  rule's array form takes its severity alone, where it had to hold an option too;
  `@typescript-eslint/consistent-generic-constructors` takes `constructor` or `type-annotation` as its option, and the
  68 other rules whose option was an object of no properties take options of any kind and number.
- `package.json`: an export or import condition is any name but one starting with a dot or an array index, where it took
  no digit or dot.
- `stylelintrc.json`: a rule that takes a number takes it first in its array form, where the number had to be one of an
  enum holding only `{}`.
- `tsconfig.json`, `jsconfig.json`: a compiler option's named value is taken in any case, as TypeScript reads it (`jsx`,
  `moduleResolution`, `newLine`, `moduleDetection`, `importsNotUsedAsValues`, `fallbackPolling`, `watchDirectory`,
  `watchFile`), each enum beside a pattern of its values that ignores case.
- `tsconfig.json`: ts-node's `scopeDir` has no default, the sentence that stood as one now its description.

## The Compose specification's schema

`src/Passenger.Lsp/WebServers/schemas/compose-spec.json` is the Compose specification's JSON schema
(https://github.com/compose-spec/compose-spec, `schema/compose-spec.json` at commit 6b3a2a93), modified as below (the
file saying so in its top-level `$comment`),
carried under `web/schemas/`: the YAML language server checks and completes compose files (`compose.yaml`,
`docker-compose.yml` and their variants) by it, under the Apache License 2.0 given under TextMate grammars above, with
the Compose Specification's NOTICE:

```
The Compose Specification
Copyright 2020 The Compose Specification Authors
```

Passenger's change: a field that takes only certain words (`pull_policy`'s pattern, and the enums of `cgroup`, a
volume's `type`, a bind's `recursive` and `selinux`, a schedule's `concurrency` and `missed_fires`, a watch's `action`,
an update's and a rollback's `order`, `gpus`' `all` and a dependency's `condition`) also takes a value holding a
variable, which Compose replaces before it reads it (`$defs/interpolated`, added).

## Squash the Creeps (3D) with C#

`site/images/godot-game-dark.webp` and `godot-game-light.webp` picture Squash the Creeps (3D) with C#, from the Godot demo
projects (https://github.com/godotengine/godot-demo-projects, `mono/squash_the_creeps` at commit
b761b4cd5718a7118f2c95eb55f181d0a5f004f1), running in the Game window: © Godot Engine contributors, MIT licence, its
score and words in its Montserrat, under the SIL Open Font License 1.1. `tools/site-shots/samples.py` fetches the game to
take them; Passenger carries none of it.

## Two Web Forms pages and their designer files

The tests write a page's designer file again and compare it with Visual Studio's own. Two pages and the files Visual Studio wrote
for them are in `tests/Passenger.Tests/Designers`; Passenger carries neither:

- `Login.aspx` and `Login.aspx.designer.cs` from https://github.com/dotnet/systemweb-adapters
  (`samples/AuthRemoteFormsAuth/AuthRemoteFormsAuthFramework` at commit f9f44e1a790bf9fa12d8af4f4f45a99c9f4093b5): Copyright (c) .NET Foundation.
  All rights reserved, MIT licence.
- `404.aspx` and `404.aspx.designer.vb` from https://github.com/gaepdit/geco (`GECO` at commit
  07e078c8d17d4032cbad0eeaefc108e4377bb28d), released into the public domain under the Unlicense.

## Two typed data sets of Microsoft's samples

The tests have a Windows Forms app keep its data through two data sets as Visual Studio's designer wrote them, both under the MIT licence, Copyright (c) Microsoft
Corporation. They are in `tests/Passenger.Tests/Designers`, as they were; Passenger carries neither:

- `NorthwindDataSet.Designer.cs` from https://github.com/dotnet/docs-desktop
  (`dotnet-desktop-guide/samples/snippets/csharp/VS_Snippets_Wpf/WPFWithWFAndDatabinding/CSharp/WPFWithWFAndDatabinding` at commit
  542aa2c79729faee79374896d9caaf7bd1201f4e), SHA-256 87106e3392fab50dc65e9919efa259c431f4a935d21e13cd9c5dd030c17cb654.
- `adventureworkslt2008dataset.designer.cs` from https://github.com/dotnet/dotnet-api-docs
  (`snippets/csharp/System.Windows.Controls/DataGrid/FrozenColumnCount` at commit 6522aef11d5b4ff014e08c2c3ec4f99ab54cb75b), SHA-256
  cad22738fdf0fb8475ead9e48b6a2128a2baf77e9b8f17f20bbe9de110c05bbc.

## JustyBase's Netezza catalog SQL

The catalog queries DB Deck reads IBM Netezza through — its columns from `_v_relation_column`, its distribution keys
from `_v_table_dist_map`, its organize keys from `_v_table_organize_column`, its constraints from
`_v_relation_keydata` and a view's definition from `_v_view`, in `src/Passenger.App/Database/DatabaseClient.cs` and
`DatabaseDdl.cs` — are adapted from `JustyBase.NetezzaCatalogSql/NetezzaCatalogSql.cs` in
https://github.com/justybase/JustyBase.NetezzaSql, under the Apache License 2.0 (its text above, under Licence texts).
Passenger's own changes: the queries take the connection's database, schema and table as parameters rather than
written into their text, and read each table's keys, distribution and organization as the explorer and Show DDL
show them.

## Settings, resources and DataSets and the code Visual Studio made of them

The tests make the code of a project's settings, resources and typed DataSets again and compare it with the one Visual Studio's own tool wrote. The files are in
`tests/Passenger.UnitTests/Workspace/CustomTools`, each with its line breaks as Git keeps them; Passenger carries none:

- `ReportingServices` from https://github.com/microsoft/Reporting-Services (`CustomSecuritySample/Properties` at commit
  acc2ee0d1884765e4b5213149430fb063d166719): Copyright (c) 2016 Microsoft, MIT licence.
- `ReportSync` from https://github.com/phires/reportsync (`Properties` at commit 3782d675678218ea355f18e0ae93d9bd5018347e): Copyright
  (c) 2014 dapaxx, MIT licence.
- `BLToolkit` from https://github.com/igor-tkachev/bltoolkit (`Tools/Templates.VB/My Project` at commit
  089fbf3298ac57e46ae919f8ed17a1091db2412e): Copyright (c) 2020 Igor Tkachev, MIT licence.
- `ImOnlyResting` from https://github.com/SwensenSoftware/im-only-resting (`Ior/Properties` at commit
  0c3709024810d886a2f1919a692886f286e7a082): Copyright 2012 Stephen Swensen, Apache License 2.0.
- `EasyLinkFileViewer` from https://github.com/ElektroStudios/Easy-Link-File-Viewer (`Source/GUI/My Project` at commit
  6be0fcb9d5704caa7f1d3aaa688ce31a22e660da): Copyright 2024 ElektroStudios, Apache License 2.0.
- `BulkCrapUninstaller` from https://github.com/BCUninstaller/Bulk-Crap-Uninstaller (`source/BulkCrapUninstaller/Properties` at commit
  30da609384c98ba6e35c6530129541ea4ff3970a): Copyright 2017 Marcin Szeniak, Apache License 2.0. Passenger's change: 14 of its 78
  settings are kept, one of each kind, in both files.
- `Staff`, a typed DataSet's schema and its code in C#, from https://github.com/Mu-selim/Empolyee-Management-System-Next
  (`Next/next_dbDataSet` at commit ea739a96cc05aabea296527fb0b2d420418c105f): Copyright (c) 2022 Muhammad Ahmad Selim, MIT licence.
- `Orders`, one and its code in Visual Basic, from https://github.com/JoaopedroSassi/Pj-SCEP (`db_scepDataSet` at commit
  d8ffdf27b6338a608eca8febdcaf055a3a4c9ad0): Copyright (c) 2021 João Pedro Sassi Granado, MIT licence.
- `ReportSyncResources` and `EasyLinkFileViewerResources`, the resources of the two projects named above, from the same folders and
  commits.
- `MicroWin` from https://github.com/CodingWonders/MicroWin (`MicroWin/Properties` at commit
  eb12f45e320b0ea150b85056f0ea4b728e6c8f3b): Copyright (c) 2025 CodingWonders, MIT licence.
- `Cupscale` and `shipped-files-version` from https://github.com/n00mkrad/cupscale (`Code/Properties` and `Code/Resources` at commit
  35d418c55c80c5426ebd2695c0396c7ad3cc7605): Copyright (c) 2020 N00MKRAD, MIT licence. Passenger's change: its
  pictures' bytes are left out.
- `AppDesigner` from https://github.com/dotnet/project-system (`src/Microsoft.VisualStudio.AppDesigner/Resources` at commit
  1379b2dce76234664ad1b970e0bd72dc95c75e68): Copyright (c) .NET Foundation and Contributors, MIT licence.

## Entity Framework 6's templates

A model of Entity Framework 6 (`.edmx`) has its classes made by T4 templates that a project holds, and those include a file
Visual Studio has. Passenger carries that file, for C# and Visual Basic, from Entity Framework's own tools, at
https://github.com/dotnet/ef6tools, commit bc631b9c83943956ebe3f469d657528f447261b1, unchanged
(src/Passenger.TextTemplates/EntityFramework, carried under `texttemplates/includes/`). MIT licence,
Copyright (c) .NET Foundation and Contributors:

- `EF6.Utility.CS.ttinclude` from `src/EFTools/EntityDesign/TextTemplates/Includes`, SHA-256
  ffbc7f27b820527b1c09fbe959eaa1c64adf3afa7d29b4a1fbab4f0a228ad431.
- `EF6.Utility.VB.ttinclude` from the same folder, SHA-256
  e2a0522e920b77f7f003f58c109bbfc52c54ffed5399b955246b2303ed658e07.
- The seven texts of `src/EFTools/EntityDesign/TemplateResources.resx`, which those files and the templates ask for by name
  (`EntityFramework/EntityFiles.cs`).

The tests run the four templates such a project holds, from the same commit, unchanged
(tests/Passenger.Tests/EntityFramework): `CSharpDbContext.Types.tt`, `CSharpDbContext.Context.tt`, `VBDbContext.Types.tt` and
`VBDbContext.Context.tt` from `src/EFTools/EntityDesign/VisualStudio/InTheBoxItemTemplates/DBContext/EF6`. Passenger never
carries these.
