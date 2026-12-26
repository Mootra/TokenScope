# 贡献指南

简体中文 · [English](CONTRIBUTING.en.md)

欢迎提交新的日志格式、统计差异和界面问题。报告问题时请写明 TokenScope 版本、Windows 版本、客户端及运行环境，并说明复现步骤、预期结果和实际结果。涉及用量差异时，请注明时间范围、是否包含上下文估算和缺价情况。

请使用能复现问题的最小模拟数据。原始会话、数据库和配置文件可能包含项目名、账户信息或对话正文，请勿直接上传。

## 开发环境

Windows x64、.NET 10 SDK、Python 3.10 及以上版本、WebView2 运行时和 PowerShell。构建会从 NuGet 还原依赖。安装 Node.js 后，构建脚本还会检查合并后的 JavaScript 语法。

## 项目结构

| 目录或文件 | 内容 |
| --- | --- |
| `windows/Discovery.cs`、`Readers.cs`、`Indexer.cs` | 渠道发现、日志解析、增量索引 |
| `windows/Storage.cs`、`Queries.cs` | SQLite 存储、请求去重和用量统计 |
| `windows/Desktop.cs`、`Frame.cs`、`WindowHost.cs`、`QuickPanel.cs` | 桌面窗口、托盘与 WebView2 宿主 |
| `windows/web/`、`windows/*.js`、`windows/*.css` | 页面模板、组件、交互和样式 |
| `windows/Service.cs`、`Protocol.cs`、`cli/` | 后台服务、命名管道、命令行和 MCP |

## 本地构建

在仓库根目录运行以下命令。`$work` 指向本次构建的独立目录。

```powershell
$work = Join-Path $env:TEMP ("TokenScope-" + [guid]::NewGuid().ToString('N'))
.\windows\build.ps1 -Work $work
```

桌面程序和命令行工具位于 `$work\dist`。常规构建使用当前账户的真实索引。开发时需要模拟数据可使用下面的隔离测试。

## 测试

```powershell
.\windows\verify-windows.ps1 -Work $work
```

测试副本使用独立的用户目录、数据库、WebView2 配置和命名管道，关闭 WSL 采集。它生成 10 个模拟渠道，分别检查命令行、MCP、窗口启动与恢复、语言切换、滚动时间范围、分组统计、会话筛选和导出。界面截图保存在 `$work\isolation\build-output\dist`。没有图形桌面的环境可加 `-Headless`，只运行数据与接口测试。

## 界面语言

网页界面通过 `T()` 读取 `windows/web/i18n.js` 的文案，托盘和桌面提示通过 `Locale.Text()` 选择语言。项目名、模型标识和会话内容保留原文。修改界面时请检查两种语言下的窄窗口布局。

## 合并请求

请说明变更对使用者的影响、实现方式、验证结果和未覆盖的情况。解析器变更应附合成样例并核对去重、时间和计数。界面变更请附模拟数据截图。依赖调整时请同时核对[第三方许可](THIRD_PARTY.md)。

## 版本发布

[发布流程](docs/releasing.md)包含文案规范、版本检查、Windows 压缩包和发布后的核对步骤。
