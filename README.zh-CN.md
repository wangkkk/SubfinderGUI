# SubfinderGUI

[English](README.md) · **简体中文**

[subfinder](https://github.com/projectdiscovery/subfinder) 的桌面 GUI。用它执行被动子域名枚举，结果会整理成表格，也可以直接交给 httpx 或 nuclei 继续处理。

![.NET](https://img.shields.io/badge/.NET-9.0-512BD4)
![Avalonia](https://img.shields.io/badge/Avalonia-11.3-8B44AC)
![Platform](https://img.shields.io/badge/platform-Windows%2010%2F11-0078D4)
![License](https://img.shields.io/badge/license-MIT-blue)

![扫描页](docs/screenshots/scan-zh.png)

## 这是什么

SubfinderGUI 是 **subfinder 命令行工具的图形界面，不是另起炉灶重写一套引擎**。实际枚举工作仍由你配置的 \`subfinder\` 二进制完成，应用本身不直接查询被动数据源。它主要把命令行操作中不方便的部分做成了桌面界面：

- 实时结果表格，显示来源、IP、状态和发现时间
- 按数据源、前缀和子域名层级进行分析
- 使用 SQLite 保存扫描历史，并支持对比不同扫描结果
- 管理引擎支持的所有数据源及其 API Key

## 功能

**扫描** —— 目标可以一行一个输入，也可以从文件导入。内置三套预设（\`快速\` / \`深度\` / \`免密钥\`），支持数据源模式（\`全部\` / \`指定\` / \`排除\`），还可以设置限速、并发数、单请求超时、最长运行时间、结果上限、递归、代理、自定义 DNS、仅存活、IP 解析，以及 match / filter 正则。结果会随着引擎输出实时显示，支持搜索、复制和导出 \`txt\` / \`csv\` / \`jsonl\`。

**分析** —— 汇总子域名数量、数据源数量、已解析 IP 和存活主机，并提供来源贡献、前缀聚类、子域名层级三种分布。可以一键筛选敏感前缀（\`dev\`、\`staging\`、\`admin\` 等）、深层子域名、已解析主机和存活主机，也可以叠加文本搜索。

**联动** —— 将当前结果交给 **httpx**（状态码、标题、技术栈、Web 服务器）或 **nuclei**（模板、严重性等级）处理。工具返回的结果会写回对应行，方便在同一处查看主机状态和漏洞发现。

**历史** —— 扫描完成后自动保存。可以预览历史结果，查看与上一次扫描相比新增和消失的条目，将历史结果恢复到工作区，也可以按原来的参数重新执行。

**数据源** —— 通过 \`subfinder -ls -oJ\` 读取引擎当前支持的数据源目录，再与 \`provider-config.yaml\` 合并，显示各数据源的密钥状态（已配置 / 未配置 / 无需密钥）。可以直接在界面中编辑密钥并保存回 YAML 文件。

**外观** —— 支持深色、浅色和跟随系统三种主题，界面提供中文和英文。

## 环境要求

| | |
|:--|:--|
| **系统** | Windows 10 / 11（已测试）。CI 也会构建 Linux x64、macOS Intel 和 Apple Silicon 版本，但这些平台尚未完成实际运行验证。 |
| **运行时** | [.NET 9 运行时](https://dotnet.microsoft.com/download/dotnet/9.0)，也可以使用自包含发布版 |
| **引擎** | [subfinder](https://github.com/projectdiscovery/subfinder/releases) v2.x，开发和测试使用 **v2.17.0** |
| **可选工具** | [httpx](https://github.com/projectdiscovery/httpx) 和 [nuclei](https://github.com/projectdiscovery/nuclei)，用于联动功能 |

应用**不会自动下载或内置引擎**。需要在「设置 → 引擎路径」中配置你自己的可执行文件。

## 快速开始

\`\`\`bash
git clone https://github.com/wangkkk/SubfinderGUI.git
cd SubfinderGUI
dotnet build
dotnet run --project src/SubfinderGUI
\`\`\`

首次启动后，打开**设置**，配置 \`subfinder\` 可执行文件的路径。引擎正常响应后，侧边栏底部的状态指示会变绿，并显示检测到的版本号。

然后在**扫描**页输入域名，选择预设，点击**开始扫描**即可。

> 请只对已获得授权的目标使用本工具。被动枚举过程中，工具仍会代表你向第三方数据源发送请求。

## 界面截图

| 结构化分析 | 工具联动 |
|---|---|
| ![分析](docs/screenshots/analysis-zh.png) | ![联动](docs/screenshots/pipeline-zh.png) |

| 历史任务 | 数据源与密钥 |
|---|---|
| ![历史](docs/screenshots/history-zh.png) | ![数据源](docs/screenshots/providers-zh.png) |

![设置](docs/screenshots/settings-zh.png)

## 实现思路

整体上就是一个负责启动和管理子进程的桌面客户端。

- \`SubfinderCommandBuilder\` 将 \`ScanOptions\` 转换为命令行参数。它不涉及 I/O，适合单元测试。固定追加 \`-json -cs -silent -nc -duc\`；目标超过 30 个时，不再重复传入 \`-d\`，而是生成临时文件并使用 \`-dL\`。
- \`ProcessRunner\` 使用 \`ProcessStartInfo.ArgumentList\` 启动引擎，不经过 shell；标准输入输出使用 UTF-8，取消扫描时会终止整个进程树。
- 程序通过 \`IAsyncEnumerable\` 逐行读取引擎输出，并追加到 \`ResultStore\`。所有页面共用这份结果数据，界面每隔 120ms 批量刷新一次。
- \`HistoryStore\` 使用 SQLite 保存扫描任务和结果，每次会话在一个事务中完成写入。

应用本身不直接查询数据源，所有枚举工作都由配置的 \`subfinder\` 引擎执行。

## 目录结构

\`\`\`
src/SubfinderGUI/
├─ Models/      ScanOptions、SubdomainResult、ScanSession、ProviderEntry、PipelineHit、AppSettings
├─ Services/    进程管理、命令构建、解析器、存储、分析、导出、本地化
├─ ViewModels/  各页面对应的 ViewModel，以及负责导航的 MainWindowViewModel
├─ Views/       MainWindow 和 Pages/（扫描、分析、联动、历史、数据源、设置）
├─ Styles/      主题字典、控件样式、图标几何
├─ Localization/ Strings.zh-CN.axaml、Strings.en.axaml
└─ Assets/      app.ico
tests/SubfinderGUI.Tests/   单元测试和引擎集成测试
\`\`\`

MVVM 使用 \`CommunityToolkit.Mvvm\`，依赖注入使用 \`Microsoft.Extensions.DependencyInjection\`，在 \`App.OnFrameworkInitializationCompleted\` 中完成应用组装。

## 构建与测试

\`\`\`bash
dotnet build
dotnet test
\`\`\`

目前共有 52 个测试，覆盖命令构建、两个输出解析器、分析规则，以及 \`provider-config.yaml\` 的读写往返。集成测试在找到引擎二进制文件时会实际调用引擎；如果没有找到，则直接结束，不执行引擎验证。要运行集成测试，将 \`SUBFINDER_EXE\` 环境变量指向你的引擎：

\`\`\`bash
SUBFINDER_EXE=/path/to/subfinder dotnet test
\`\`\`

## 打包独立版本

\`\`\`bash
dotnet publish src/SubfinderGUI/SubfinderGUI.csproj \\
  -c Release -r win-x64 --self-contained true \\
  -p:PublishSingleFile=true \\
  -p:IncludeNativeLibrariesForSelfExtract=true \\
  -o publish
\`\`\`

该命令会生成自包含的单文件版本，目标机器无需另外安装 .NET 运行时。去掉 \`--self-contained true\` 后，生成的就是依赖框架的版本，运行时需要目标机器安装 .NET 9。

## 数据文件

应用会将可写数据保存在当前用户的应用数据目录中（例如 Windows 下的 \`%APPDATA%\\SubfinderGUI\\\`）：

| 文件 | 用途 |
|---|---|
| \`settings.json\` | 引擎路径、主题、语言、上次使用的目标 |
| \`history.db\` | 保存扫描任务和结果的 SQLite 数据库 |

临时目标列表和工具输出保存在系统临时目录中（例如 Windows 下的 \`%TEMP%\\SubfinderGUI\\\`）。\`provider-config.yaml\` 则直接从你配置的路径读取并写回（Windows 下默认是 \`%APPDATA%\\subfinder\\provider-config.yaml\`），应用不会另外保存一份副本。

## 已知限制

- **密钥状态是推断出来的，不代表密钥已通过验证。** subfinder v2.17.0 实际没有 \`-ck\` 参数（尽管它的 README 中有相关说明），因此应用根据数据源目录中的 \`keyRequirement\` 字段，以及是否填写了密钥来显示状态。密钥是否有效，要等真正执行扫描时才能知道。
- **目前实际验证过的只有 Windows。** 项目也提供 Linux 和 macOS 的 CI 构建，但尚未在这些平台上完成完整的运行验证。
- **引擎需要自行准备。** 应用不会内置 subfinder，应用版本和引擎版本也可能不同；侧边栏显示的是从当前配置的二进制中检测到的版本。
- **联动功能需要 httpx / nuclei。** 应用不会自动下载这两个工具。未配置路径时会显示警告，不会悄悄忽略。

## 许可证

[MIT](LICENSE)
