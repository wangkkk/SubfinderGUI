# SubfinderGUI

[English](README.md) · **简体中文**

[subfinder](https://github.com/projectdiscovery/subfinder) 的桌面界面：跑被动子域名枚举，把输出当结构化数据看，而不是一屏刷不完的文本；结果可以直接交给 httpx 或 nuclei。

![.NET](https://img.shields.io/badge/.NET-9.0-512BD4)
![Avalonia](https://img.shields.io/badge/Avalonia-11.3-8B44AC)
![Platform](https://img.shields.io/badge/platform-Windows%2010%2F11-0078D4)
![License](https://img.shields.io/badge/license-MIT-blue)

![扫描页](docs/screenshots/scan-zh.png)

## 这是什么

SubfinderGUI 是**外壳，不是重写**。所有查询都由你指定的 `subfinder` 二进制完成，应用本身不直接访问任何被动数据源。它补的是命令行留给你的那部分活：

- 结果以实时表格呈现，带来源、IP、状态列
- 按来源、前缀、层级三个维度做结构化分析
- 历史任务存 SQLite，可对比前后两次的差异
- 54 个数据源的 API Key 管理，目录由引擎自己给出

## 功能

**扫描** —— 目标一行一个，也可导入文件。三套预设（`快速` / `深度` / `免密钥`），数据源模式（`全部` / `指定` / `排除`），限速、并发、单请求超时、最长运行时间、结果上限、递归、代理、自定义 DNS、仅存活、解析 IP，以及 match / filter 正则。结果随引擎输出实时流入，几万行时表格依然可操作。支持搜索、复制，导出 `txt` / `csv` / `jsonl`。

**分析** —— 子域名总数、数据源数、已解析 IP、存活主机四个统计，外加三张分布图：来源贡献、前缀聚类、层级分布。一键筛选敏感前缀（`dev`、`staging`、`admin` 等）、深层子域名、已解析、存活，可与自由文本查询叠加。

**联动** —— 把当前结果集交给 **httpx**（状态码、标题、技术栈、Web 服务器）或 **nuclei**（模板、危害等级）。命中结果回写到对应行，主机状态和漏洞发现集中在一处。

**历史** —— 每次跑完都会落库。可以预览历史任务、查看相对上一次新增和消失的条目、恢复到工作区，或按原参数重跑。

**数据源** —— 从 `subfinder -ls -oJ` 读取实时目录，与你的 `provider-config.yaml` 合并，按源显示密钥状态（已配置 / 未配置 / 免密钥）。可在界面内直接增删改并写回 YAML。

**外观** —— 深色、浅色、跟随系统三种主题；中文和英文两套界面。

## 环境要求

| | |
|:--|:--|
| **系统** | Windows 10 / 11。代码是跨平台的，但只在 Windows 上验证过。 |
| **运行时** | [.NET 9 桌面运行时](https://dotnet.microsoft.com/download/dotnet/9.0)，或直接用自包含发布版 |
| **引擎** | [subfinder](https://github.com/projectdiscovery/subfinder/releases) v2.x，开发与测试基于 **v2.17.0** |
| **可选** | [httpx](https://github.com/projectdiscovery/httpx) 和 [nuclei](https://github.com/projectdiscovery/nuclei)，用于联动页 |

应用**不下载也不内置**引擎，需要你自己装。没有指定目录这一说：应用只需要一个能指向该二进制的路径。

1. 到 [subfinder 发布页](https://github.com/projectdiscovery/subfinder/releases) 下载 Windows 压缩包（例如 `subfinder_2.17.0_windows_amd64.zip`）。
2. 把 `subfinder.exe` 解压到任意位置。放在 `PATH` 里的某个目录最省事；`%USERPROFILE%\go\bin`、`%USERPROFILE%\bin`、`C:\ProgramData\chocolatey\bin` 也能被识别。
3. 启动 SubfinderGUI。**仅首次运行**（`settings.json` 尚不存在时）会自动在上述位置查找并填好路径。
4. 如果路径仍为空或不对，打开**设置 → 引擎路径**，手动选中 `subfinder.exe`。点**检测**可以重新探测，不用重启。

引擎响应正常时，侧边栏底部的状态块会变绿并显示探测到的版本号；一直是灰色说明路径不对。`httpx.exe` 和 `nuclei.exe` 同理，两者都是可选的，只用于联动页。

## 快速开始

```bash
git clone https://github.com/wangkkk/SubfinderGUI.git
cd SubfinderGUI
dotnet build
dotnet run --project src/SubfinderGUI
```

首次启动后到**设置**里确认一下自动填入的引擎路径。然后在**扫描**页填入域名、选一个预设、点**开始扫描**。

> 请只在获得授权的目标上使用。被动枚举同样会以你的名义访问第三方数据源。

## 界面截图

| 结构化分析 | 工具联动 |
|---|---|
| ![分析](docs/screenshots/analysis-zh.png) | ![联动](docs/screenshots/pipeline-zh.png) |

| 历史任务 | 数据源与密钥 |
|---|---|
| ![历史](docs/screenshots/history-zh.png) | ![数据源](docs/screenshots/providers-zh.png) |

![设置](docs/screenshots/settings-zh.png)

## 实现思路

本质是一个写得比较克制的子进程封装。

- `SubfinderCommandBuilder` 负责把 `ScanOptions` 翻译成命令行参数，是纯函数、无 I/O，因此可以完整单测。固定追加 `-json -cs -silent -nc -duc`，目标超过 30 个时从重复 `-d` 切换成临时 `-dL` 文件。
- `ProcessRunner` 用 `ProcessStartInfo.ArgumentList` 启动引擎（不经过 shell，因此没有引号和注入问题），UTF-8 读写 stdio，取消时杀掉整棵进程树。
- 输出按行从 `IAsyncEnumerable` 读出后追加进 `ResultStore`，它是所有页面唯一的数据源。视图用 120ms 定时器批量刷到界面，这是一万两千行扫描时表格不卡的原因。
- `HistoryStore` 每个会话一个事务，把任务和结果写进 SQLite。

没有任何抓取、缓存或伪造：引擎没输出，表格就是空的。

## 目录结构

```
src/SubfinderGUI/
├─ Models/      ScanOptions、SubdomainResult、ScanSession、ProviderEntry、PipelineHit、AppSettings
├─ Services/    进程封装、命令构建、解析器、存储、分析、导出、本地化
├─ ViewModels/  每个页面一个，外加负责导航的 MainWindowViewModel
├─ Views/       MainWindow 与 Pages/（扫描、分析、联动、历史、数据源、设置）
├─ Styles/      主题字典、控件样式、图标几何
├─ Localization/ Strings.zh-CN.axaml、Strings.en.axaml
└─ Assets/      app.ico
tests/SubfinderGUI.Tests/   单元测试 + 引擎集成测试
```

MVVM 用 `CommunityToolkit.Mvvm`，依赖注入用 `Microsoft.Extensions.DependencyInjection`，组装点在 `App.OnFrameworkInitializationCompleted`。

## 构建与测试

```bash
dotnet build
dotnet test
```

52 个测试覆盖命令构建、两个输出解析器、分析规则以及 `provider-config.yaml` 的读写往返。集成测试会真的调引擎，找不到二进制时**自动跳过**。要跑它们，把 `SUBFINDER_EXE` 环境变量指向你的二进制：

```bash
SUBFINDER_EXE=/path/to/subfinder.exe dotnet test
```

## 打包独立版本

```bash
dotnet publish src/SubfinderGUI/SubfinderGUI.csproj \
  -c Release -r win-x64 --self-contained true \
  -p:PublishSingleFile=true \
  -p:IncludeNativeLibrariesForSelfExtract=true \
  -o publish
```

产出单个 `publish/SubfinderGUI.exe`（约 96 MB），不依赖运行时。把 `--self-contained true` 去掉则约 79 MB，需要目标机器装有 .NET 9 桌面运行时。

## 数据文件

所有可写数据都在 `%APPDATA%\SubfinderGUI\`：

| 文件 | 用途 |
|---|---|
| `settings.json` | 引擎路径、主题、语言、上次的目标 |
| `history.db` | 扫描任务与结果的 SQLite 数据库 |

临时目标列表和工具输出放在 `%TEMP%\SubfinderGUI\`。`provider-config.yaml` 直接读写你配置的路径（默认 `%APPDATA%\subfinder\provider-config.yaml`），应用不另存副本。

## 已知限制

- **密钥状态是推导出来的，不是校验出来的。** subfinder v2.17.0 实际没有 `-ck` 参数（尽管它的 README 里写了），所以应用根据目录里的 `keyRequirement` 字段加上你是否填了 Key 来推导状态。Key 填错只有在真正扫描时才会暴露。
- **实际上只支持 Windows。** 除任务栏闪烁外没有用到平台专有 API，但 macOS 和 Linux 上未做验证。
- **引擎不内置。** 应用与二进制版本可能不一致，侧边栏显示的是实际探测到的版本。
- **联动页需要 httpx / nuclei。** 两者都不会自动下载，路径没配时显示警告而不是静默失败。

## 许可证

[MIT](LICENSE)
