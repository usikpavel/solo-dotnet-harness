# Third-Party Notices

This repository contains third-party software. The project itself is licensed under the MIT
License; see [LICENSE](LICENSE). This file lists every NuGet package restored by the projects in
this repository and the external tools that are downloaded at runtime.

Verification date: 2026-12-04. The list is generated with `dotnet list package --include-transitive`
over every `.csproj` in the repository. `Tools/check` fails when a package reference is not mentioned
in this file. The file is not inherited by a copy of the template: regenerate it for the copy's
own solution and dependency set.

## Special components

| Component | Version | License | Distribution | Notes |
|---|---|---|---|---|
| FluentAssertions | 8.11.0 | Xceed Community License | Test projects of the vendored `serena-dotnet` | Free for open-source and non-commercial use; commercial use requires a paid Xceed license |
| NAudio | 2.2.1 | MIT | `Tools/play-done` | Permissive; notice retained |
| serena-dotnet upstream | 0.4.0, commit `438c730` | MIT | Vendored source in `Tools/serena-dotnet/upstream` | Copyright (c) 2026 Damon German; the license text is preserved in `Tools/serena-dotnet/upstream/LICENSE` |
| PlantUML native build | 1.2026.10 | GPL | Downloaded at runtime by `Tools/uml` | Not distributed with this repository; runs locally |
| roslyn-language-server | current | MIT | Installed at runtime by `serena-dotnet` | Not distributed with this repository |
| UTF.Unknown | 2.8.0 | MPL-1.1 | NuGet dependency of `Tools/fetch-source` | Weak copyleft: the library files remain under MPL-1.1; used unmodified; source at https://github.com/CharsetDetector/UTF-unknown |

## NuGet packages

