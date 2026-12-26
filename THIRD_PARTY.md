# 第三方组件

[MIT 许可证](LICENSE)适用于 TokenScope 的原创代码和文档。以下组件遵循各自的许可证。

| 组件 | 版本 | 用途与许可 |
| --- | --- | --- |
| [Elastic UI](https://github.com/elastic/eui) 与 Borealis | 124.1.0 / 8.5.0 | 静态控件、图标和样式，采用 [Elastic License 2.0](https://www.elastic.co/licensing/elastic-license)。原始声明保留在界面文件中。 |
| [Microsoft.Web.WebView2](https://www.nuget.org/packages/Microsoft.Web.WebView2/1.0.4443.33) | 1.0.4443.33 | WebView2 SDK 的 WinForms 绑定和加载器。[许可](licenses/WebView2-LICENSE.txt)及[声明](licenses/WebView2-NOTICE.txt)。 |
| [Microsoft.Data.Sqlite](https://www.nuget.org/packages/Microsoft.Data.Sqlite/10.0.16) 与 Core | 10.0.16 | SQLite 数据访问。[MIT](licenses/Microsoft.Data.Sqlite.txt)。 |
| [SQLitePCLRaw](https://github.com/ericsink/SQLitePCL.raw) | 2.1.14 | Core、bundle_e_sqlite3、provider.e_sqlite3 与 lib.e_sqlite3。[Apache-2.0](licenses/SQLitePCLRaw.txt)。Copyright 2014–2024 SourceGear, LLC。 |
| [SQLite](https://www.sqlite.org/copyright.html) | 随 SQLitePCLRaw 分发 | 数据库引擎，公有领域。 |
| [ZstdSharp.Port](https://github.com/oleg-st/ZstdSharp) | 0.9.1 | 压缩会话解析。[MIT](licenses/ZstdSharp.txt)，底层算法来自 [Zstandard](licenses/zstd.txt)。 |

Elastic UI 的源文件位于 `windows/web/elastic/`。TokenScope 调整了控件配色、文案和事件绑定。源码中的 `windows/web/elastic/NOTICE.txt` 与 Windows 版中的 `licenses/Elastic-UI.txt` 包含相同的许可和版权声明。

Windows 版依赖单独安装的 .NET 桌面运行时和 WebView2 运行时。压缩包不包含这两个运行时。
