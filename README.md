# SubfinderGUI

**English** · [简体中文](README.zh-CN.md)

A desktop UI for [subfinder](https://github.com/projectdiscovery/subfinder). Run passive subdomain enumeration, view the results in a structured table, and send them straight to httpx or nuclei.

![.NET](https://img.shields.io/badge/.NET-9.0-512BD4)
![Avalonia](https://img.shields.io/badge/Avalonia-11.3-8B44AC)
![Platform](https://img.shields.io/badge/platform-Windows%2010%2F11-0078D4)
![License](https://img.shields.io/badge/license-MIT-blue)

![Scan page](docs/screenshots/scan-en.png)

## What this is

SubfinderGUI is a **GUI for the subfinder CLI, not a replacement for it**. All enumeration is handled by the \`subfinder\` binary you configure; the app itself does not query passive sources. It adds the parts that are easier to work with in a desktop UI:

- a live results table with source, IP, status and discovery-time columns
- analysis by source, prefix and subdomain depth
- SQLite scan history, including diffs between runs
- API key management for every data source supported by the engine

## Features

**Scan** — Enter one target per line or import a file. Choose from three presets (\`Fast\`, \`Deep\`, \`Free only\`), set the source mode (\`All\` / \`Include\` / \`Exclude\`), and configure rate limits, threads, request timeouts, max runtime, result limits, recursion, proxy, custom resolvers, active-only mode, IP resolution, and match/filter regexes. Results appear as the engine prints them. You can search, copy, and export them as \`txt\`, \`csv\`, or \`jsonl\`.

**Analysis** — See totals for subdomains, sources, resolved IPs and live hosts, along with charts for source contribution, prefix clusters and subdomain depth. Apply one-click filters for sensitive prefixes (\`dev\`, \`staging\`, \`admin\`, etc.), deep subdomains, resolved hosts and live hosts, and combine them with a free-text query.

**Pipeline** — Send the current results to **httpx** (status code, title, technology and web server) or **nuclei** (template and severity). Findings are added to the matching rows, keeping each host's status and scan results together.

**History** — Completed scans are saved automatically. Preview an earlier run, see what was added or removed since the previous run, restore it to the workspace, or run it again with the same options.

**Sources** — Load the live catalog with \`subfinder -ls -oJ\`, merge it with your \`provider-config.yaml\`, and view each source's key status (configured / not configured / no key required). Edit keys in the app and save them back to the YAML file.

**Appearance** — Choose a dark, light or system theme. The UI is available in English and Chinese.

## Requirements

| | |
|:--|:--|
| **OS** | Windows 10 / 11 (tested). CI builds are also provided for Linux x64 and macOS (Intel and Apple Silicon), but those builds have not been fully tested. |
| **Runtime** | [.NET 9 Runtime](https://dotnet.microsoft.com/download/dotnet/9.0) — or use the self-contained build |
| **Engine** | [subfinder](https://github.com/projectdiscovery/subfinder/releases) v2.x — developed and tested with **v2.17.0** |
| **Optional** | [httpx](https://github.com/projectdiscovery/httpx) and [nuclei](https://github.com/projectdiscovery/nuclei) for the pipeline page |

SubfinderGUI does **not** download or bundle the engine. Set the path to your own binary in **Settings → Engine paths**.

## Quick start

\`\`\`bash
git clone https://github.com/wangkkk/SubfinderGUI.git
cd SubfinderGUI
dotnet build
dotnet run --project src/SubfinderGUI
\`\`\`

On first launch, open **Settings** and set the path to your \`subfinder\` executable. Once the engine responds, the status indicator at the bottom of the sidebar turns green and shows the detected version.

Then enter a domain on the **Targets** page, choose a preset, and click **Start scan**.

> Only use this tool on targets you are authorized to test. Passive enumeration still sends requests to third-party data sources on your behalf.

## Screenshots

| Analysis | Pipeline |
|---|---|
| ![Analysis](docs/screenshots/analysis-en.png) | ![Pipeline](docs/screenshots/pipeline-en.png) |

| History | Sources |
|---|---|
| ![History](docs/screenshots/history-en.png) | ![Sources](docs/screenshots/providers-en.png) |

![Settings](docs/screenshots/settings-en.png)

## How it works

The app is a desktop wrapper around a child process.

- \`SubfinderCommandBuilder\` turns \`ScanOptions\` into command-line arguments. It has no I/O and is covered by unit tests. It always adds \`-json -cs -silent -nc -duc\`, and switches from repeated \`-d\` arguments to a temporary \`-dL\` file when there are more than 30 targets.
- \`ProcessRunner\` starts the engine with \`ProcessStartInfo.ArgumentList\` (without going through a shell), uses UTF-8 for standard input and output, and kills the entire process tree when a scan is canceled.
- Output is read line by line from an \`IAsyncEnumerable\` and added to \`ResultStore\`, the shared data source for all pages. The UI batches updates on a 120 ms timer.
- \`HistoryStore\` saves each scan and its results to SQLite in a single transaction.

The app does not query data sources directly. All enumeration is performed by the configured \`subfinder\` engine.

## Project layout

\`\`\`
src/SubfinderGUI/
├─ Models/      ScanOptions, SubdomainResult, ScanSession, ProviderEntry, PipelineHit, AppSettings
├─ Services/    process runner, command builder, parsers, stores, analysis, export, localization
├─ ViewModels/  one per page, plus MainWindowViewModel for navigation
├─ Views/       MainWindow + Pages/ (Scan, Analysis, Pipeline, History, Providers, Settings)
├─ Styles/      theme dictionaries, control styles, icon geometries
├─ Localization/ Strings.zh-CN.axaml, Strings.en.axaml
└─ Assets/      app.ico
tests/SubfinderGUI.Tests/   unit tests + engine integration tests
\`\`\`

MVVM via \`CommunityToolkit.Mvvm\`, DI via \`Microsoft.Extensions.DependencyInjection\`, with the composition root in \`App.OnFrameworkInitializationCompleted\`.

## Build and test

\`\`\`bash
dotnet build
dotnet test
\`\`\`

52 tests cover the command builder, both output parsers, the analysis rules, and the \`provider-config.yaml\` round-trip. The integration tests run against the real engine when the binary is available; otherwise, they return without running the engine checks. To run them, set the \`SUBFINDER_EXE\` environment variable to your binary:

\`\`\`bash
SUBFINDER_EXE=/path/to/subfinder dotnet test
\`\`\`

## Publishing a standalone build

\`\`\`bash
dotnet publish src/SubfinderGUI/SubfinderGUI.csproj \\
  -c Release -r win-x64 --self-contained true \\
  -p:PublishSingleFile=true \\
  -p:IncludeNativeLibrariesForSelfExtract=true \\
  -o publish
\`\`\`

This produces a self-contained single-file build that does not require a separate .NET runtime installation. Remove \`--self-contained true\` to create a framework-dependent build that requires the .NET 9 Runtime.

## Data files

The app stores writable data in the current user's application data directory (for example, \`%APPDATA%\\SubfinderGUI\\\` on Windows):

| File | Purpose |
|---|---|
| \`settings.json\` | engine paths, theme, language, last targets |
| \`history.db\` | SQLite database of runs and results |

Temporary target lists and tool output go to the system temporary directory (for example, \`%TEMP%\\SubfinderGUI\\\` on Windows). Your \`provider-config.yaml\` is read from and written to the path you configure (by default, \`%APPDATA%\\subfinder\\provider-config.yaml\` on Windows). The app does not keep a separate copy.

## Notes and limitations

- **Key status is inferred, not validated.** \`subfinder\` v2.17.0 has no \`-ck\` flag despite what its README says, so the app derives status from the catalog's \`keyRequirement\` field and whether a key is present. An invalid key is only detected when a scan runs.
- **Windows is the tested platform.** The project has CI builds for Linux and macOS, but the UI has not been fully verified on those platforms.
- **The engine is not bundled.** The app and engine versions may differ; the sidebar shows the version detected from the configured binary.
- **Pipeline requires httpx / nuclei.** Neither tool is downloaded by the app. If a path is not configured, the app shows a warning instead of failing silently.

## License

[MIT](LICENSE)