| Package | Version | License | Scope |
|---|---|---|---|
| AngleSharp | 1.11.0 | MIT | vendored upstream |
| coverlet.collector | 6.0.4 | MIT | vendored upstream |
| CSharpFunctionalExtensions | 3.7.0 | MIT | vendored upstream |
| FluentAssertions | 8.11.0 | Xceed Community License | vendored upstream |
| Fluid.Core | 2.41.2 | MIT | vendored upstream |
| MessagePack | 2.5.307 | MIT | vendored upstream |
| MessagePack.Annotations | 2.5.307 | MIT | vendored upstream |
| Microsoft.ApplicationInsights | 2.23.0 | MIT | test |
| Microsoft.Build.Tasks.Git | 10.0.401 | MIT | vendored upstream |
| Microsoft.CodeCoverage | 17.14.2 | MIT | vendored upstream |
| Microsoft.Data.Sqlite | 10.0.10 | MIT | vendored upstream |
| Microsoft.Data.Sqlite.Core | 10.0.10 | MIT | vendored upstream |
| Microsoft.DiaSymReader | 2.2.10 | MIT | test |
| Microsoft.Extensions.AI.Abstractions | 10.3.0 | MIT | vendored upstream |
| Microsoft.Extensions.AI.Abstractions | 10.8.3 | MIT | runtime |
| Microsoft.Extensions.Caching.Abstractions | 10.0.3 | MIT | vendored upstream |
| Microsoft.Extensions.Configuration | 10.0.0 | MIT | vendored upstream |
| Microsoft.Extensions.Configuration | 10.0.3 | MIT | runtime |
| Microsoft.Extensions.Configuration.Abstractions | 10.0.3 | MIT | runtime |
| Microsoft.Extensions.Configuration.Binder | 10.0.0 | MIT | vendored upstream |
| Microsoft.Extensions.Configuration.Binder | 10.0.3 | MIT | runtime |
| Microsoft.Extensions.Configuration.CommandLine | 10.0.0 | MIT | vendored upstream |
| Microsoft.Extensions.Configuration.EnvironmentVariables | 10.0.0 | MIT | vendored upstream |
| Microsoft.Extensions.Configuration.FileExtensions | 10.0.0 | MIT | vendored upstream |
| Microsoft.Extensions.Configuration.Json | 10.0.0 | MIT | vendored upstream |
| Microsoft.Extensions.Configuration.UserSecrets | 10.0.0 | MIT | vendored upstream |
| Microsoft.Extensions.DependencyInjection | 10.0.0 | MIT | vendored upstream |
| Microsoft.Extensions.DependencyInjection | 10.0.3 | MIT | runtime |
| Microsoft.Extensions.DependencyInjection.Abstractions | 10.0.0 | MIT | vendored upstream |
| Microsoft.Extensions.DependencyInjection.Abstractions | 10.0.3 | MIT | runtime |
| Microsoft.Extensions.DependencyModel | 10.0.10 | MIT | test |
| Microsoft.Extensions.DependencyModel | 10.0.2 | MIT | runtime |
| Microsoft.Extensions.Diagnostics | 10.0.0 | MIT | vendored upstream |
| Microsoft.Extensions.Diagnostics.Abstractions | 10.0.3 | MIT | vendored upstream |
| Microsoft.Extensions.FileProviders.Abstractions | 10.0.0 | MIT | vendored upstream |
| Microsoft.Extensions.FileProviders.Abstractions | 10.0.3 | MIT | vendored upstream |
| Microsoft.Extensions.FileProviders.Physical | 10.0.0 | MIT | vendored upstream |
| Microsoft.Extensions.FileSystemGlobbing | 10.0.0 | MIT | vendored upstream |
| Microsoft.Extensions.Hosting | 10.0.0 | MIT | vendored upstream |
| Microsoft.Extensions.Hosting.Abstractions | 10.0.3 | MIT | vendored upstream |
| Microsoft.Extensions.Logging | 10.0.0 | MIT | vendored upstream |
| Microsoft.Extensions.Logging | 10.0.3 | MIT | runtime |
| Microsoft.Extensions.Logging.Abstractions | 10.0.0 | MIT | vendored upstream |
| Microsoft.Extensions.Logging.Abstractions | 10.0.3 | MIT | runtime |
| Microsoft.Extensions.Logging.Configuration | 10.0.0 | MIT | vendored upstream |
| Microsoft.Extensions.Logging.Configuration | 10.0.3 | MIT | runtime |
| Microsoft.Extensions.Logging.Console | 10.0.0 | MIT | vendored upstream |
| Microsoft.Extensions.Logging.Console | 10.0.3 | MIT | runtime |
| Microsoft.Extensions.Logging.Debug | 10.0.0 | MIT | vendored upstream |
| Microsoft.Extensions.Logging.EventLog | 10.0.0 | MIT | vendored upstream |
| Microsoft.Extensions.Logging.EventSource | 10.0.0 | MIT | vendored upstream |
| Microsoft.Extensions.Options | 10.0.3 | MIT | runtime |
| Microsoft.Extensions.Options.ConfigurationExtensions | 10.0.0 | MIT | vendored upstream |
| Microsoft.Extensions.Options.ConfigurationExtensions | 10.0.3 | MIT | runtime |
| Microsoft.Extensions.Primitives | 10.0.0 | MIT | vendored upstream |
| Microsoft.Extensions.Primitives | 10.0.3 | MIT | runtime |
| Microsoft.NET.StringTools | 17.6.3 | MIT | vendored upstream |
| Microsoft.NET.Test.Sdk | 17.14.2 | MIT | vendored upstream |
| Microsoft.SourceLink.Common | 10.0.401 | MIT | vendored upstream |
| Microsoft.SourceLink.GitHub | 10.0.401 | MIT | vendored upstream |
| Microsoft.Testing.Extensions.CodeCoverage | 18.12.0 | Microsoft .NET Library License | test |
| Microsoft.Testing.Extensions.Telemetry | 2.5.1 | MIT | test |
| Microsoft.Testing.Extensions.TrxReport | 2.5.1 | MIT | test |
| Microsoft.Testing.Extensions.TrxReport.Abstractions | 2.5.1 | MIT | test |
| Microsoft.Testing.Platform | 2.5.1 | MIT | test |
| Microsoft.Testing.Platform.MSBuild | 2.5.1 | MIT | test |
| Microsoft.TestPlatform.ObjectModel | 17.14.2 | MIT | vendored upstream |
| Microsoft.TestPlatform.TestHost | 17.14.2 | MIT | vendored upstream |
| Microsoft.VisualStudio.SolutionPersistence | 1.0.52 | MIT | vendored upstream |
| Microsoft.VisualStudio.Threading.Only | 18.7.23 | MIT | vendored upstream |
| Microsoft.VisualStudio.Validation | 17.13.22 | MIT | vendored upstream |
| ModelContextProtocol | 1.0.0 | Apache-2.0 | vendored upstream |
| ModelContextProtocol | 2.2.0 | Apache-2.0 | runtime |
| ModelContextProtocol.AspNetCore | 1.0.0 | Apache-2.0 | vendored upstream |
| ModelContextProtocol.Core | 1.0.0 | Apache-2.0 | vendored upstream |
| ModelContextProtocol.Core | 2.2.0 | Apache-2.0 | runtime |
| Mono.Cecil | 0.11.6 | MIT | test |
| NAudio | 2.2.1 | MIT | runtime |
| NAudio.Asio | 2.2.1 | MIT | runtime |
| NAudio.Core | 2.2.1 | MIT | runtime |
| NAudio.Midi | 2.2.1 | MIT | runtime |
| NAudio.Wasapi | 2.2.1 | MIT | runtime |
| NAudio.WinMM | 2.2.1 | MIT | runtime |
| Nerdbank.MessagePack | 1.3.88 | MIT | vendored upstream |
| Nerdbank.Streams | 2.13.16 | MIT | vendored upstream |
| Newtonsoft.Json | 13.0.4 | MIT | vendored upstream |
| Parlot | 1.5.9 | BSD-3-Clause | vendored upstream |
| PolyType | 1.4.1 | MIT | vendored upstream |
| SharpToken | 2.0.6 | MIT | vendored upstream |
| SQLitePCLRaw.bundle_e_sqlite3 | 2.1.12 | Apache-2.0 | vendored upstream |
| SQLitePCLRaw.core | 2.1.12 | Apache-2.0 | vendored upstream |
| SQLitePCLRaw.lib.e_sqlite3 | 2.1.12 | Apache-2.0 | vendored upstream |
| SQLitePCLRaw.provider.e_sqlite3 | 2.1.12 | Apache-2.0 | vendored upstream |
| StreamJsonRpc | 2.26.150 | MIT | vendored upstream |
| System.CodeDom | 10.0.0 | MIT | runtime |
| System.CommandLine | 2.0.13 | MIT | runtime |
| System.CommandLine | 2.0.15 | MIT | vendored upstream |
| System.Diagnostics.EventLog | 10.0.0 | MIT | vendored upstream |
| System.IO.Hashing | 10.0.12 | MIT | vendored upstream |
| System.Management | 10.0.0 | MIT | runtime |
| TimeZoneConverter | 7.2.0 | MIT | vendored upstream |
| TUnit | 1.75.0 | MIT | test |
| TUnit.Assertions | 1.75.0 | MIT | test |
| TUnit.Core | 1.75.0 | MIT | test |
| TUnit.Engine | 1.75.0 | MIT | test |
| UTF.Unknown | 2.8.0 | MPL-1.1 | runtime |
| xunit | 2.9.3 | Apache-2.0 | vendored upstream |
| xunit.abstractions | 2.0.3 | Apache-2.0 | vendored upstream |
| xunit.analyzers | 1.18.0 | Apache-2.0 | vendored upstream |
| xunit.assert | 2.9.3 | Apache-2.0 | vendored upstream |
| xunit.core | 2.9.3 | Apache-2.0 | vendored upstream |
| xunit.extensibility.core | 2.9.3 | Apache-2.0 | vendored upstream |
| xunit.extensibility.execution | 2.9.3 | Apache-2.0 | vendored upstream |
| xunit.runner.visualstudio | 3.1.5 | Apache-2.0 | vendored upstream |
| YamlDotNet | 16.3.0 | MIT | vendored upstream |

Scope: `runtime` — used by a shipped tool; `test` — test-only; `vendored upstream` — restored by
the vendored `serena-dotnet` source. Test-only packages are part of the source distribution and are
listed for completeness.

License texts are shipped with the NuGet packages and at the license URLs referenced by each package.
The MIT text of this project is in [LICENSE](LICENSE).
