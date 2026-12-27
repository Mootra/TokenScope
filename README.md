# TokenScope

简体中文 · [English](README.en.md)

TokenScope 是一款 Windows 桌面工具，把 Windows 和 WSL 中分散的 AI 编程会话汇总到本地。你可以按项目、模型或渠道查看 Token 用量，找到用量变化最大的一天，再回到当时的会话逐条核对。

它直接读取已有的会话记录，无需 API 密钥，也无需更改客户端的代理或模型配置。

[Windows x64 下载](https://github.com/Mootra/TokenScope/releases/latest) · [数据来源与统计口径](docs/usage.md) · [命令行与 MCP](docs/integrations.md) · [贡献指南](CONTRIBUTING.md)

![TokenScope 用量概览，近七天的趋势、模型分布和渠道排行，使用模拟数据](docs/overview.png)

## 安装与升级

1. 准备 [.NET 10 桌面运行时（x64）](https://dotnet.microsoft.com/zh-cn/download/dotnet/10.0) 和 [WebView2 运行时](https://developer.microsoft.com/microsoft-edge/webview2/)。已安装的组件可跳过。
2. 从 [Releases](https://github.com/Mootra/TokenScope/releases/latest) 下载文件名以 `win-x64.zip` 结尾的压缩包，完整解压。
3. 双击 `TokenScope.Desktop.exe`。首次启动会自动索引已有会话，进度和未能读取的记录显示在“数据健康”中。

直接运行即可使用。需要开始菜单快捷方式和登录自启动时，在解压目录打开 PowerShell，运行 `.\install.ps1`。安装后程序会静默启动，从开始菜单或托盘打开主窗口。关闭窗口后，后台采集继续运行。

升级前请从托盘菜单退出 TokenScope。直接运行的用户可在新目录解压新版，安装版用户在新版目录重新运行安装脚本即可。索引和偏好保存在独立的[本地数据目录](docs/usage.md#本地数据)。

## 用量分析

点击主要指标可切换趋势图。选择“折线”查看变化，或选“柱状”比较各时段的用量。点图上的峰值或任一有请求的时段，可直接查看对应会话。“Token 构成”中的普通输入、缓存读取、缓存写入和输出也能分别查看趋势和分布。

“今天”从本地零点开始。“近 24 小时”从当前时刻往前推一天，适合查看跨午夜的工作。概览按小时显示趋势，打开会话明细或导出时会沿用图表上的起止时间。

标题栏的 **EN / 中文** 可以切换界面语言。也可以在“设置 → 常规 → 界面语言”中选择。下次打开时沿用上次的选择。

例如，你想知道某个模型这周的用量主要来自哪个渠道。在“用量分析”中选择“近 7 天”和“按模型”，展开模型名称即可看到各渠道的用量。点行尾的“会话”，请求明细会保留原来的日期和筛选条件。

反过来，按渠道展开也能看到各个模型。窗口较窄时，可切换“汇总”和“输入输出”两组列。下图中同一段会话先后使用了两个模型，共有 19 次请求。两个模型各有 1 个会话，渠道合计仍是 1 个。

![模拟渠道中的一段会话，两个模型分别有 13 次和 6 次请求](docs/channels.png)

## 数据来源

| 环境 | 支持的客户端 |
| --- | --- |
| Windows 与运行中的 WSL 发行版 | Codex、Claude Code、Antigravity、Antigravity CLI、DSH、Qoder、WorkBuddy |
| Windows | Cursor、Gezhi |

“渠道”按客户端、配置目录和运行环境区分。日志只记录了客户端时，无法据此确定上游服务商。费用按本地价格表估算，缺少单价的请求仍计入 Token 总量。截图中的会话和价格均为模拟数据。

## 隐私与本地接口

会话索引保存在当前 Windows 用户目录。对话正文默认关闭，开启后仅在查看时读取。索引和导出文件可能包含项目名等敏感信息。

本地 CLI 和 MCP 默认允许同一 Windows 账户下的程序查询统计和会话元数据。同步与窗口控制需单独开启。你可以在“设置 → 本地 AI”中关闭接口。[接口权限与配置示例](docs/integrations.md)

## 许可证

TokenScope 的原创代码和文档采用 [MIT 许可证](LICENSE)。Elastic UI 等组件保留各自的[第三方许可](THIRD_PARTY.md)。
