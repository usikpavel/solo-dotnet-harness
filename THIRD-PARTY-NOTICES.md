# Third-Party Notices

This repository contains third-party software. The project itself is licensed under the MIT
License; see [LICENSE](LICENSE). This file lists every NuGet package restored by the projects in
this repository and the external tools that are downloaded at runtime.

Verification date: 2026-12-08. The list is generated with `dotnet list package --include-transitive`
over every `.csproj` in the repository. `Tools/check` fails when a package reference is not mentioned
in this file. The file is not inherited by a copy of the template: regenerate it for the copy's
own solution and dependency set.

## Special components

| Component | Version | License | Distribution | Notes |
|---|---|---|---|---|
| NAudio | 2.2.1 | MIT | `Tools/play-done` | Permissive; notice retained |
| deslop-ui skill | — | MIT | `Skills/deslop-ui` | UI rules from https://github.com/gwevans/skills; copyright notice and license text retained in `Skills/deslop-ui/LICENSE` |
| SerenaMcpProxy / Serena.DotNet | 0.1.3 / 0.7.2 | MIT | Global tool, not in the repository | The backend is embedded in the package; its dependencies are in the package's own `THIRD-PARTY-NOTICES.md` |
| IssuesMcp (`issues`) | 0.1.0 | MIT | Global tool, not in the repository | Installed with `dotnet tool install -g IssuesMcp`; `Tools/issues/run.cmd` is a thin wrapper with `ISSUES_REPO` |
| PlantUML native build | 1.2026.10 | GPL | Downloaded at runtime by `Tools/uml` | Not distributed with this repository; runs locally |
| roslyn-language-server | current | MIT | Installed at runtime by the `SerenaMcpProxy` package | Not distributed with this repository |
| UTF.Unknown | 2.8.0 | MPL-1.1 | NuGet dependency of the global tool TextKit (`textkit`) | Weak copyleft: the library files remain under MPL-1.1; used unmodified; source at https://github.com/CharsetDetector/UTF-unknown |

## NuGet packages

| Package | Version | License | Scope |
|---|---|---|---|
| Issues.Core | 0.1.0 | MIT | runtime |
| Microsoft.ApplicationInsights | 2.23.0 | MIT | test |
| Microsoft.DiaSymReader | 2.2.10 | MIT | test |
| Microsoft.Extensions.AI.Abstractions | 10.8.3 | MIT | runtime |
| Microsoft.Extensions.Configuration | 10.0.3 | MIT | runtime |
| Microsoft.Extensions.Configuration.Abstractions | 10.0.3 | MIT | runtime |
| Microsoft.Extensions.Configuration.Binder | 10.0.3 | MIT | runtime |
| Microsoft.Extensions.Configuration.EnvironmentVariables | 10.0.3 | MIT | runtime |
| Microsoft.Extensions.Configuration.FileExtensions | 10.0.3 | MIT | runtime |
| Microsoft.Extensions.Configuration.Json | 10.0.3 | MIT | runtime |
| Microsoft.Extensions.DependencyInjection | 10.0.3 | MIT | runtime |
| Microsoft.Extensions.DependencyInjection.Abstractions | 10.0.3 | MIT | runtime |
| Microsoft.Extensions.DependencyModel | 10.0.10 | MIT | test |
| Microsoft.Extensions.FileProviders.Abstractions | 10.0.3 | MIT | runtime |
| Microsoft.Extensions.FileProviders.Physical | 10.0.3 | MIT | runtime |
| Microsoft.Extensions.FileSystemGlobbing | 10.0.3 | MIT | runtime |
| Microsoft.Extensions.Logging | 10.0.3 | MIT | runtime |
| Microsoft.Extensions.Logging.Abstractions | 10.0.3 | MIT | runtime |
| Microsoft.Extensions.Logging.Configuration | 10.0.3 | MIT | runtime |
| Microsoft.Extensions.Logging.Console | 10.0.3 | MIT | runtime |
| Microsoft.Extensions.Options | 10.0.3 | MIT | runtime |
| Microsoft.Extensions.Options.ConfigurationExtensions | 10.0.3 | MIT | runtime |
| Microsoft.Extensions.Primitives | 10.0.3 | MIT | runtime |
| Microsoft.Testing.Extensions.CodeCoverage | 18.12.0 | Microsoft .NET Library License | test |
| Microsoft.Testing.Extensions.Telemetry | 2.5.1 | MIT | test |
| Microsoft.Testing.Extensions.TrxReport | 2.5.1 | MIT | test |
| Microsoft.Testing.Extensions.TrxReport.Abstractions | 2.5.1 | MIT | test |
| Microsoft.Testing.Platform | 2.5.1 | MIT | test |
| Microsoft.Testing.Platform.MSBuild | 2.5.1 | MIT | test |
| ModelContextProtocol | 2.2.0 | Apache-2.0 | runtime |
| ModelContextProtocol.Core | 2.2.0 | Apache-2.0 | runtime |
| Mono.Cecil | 0.11.6 | MIT | test |
| NAudio | 2.2.1 | MIT | runtime |
| NAudio.Asio | 2.2.1 | MIT | runtime |
| NAudio.Core | 2.2.1 | MIT | runtime |
| NAudio.Midi | 2.2.1 | MIT | runtime |
| NAudio.Wasapi | 2.2.1 | MIT | runtime |
| NAudio.WinMM | 2.2.1 | MIT | runtime |
| System.CodeDom | 10.0.0 | MIT | runtime |
| System.CommandLine | 2.0.13 | MIT | runtime |
| System.Management | 10.0.0 | MIT | runtime |
| TUnit | 1.75.0 | MIT | test |
| TUnit.Assertions | 1.75.0 | MIT | test |
| TUnit.Core | 1.75.0 | MIT | test |
| TUnit.Engine | 1.75.0 | MIT | test |

Scope: `runtime` — used by a shipped tool; `test` — test-only. Test-only packages are part of the
source distribution and are listed for completeness.

License texts are shipped with the NuGet packages and at the license URLs referenced by each package.
The MIT text of this project is in [LICENSE](LICENSE).
