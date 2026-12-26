# 数据来源与统计口径

简体中文 · [English](usage.en.md)

## 会话来源

TokenScope 自动发现当前 Windows 用户目录和运行中 WSL 发行版 `/home` 下可访问的用户目录。带配置后缀的目录会分别列出，例如 `.codex-work` 和 `.codex-personal`。“设置 → 渠道管理”中可以查看路径、暂停或恢复采集。

| 客户端 | 本地记录 | 统计范围 |
| --- | --- | --- |
| Codex | `.codex/sessions`、`.codex/archived_sessions` | 普通和 Zstandard 压缩的 JSONL，按会话、时间和用量识别重复记录。 |
| Claude Code | `.claude/projects` | 主会话与子会话。同一消息的分块记录按消息 ID 合并。 |
| Antigravity、Antigravity CLI | `.gemini` 下各自的 `brain` 目录 | `transcript_full.jsonl` 中已完成的模型步骤。 |
| DSH | `.dsh/sessions` | v4 会话记录，跳过继承的历史片段，保留独立重试。 |
| Qoder | `.qoder/projects` | 优先使用明确的用量记录。仅有上下文占比时，估算值单列，默认不计入汇总。 |
| WorkBuddy | `.workbuddy/projects` | 消息中的用量和消息标识。 |
| Cursor | Windows 用户配置中的 `state.vscdb` | 仅统计包含 Token 数的回复。缺少逐条时间时采用会话时间。 |
| Gezhi | Windows 应用配置目录中的 `usage.jsonl` 文件 | 成功且计数一致的记录，按配置归组。 |

WSL 关闭时，TokenScope 保留上一次索引，不会为了采集而启动发行版。Windows 文件变化会触发增量更新，程序每 90 秒复查来源。部分客户端升级后可能改变日志格式，未识别的用量可能缺失。

## 指标

| 指标 | 计算方式 |
| --- | --- |
| Token 总量 | 普通输入、缓存读取、缓存写入和输出之和。已包含在输出中的推理量只计算一次。 |
| 请求数 | 去重后的用量记录数。一次用户提问可能产生多次请求。 |
| 会话数 | 每组内按会话 ID 去重。不同模型可以出现在同一会话中。无用量的会话仍可在会话库出现。 |
| 缓存命中率 | 缓存读取量除以普通输入、缓存读取和缓存写入的总量。分布图使用可相加的缓存读取量。 |
| 预估费用 | 各类 Token 数乘以相应单价后求和。横线表示缺少价格，星号表示只计算了部分请求。 |

## 时间范围

“今天”从本地零点开始，“近 7 天”包含今天。“近 24 小时”按经过的时间计算。例如，周二 09:30 查看时，统计从周一 09:30 到周二 09:30 的请求。起点计入，终点不计入。

近 24 小时的趋势图从起点开始，每小时一格。对比线对应再往前的 24 小时。页面显示时约每分钟更新一次，日志出现的时间仍取决于采集进度。

打开会话明细或导出时，起止时间和筛选条件沿用当时的图表。选择“完整会话”后可查看其他时段和模型的记录。

## 价格表

价格表保存在 `%LOCALAPPDATA%\TokenScope\prices.json`。下例使用虚构的模型名和单价，单位是美元／百万 Token。修改后请退出并重启 TokenScope，再在“数据健康”中选择“完整重扫”。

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

若已有 CC Switch，可选择在安装时运行 `.\install.ps1 -UseLocalCatalog`。脚本只在相应文件不存在时，从本地 JSON 导入单价字段和历史归档文件名，辅助区分镜像。它不会修改 CC Switch 的配置或读取其数据库。估算结果不包含服务商折扣、套餐和实际扣款信息。

## 本地数据

- `%LOCALAPPDATA%\TokenScope\usage.db` 是未加密的 SQLite 索引，包含来源路径、会话标识、项目名、模型、时间、用量、收藏和偏好。
- 对话正文默认关闭。开启后，桌面端按需读取可识别的最近 60 条文本，不把正文写入索引或传给本地 AI 接口。部分来源仅支持用量和元数据。
- 导出的 JSON 包含筛选范围内的统计结果。公开分享前请检查项目名、渠道名和模型标识。

## 卸载

在“设置 → 常规”中关闭登录自启动，从托盘菜单退出。安装版的程序目录为 `%LOCALAPPDATA%\Programs\TokenScope`，快捷方式位于当前用户的开始菜单。直接运行的版本只需移除解压目录。数据目录独立保留，确认不再需要历史索引和偏好后再删除。
