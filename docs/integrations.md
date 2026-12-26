# 命令行与 MCP

简体中文 · [English](integrations.en.md)

TokenScope 提供命令行工具和本地 MCP 服务。两者共用桌面端的索引。程序未运行时，首次查询会在后台启动托盘程序。

## 命令行

以下示例适用于安装版。直接运行压缩包的用户可在解压目录将 `$ts` 设为 `'.\tokenscope.exe'`。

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

`usage`、`cache` 和 `compare` 支持 `--hours 24`。小时数为 1 到 24 的整数，从查询时刻向前计算。该参数不能与 `--today`、`--days`、`--from` 或 `--to` 同时使用。要复查同一时段，可将响应中的 `start` 和 `end` 毫秒时间戳分别传给 `--from` 和 `--to`。

`--channel` 可使用完整渠道 ID、配置名或客户端名。要区分同一客户端在 Windows 和 WSL 的记录，请使用 `sources` 返回的 ID。`--model` 和 `--project` 分别按模型名和项目名筛选。区间包含起点，不包含终点。省略日期的时间表示本地当天。

```powershell
$report = (& $ts usage --days 7 --json | ConvertFrom-Json).data
$report.channelModels |
    Sort-Object tokens -Descending |
    Select-Object -First 10 app, profile, env, model, requests, tokens, usd
```

`channels`、`models` 和 `projects` 是独立汇总。`channelModels` 包含渠道与模型的交叉明细。默认不计上下文估算，可用 `--estimated` 纳入。

## MCP 配置

在“设置 → 本地 AI”中复制配置。安装脚本也会在程序目录生成 `TokenScope.mcp.json`。下例采用标准输入输出传输，请将路径替换为实际的 `tokenscope.exe` 路径。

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

`get_usage`、`analyze_cache` 和 `compare_models` 都接受 `{"hours":24}`，与命令行的 `--hours 24` 含义相同。

| 工具 | 返回内容或操作 |
| --- | --- |
| `get_usage` | 按日期、渠道、模型、项目汇总用量，默认今天。 |
| `analyze_cache` | 按模型和来源统计输入、缓存读写与命中率。 |
| `compare_models` | 对比同一时段已有请求的用量与费用。 |
| `list_sources` | 渠道及同步状态。 |
| `search_sessions` | 会话元数据，时间筛选按会话最后活动时间。 |
| `get_session` | 指定会话的完整索引周期用量、关联会话与分页请求。 |
| `diagnose` | 索引状态、缺价、重复记录和解析问题。 |
| `sync_now` | 触发增量同步，需开启控制权限。 |
| `open_view` | 打开指定页面，可指定会话 ID，需开启控制权限。 |

## 权限范围

接口使用当前 Windows 账户的本地命名管道。同一账户下的其他程序也能发起查询，TokenScope 不逐个区分调用方。在“设置 → 本地 AI”中可以关闭接口，或单独允许同步与窗口控制。

接口不提供对话正文、会话标题和源文件路径。项目、渠道、环境和会话标识仍可能包含个人信息。连接会向外部模型发送工具结果的客户端前，请确认它的数据处理方式。
