# Data sources and metrics

[简体中文](usage.md) · English

## Session sources

TokenScope looks in the current Windows user profile and accessible home directories under `/home` in running WSL distributions. Separate profiles, such as `.codex-work` and `.codex-personal`, appear as distinct channels. **Settings → Channels** shows their locations and collection switches.

| Client | Local records | Coverage |
| --- | --- | --- |
| Codex | `.codex/sessions` and `.codex/archived_sessions` | Plain and Zstandard-compressed JSONL. Session ID, time and usage help identify duplicate records. |
| Claude Code | `.claude/projects` | Main sessions and subagents. Chunks from the same message are grouped by message ID. |
| Antigravity and Antigravity CLI | Their respective `brain` folders under `.gemini` | Completed model steps in `transcript_full.jsonl`. |
| DSH | `.dsh/sessions` | Version 4 records. Inherited history is skipped and separate retries are retained. |
| Qoder | `.qoder/projects` | Explicit token counts take precedence. Estimates based on context occupancy are excluded by default. |
| WorkBuddy | `.workbuddy/projects` | Message usage and identifiers. |
| Cursor | `state.vscdb` in the Windows user profile | Replies with token counts. Session time is used if an individual timestamp is missing. |
| Gezhi | `usage.jsonl` in the app’s Windows configuration | Successful records with consistent counts, grouped by profile. |

Windows file changes trigger incremental updates. TokenScope checks for sources every 90 seconds. It keeps the last index when a WSL distribution stops and leaves that distribution offline. Changes to client log formats may cause gaps in the index.

## Metrics

| Metric | Calculation |
| --- | --- |
| Total tokens | Uncached input, cache reads, cache writes and output. Reasoning tokens already included in output count once. |
| Requests | Usage records after deduplication. A single prompt may trigger several requests. |
| Sessions | Distinct session IDs per group. One session can use multiple models. Sessions with no usage can still appear in the library. |
| Cache hit rate | Cache reads divided by the sum of uncached input, cache reads and cache writes. The breakdown chart uses cache read counts so the slices add up. |
| Estimated cost | Token counts multiplied by local rates. A dash means no rate is available. An asterisk indicates partial coverage. |

## Time ranges

**Today** starts at local midnight. **7 days** includes today. **Last 24 hours** counts elapsed time. At 09:30 on Tuesday, the window includes requests from 09:30 on Monday up to, but excluding, 09:30 on Tuesday.

The trend chart divides this window into 24 one-hour intervals. The dashed line shows the preceding 24 hours. The visible page refreshes about once a minute. Recent activity appears after collection catches up.

Session details and exports use the time bounds and filters on the chart when you open them. **Full session** includes the other times and models in that session.

## Pricing

Local rates live in `%LOCALAPPDATA%\TokenScope\prices.json`. The example below uses a fictional model and rates in USD per million tokens. After changing the file, restart TokenScope and choose **Full scan** in **Data health**.

```json
[
  {
    "modelId": "example-model",
    "inputCostPerMillion": 2,
    "outputCostPerMillion": 8,
    "cacheReadCostPerMillion": 0.2,
    "cacheCreationCostPerMillion": 2
  }
]
```

If you use CC Switch, the optional `.\install.ps1 -UseLocalCatalog` imports rate fields and archive filenames from local JSON when the corresponding files are missing. These names help identify mirrored archives. The script leaves CC Switch settings and its database untouched. Estimates exclude discounts, subscriptions and actual billing adjustments.

## Local data

- `%LOCALAPPDATA%\TokenScope\usage.db` is an unencrypted SQLite index containing source paths, session IDs, project names, models, timestamps, usage, favorites and preferences.
- Message previews are off by default. When enabled, the desktop app reads up to 60 recent messages on demand. Message bodies stay out of the index and local AI tools. Some sources provide usage and metadata only.
- JSON exports reflect the current filters. Review project names, channel names and model IDs before sharing them.

## Removal

Turn off sign-in startup under **Settings → General**, then quit from the tray. For an installed copy, remove `%LOCALAPPDATA%\Programs\TokenScope` and the Start menu shortcut. For a portable copy, remove the extracted folder. The data directory is separate. Keep it if you need your index and preferences.
