# Contributing

[简体中文](CONTRIBUTING.md) · English

Reports about new log formats, discrepancies in usage totals and interface issues are welcome. Include the TokenScope and Windows versions, client, environment, reproduction steps, expected result and actual result. For a difference in totals, include the time range, whether estimates were included and any missing rates.

Please provide the smallest synthetic example that reproduces the issue. Raw sessions, databases and configuration files can contain account details, project names or private messages.

## Development environment

Windows x64, .NET 10 SDK, Python 3.10 or later, WebView2 Runtime and PowerShell. The build restores packages from NuGet. If Node.js is available, it also checks the bundled JavaScript syntax.

## Source layout

| Files under `windows/` | Purpose |
| --- | --- |
| `Discovery.cs`, `Readers.cs`, `Indexer.cs` | Source discovery, log parsers and incremental indexing |
| `Storage.cs`, `Queries.cs` | SQLite storage, request deduplication and statistics |
| `Desktop.cs`, `Frame.cs`, `WindowHost.cs`, `QuickPanel.cs` | Windows, tray panel and WebView2 host |
| `web/`, `*.js`, `*.css` | Templates, components, interactions and styles |
| `Service.cs`, `Protocol.cs`, `cli/` | Background service, named pipe, CLI and MCP |

## Local build

From the repository root, create a separate output directory for each build.

```powershell
$work = Join-Path $env:TEMP ("TokenScope-" + [guid]::NewGuid().ToString('N'))
.\windows\build.ps1 -Work $work
```

The desktop app and CLI appear in `$work\dist`. A regular build uses your real index. Use the isolated tests below for synthetic data.

## Tests

```powershell
.\windows\verify-windows.ps1 -Work $work
```

The tests use a dedicated home directory, database, WebView2 profile and named pipe with WSL collection disabled. Ten synthetic channels exercise the CLI, MCP, window startup and recovery, language switching, rolling windows, grouping, session filters and exports. Screenshots appear in `$work\isolation\build-output\dist`. Add `-Headless` to run the data, CLI and MCP checks without a graphical desktop.

## Localization

Web UI strings use `T()` and `windows/web/i18n.js`. Tray and native messages use `Locale.Text()`. Preserve project names, model IDs and session content. Check narrow windows in both languages after UI changes.

## Pull requests

Describe the impact, approach, test results and limitations. Parser changes should include a synthetic example that verifies deduplication, timestamps and counts. For interface changes, include screenshots with synthetic data. Check [third-party licenses](THIRD_PARTY.md) when dependencies change.

## Releases

The [release guide](docs/releasing.en.md) covers documentation, version checks, packaging and verification of published downloads.
