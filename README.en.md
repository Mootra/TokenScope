# TokenScope

[简体中文](README.md) · English

TokenScope is a Windows desktop app for tracking token usage across AI coding sessions on Windows and WSL. See how usage changes over time, break it down by project, model or channel, and open the sessions behind any total.

TokenScope reads local logs. It works without API keys or changes to your clients’ proxy and model settings.

[Windows x64 download](https://github.com/Mootra/TokenScope/releases/latest) · [Data sources and metrics](docs/usage.en.md) · [CLI and MCP](docs/integrations.en.md) · [Contributing](CONTRIBUTING.en.md)

![TokenScope overview with seven days of sample data, a model breakdown and channel rankings](docs/overview-en.png)

## Installation and updates

1. Install the [.NET 10 Desktop Runtime for x64](https://dotnet.microsoft.com/en-us/download/dotnet/10.0) and [WebView2 Runtime](https://developer.microsoft.com/microsoft-edge/webview2/) if needed.
2. Download the archive ending in `win-x64.zip` from [Releases](https://github.com/Mootra/TokenScope/releases/latest) and extract it to a new folder.
3. Open `TokenScope.Desktop.exe`. Select **EN** in the title bar for English. The initial scan starts automatically. **Data health** shows progress and read errors.

To add a Start menu shortcut and launch quietly at sign-in, run `.\install.ps1` in PowerShell from the extracted folder. The installed app starts in the system tray. Open it from the tray or the Start menu. Closing the window leaves background collection running.

Before updating, quit TokenScope from the tray menu. Extract the new version into a fresh folder and run the executable or repeat the installation step. Your index and preferences live in a separate [data directory](docs/usage.en.md#local-data).

## Usage analysis

Select a metric to change the chart. Choose **Line** for trends or **Bars** to compare intervals. Select the peak or any interval with requests to see its sessions. Under **Token composition**, choose uncached input, cache reads, cache writes or output to update the trend and breakdown together.

**Today** starts at local midnight. **Last 24 hours** follows the clock across midnight, with one point per hour. Session details and exports use the time range shown in the chart.

To find out where a model’s usage came from this week, open **Analysis**, choose **7 days** and **By model**, then expand the model. Select **Sessions** on a row to inspect the matching requests.

The reverse view shows which models each channel used. Narrow windows let you switch between **Totals** and **Input / output**. In the example below, a single session switched models after 13 requests. The next 6 requests count toward the second model. Each model has one session, and the channel still has one session.

![One sample session across two models with 13 and 6 requests](docs/channels-en.png)

## Data sources

| Environment | Clients |
| --- | --- |
| Windows and running WSL distributions | Codex, Claude Code, Antigravity, Antigravity CLI, DSH, Qoder, WorkBuddy |
| Windows only | Cursor, Gezhi |

A channel identifies a client, profile and environment. Some logs identify only the client, so they cannot tell you which upstream provider served a request. Cost estimates use local rates. Requests with missing rates still count toward token totals. All screenshots use synthetic sessions and rates.

## Privacy and local access

The index stays in your Windows user profile. Message previews are off by default. When enabled, TokenScope reads the log on demand. Indexes and exports can include sensitive information such as project names.

By default, programs running under the same Windows account can query statistics and session metadata via the local CLI and MCP server. Sync and window controls require separate permission. You can change these options under **Settings → Local AI**. [Permissions and examples](docs/integrations.en.md)

## License

Original code and documentation are available under the [MIT License](LICENSE). Elastic UI and other dependencies retain their [respective licenses](THIRD_PARTY.md).
