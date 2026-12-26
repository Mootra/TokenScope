# CLI and MCP

[简体中文](integrations.md) · English

The CLI and local MCP server share the desktop app’s index. If the app is closed, the first query starts it in the system tray.

## Command line

The examples use an installed copy. For a portable copy, open PowerShell in the extracted folder and set `$ts` to `'.\tokenscope.exe'`.

```powershell
$ts = "$env:LOCALAPPDATA\Programs\TokenScope\tokenscope.exe"

& $ts sources --json
& $ts usage --hours 24 --json
& $ts usage --days 7 --channel Codex --json
& $ts cache --from 09:00 --to 12:00 --json
& $ts compare --days 30 --json
& $ts sessions search --limit 10 --json
& $ts doctor --json
```

`usage`, `cache` and `compare` accept `--hours 24`. Supply a whole number from 1 to 24 for a rolling window ending at query time. Omit `--today`, `--days`, `--from` and `--to` when using this option. To repeat a query with the same bounds, pass the returned `start` and `end` timestamps in milliseconds to `--from` and `--to`.

`--channel` accepts a channel ID, profile or client name. Use the ID from `sources` to distinguish Windows from WSL. Use `--model` and `--project` to filter by name. The start is inclusive and the end is exclusive. Times without a date refer to today in local time.

```powershell
$report = (& $ts usage --days 7 --json | ConvertFrom-Json).data
$report.channelModels |
    Sort-Object tokens -Descending |
    Select-Object -First 10 app, profile, env, model, requests, tokens, usd
```

`channels`, `models` and `projects` are independent totals. `channelModels` groups by both channel and model. Context estimates are excluded by default. Add `--estimated` to include them.

## MCP configuration

Copy the configuration from **Settings → Local AI**. The installer also writes `TokenScope.mcp.json` in the program directory. This example uses standard input and output. Replace the executable path with your own.

```json
{
  "mcpServers": {
    "tokenscope": {
      "command": "C:\\Tools\\TokenScope\\tokenscope.exe",
      "args": ["mcp"]
    }
  }
}
```

`get_usage`, `analyze_cache` and `compare_models` accept `{"hours":24}` for the same rolling window as `--hours 24`.

| Tool | Result or action |
| --- | --- |
| `get_usage` | Usage by date, channel, model and project. Defaults to today. |
| `analyze_cache` | Input, cache reads, writes and hit rates by model and source. |
| `compare_models` | Usage and estimated costs for models used in the same period. |
| `list_sources` | Channels and sync status. |
| `search_sessions` | Session metadata filtered by last activity time. |
| `get_session` | Indexed session totals, related sessions and paginated requests. |
| `diagnose` | Index status, missing rates, duplicates and parsing issues. |
| `sync_now` | Starts an incremental sync. Requires control permission. |
| `open_view` | Opens a page, optionally with a session ID. Requires control permission. |

## Permissions

The interface uses a named pipe restricted to the current Windows account. Programs under that account share access. **Settings → Local AI** lets you disable the interface or enable sync and window controls separately from query access.

The interface omits message bodies, session titles and source paths. Project names, channels, environment names and session IDs may still identify you. Check how an MCP client handles tool results before connecting it to a remote model.
