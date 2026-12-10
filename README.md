# SubfinderGUI

**English** · [简体中文](README.zh-CN.md)

A desktop UI for [subfinder](https://github.com/projectdiscovery/subfinder) — run passive subdomain enumeration, read the output as structured data instead of a wall of text, and push the results straight into httpx or nuclei.

![.NET](https://img.shields.io/badge/.NET-9.0-512BD4)
![Avalonia](https://img.shields.io/badge/Avalonia-11.3-8B44AC)
![Platform](https://img.shields.io/badge/platform-Windows%2010%2F11-0078D4)
![License](https://img.shields.io/badge/license-MIT-blue)

![Scan page](docs/screenshots/scan-en.png)

## What this is

SubfinderGUI is a **shell, not a reimplementation**. Every lookup is performed by the `subfinder` binary you point it at — the app never talks to a passive source itself. What it adds is everything the CLI leaves to you:

- results as a live table with source, IP and discovery-time columns
- structured analysis by source, prefix and depth
- run history in SQLite, with a diff against the previous run
- API key management for all 54 sources, driven by the engine's own catalog

## Features

**Scan** — one target per line, or import a file. Three presets (`Fast`, `Deep`, `Free only`), source mode (`All` / `Include` / `Exclude`), rate limit, threads, per-request timeout, max runtime, max results, recursion, proxy, custom resolvers, active-only, IP resolution, and match/filter regex. Results stream in as the engine prints them; the table stays responsive well past ten thousand rows. Search, copy, and export to `txt` / `csv` / `jsonl`.

**Analysis** — totals for subdomains, sources, resolved IPs and alive hosts, plus three distributions: source contribution, prefix clusters, and subdomain depth. One-click rules for sensitive prefixes (`dev`, `staging`, `admin`, …), deep subdomains, resolved hosts and alive hosts, combined with a free-text query.

**Pipeline** — feed the current result set into **httpx** (status code, title, technology, web server) or **nuclei** (template, severity). Hits are written back onto the matching rows, so a host's status and findings accumulate in one place.

**History** — every finished run is persisted. Preview a past run, see what appeared and disappeared since the run before it, restore it into the workspace, or re-run it with the original options.

**Sources** — reads the live catalog from `subfinder -ls -oJ`, merges it with your `provider-config.yaml`, and shows per-source key status (configured / not configured / keyless). Edit keys in place and save back to the YAML.

**Appearance** — dark, light or system theme; Chinese and English UI.

## Requirements

| | |
|:--|:--|
| **OS** | Windows 10 / 11. The code is cross-platform, but only Windows is tested. |
| **Runtime** | [.NET 9 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/9.0) — or use the self-contained build |
| **Engine** | [subfinder](https://github.com/projectdiscovery/subfinder/releases) v2.x — developed and tested against **v2.17.0** |
| **Optional** | [httpx](https://github.com/projectdiscovery/httpx) and [nuclei](https://github.com/projectdiscovery/nuclei) for the pipeline page |

SubfinderGUI does **not** download or bundle the engine — you install it yourself. There is no fixed directory: the app only needs a path to the binary.

1. Download the Windows archive from the [subfinder releases page](https://github.com/projectdiscovery/subfinder/releases) (for example `subfinder_2.17.0_windows_amd64.zip`).
2. Extract `subfinder.exe` anywhere. A folder on your `PATH` is the most convenient; `%USERPROFILE%\go\bin`, `%USERPROFILE%\bin` and `C:\ProgramData\chocolatey\bin` are also recognised.
3. Launch SubfinderGUI. On **first run only** — when `settings.json` does not exist yet — it searches those locations and fills the path in automatically.
4. If the path is still empty or wrong, open **Settings → Engine paths** and browse to `subfinder.exe`. The **Verify** button re-probes without restarting.

The chip at the bottom of the sidebar turns green with the detected version once the engine responds; if it stays grey, the path is wrong. The same applies to `httpx.exe` and `nuclei.exe`, which are optional and only used by the pipeline page.

## Quick start

```bash
git clone https://github.com/wangkkk/SubfinderGUI.git
cd SubfinderGUI
dotnet build
dotnet run --project src/SubfinderGUI
```

On first launch, confirm the engine path picked up in **Settings**. Then paste a domain into **Targets**, pick a preset, and hit **Start scan**.

> Use this only against targets you are authorised to test. Passive enumeration still touches third-party data sources on your behalf.

## Screenshots

| Analysis | Pipeline |
|---|---|
| ![Analysis](docs/screenshots/analysis-en.png) | ![Pipeline](docs/screenshots/pipeline-en.png) |

| History | Sources |
|---|---|
| ![History](docs/screenshots/history-en.png) | ![Sources](docs/screenshots/providers-en.png) |

![Settings](docs/screenshots/settings-en.png)

## How it works

The app is a thin, careful wrapper around a child process.

- `SubfinderCommandBuilder` maps `ScanOptions` to arguments and is pure — no I/O, so it is fully unit-tested. It always adds `-json -cs -silent -nc -duc`, and switches from repeated `-d` to a temporary `-dL` list file past 30 targets.
- `ProcessRunner` starts the engine with `ProcessStartInfo.ArgumentList` (no shell, so no quoting or injection bugs), UTF-8 stdio, and kills the whole process tree on cancel.
- Output is parsed line by line from an `IAsyncEnumerable` and appended to `ResultStore`, which is the single source of truth for every page. The view flushes to the UI on a 120 ms timer, which is what keeps the table alive during a 12k-row run.
- `HistoryStore` writes runs and results into SQLite in one transaction per session.

Nothing is scraped, cached or faked: if the engine prints nothing, the table stays empty.

## Project layout

```
src/SubfinderGUI/
├─ Models/      ScanOptions, SubdomainResult, ScanSession, ProviderEntry, PipelineHit, AppSettings
├─ Services/    process runner, command builder, parsers, stores, analysis, export, localization
├─ ViewModels/  one per page, plus MainWindowViewModel for navigation
├─ Views/       MainWindow + Pages/ (Scan, Analysis, Pipeline, History, Providers, Settings)
├─ Styles/      theme dictionaries, control styles, icon geometries
├─ Localization/ Strings.zh-CN.axaml, Strings.en.axaml
└─ Assets/      app.ico
tests/SubfinderGUI.Tests/   unit tests + engine integration tests
```

MVVM via `CommunityToolkit.Mvvm`, DI via `Microsoft.Extensions.DependencyInjection`, composition root in `App.OnFrameworkInitializationCompleted`.

## Build and test

```bash
dotnet build
dotnet test
```

52 tests cover the command builder, both output parsers, the analysis rules, and the `provider-config.yaml` round-trip. The integration tests exercise the real engine; they **skip automatically** when the binary is missing. To run them, point the `SUBFINDER_EXE` environment variable at your binary:

```bash
SUBFINDER_EXE=/path/to/subfinder.exe dotnet test
```

## Publishing a standalone build

```bash
dotnet publish src/SubfinderGUI/SubfinderGUI.csproj \
  -c Release -r win-x64 --self-contained true \
  -p:PublishSingleFile=true \
  -p:IncludeNativeLibrariesForSelfExtract=true \
  -o publish
```

Produces a single `publish/SubfinderGUI.exe` (~96 MB) with no runtime dependency. Drop `--self-contained true` for a ~79 MB build that needs the .NET 9 Desktop Runtime installed.

## Data files

Everything writable lives under `%APPDATA%\SubfinderGUI\`:

| File | Purpose |
|---|---|
| `settings.json` | engine paths, theme, language, last targets |
| `history.db` | SQLite database of runs and results |

Temporary target lists and tool output go to `%TEMP%\SubfinderGUI\`. Your `provider-config.yaml` is read from and written to the path you configure (default `%APPDATA%\subfinder\provider-config.yaml`) — the app does not keep a copy.

## Notes and limitations

- **Key status is inferred, not validated.** `subfinder` v2.17.0 has no `-ck` flag despite what its README says, so the app derives status from the catalog's `keyRequirement` field plus whether you filled in a key. A wrong key is only discovered when a scan runs.
- **Windows-only in practice.** No platform-specific API is used beyond the taskbar flash, but the UI has not been verified on macOS or Linux.
- **The engine is not bundled.** Version drift between the app and the binary is possible; the sidebar shows the version that was actually probed.
- **Pipeline requires httpx / nuclei.** Neither is downloaded. Unconfigured paths surface as a warning chip rather than a silent failure.

## License

[MIT](LICENSE)
