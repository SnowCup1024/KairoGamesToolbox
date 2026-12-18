# 开罗游戏工具箱开发指南

本指南说明如何维护和交付工程。当前数字版本以 [Version.props](Version.props) 为准。

- 调整应用行为时查阅[运行说明](Docs/Runtime.md)，包括游戏识别、同步、缓存、隐私和界面约定。
- 修改公开游戏目录时查阅[目录维护指南](Catalog/README.md)。目录采集可独立于软件发版运行。
- 追溯某轮改动时查阅[更新记录](#更新记录)。尚未交付的方向单列在[后续规划](#后续规划)。
- Agent 的权限和工作边界见[协作规则](AGENTS.md)。

## 开发环境与技术选型

| 项目 | 约定 |
| --- | --- |
| 开发环境 | Windows x64、.NET 10 SDK、Windows SDK、PowerShell |
| 语言与运行框架 | C# 14、.NET 10，启用可空引用类型 |
| 桌面界面 | WinUI 3、Windows App SDK、XAML |
| 界面架构 | MVVM，使用 `CommunityToolkit.Mvvm` |
| 依赖注入 | `Microsoft.Extensions.DependencyInjection` |
| 数据格式 | JSON，用于游戏目录、设置 |
| 构建与交付 | MSBuild、.NET CLI、PowerShell，目标为 `win-x64` |

根目录 `global.json` 沿用 `10.0.400`、`rollForward: latestPatch`、`allowPrerelease: false`，允许同一 SDK 功能带内的补丁更新。项目使用 .NET 10 默认的 C# 14，避免随本机 SDK 改变语言版本。

Core 目标框架为 `net10.0`，Launcher 为 `net10.0-windows10.0.26100.0`。后者的 Windows 版本用于选择编译时可用的 API。最低运行系统暂以 Windows 10 1809 为目标，实际兼容范围尚未实测。Windows App SDK 分包版本见 `Src/Launcher/Launcher.csproj`。

## 项目结构

保留两个主要项目，依赖方向为 `Launcher → Core`。目录按实际代码需要创建。

```text
Src/
  Core/
    Games/           目录加载、游戏识别、搜索和本地游玩统计
    Settings/        设置模型与持久化
  Launcher/
    App.xaml         启动入口与应用资源
    MainWindow.xaml  主窗口与导航
    Views/           页面
    ViewModels/      页面状态与命令
    Services/        Steam 客户端与 Web API、存储初始化、缓存和封面
    Resources/       应用图片资源
Catalog/             Steam 目录采集、人工修正与在线数据
Scripts/             构建和打包工具
Docs/                需要独立维护的专题资料
global.json          SDK 选择
Directory.Build.props  公共构建属性与输出路径
Version.props        产品数字版本和发布通道
```

### 代码职责

- **Core** 管理数据模型、目录匹配、扫描及配置读写，不引用 WinUI。业务逻辑返回结果和可区分的错误，由界面决定如何呈现。
- **Launcher/Services** 封装 Windows 平台、Steam 接入与封面处理。Steam 原生调用限定在查询子进程内。
- **ViewModels** 通过可观察属性组织页面状态、筛选和排序。异步操作应支持取消，避免旧请求覆盖新结果。
- **Views** 使用 XAML 表达布局和绑定。焦点、动画、窗口拖动、目录选择和确认弹窗可放在对应的界面代码中。
- **App** 集中注册依赖，设置、目录和封面缓存等共享服务按应用复用。接口按实际替换需求引入。

维护文档使用中文。注释说明设计原因和边界条件，避免逐行复述代码。只使用当前数据格式，不引入旧版路径探测、字段别名、迁移或兼容分支。

## 版本命名

只修改根目录 `Version.props` 中的 `ToolboxVersion`。格式为 `主版本.次版本.阶段.轮次`。四段都用十进制整数。程序集、Windows 文件版本、产品版本和关于页的内部版本使用同一组数字。

| 产品 | 阶段 | 轮次 | 内部及 Windows 版本 | 关于页 | GitHub 标签与文件名中的版本 |
| --- | --- | --- | --- | --- | --- |
| v2.0 | Beta 4 | 5 | 2.0.4.5 | v2.0 Beta 4.5 | v2.0-Beta-4 |
| v2.0 | Beta 5 | 4 | 2.0.5.4 | v2.0 Beta 5.4 | v2.0-Beta-5 |
| v2.0 | Beta 6 | 8 | 2.0.6.8 | v2.0 Beta 6.8 | v2.0-Beta-6 |
| v2.0 | Release（假设 Beta 6 后转正） | 0 | 2.0.7.0 | v2.0 Release | v2.0-Release |
| v2.1 | Beta 1 | 1 | 2.1.1.1 | v2.1 Beta 1.1 | v2.1-Beta-1 |

- 阶段从 1 开始。Beta 轮次从 1 递增，进入下一 Beta 时轮次重新从 1 开始。标题栏显示应用名和完整 Beta 版本。关于页点击版本号切换内部数字。
- 轮次 0 专用于正式版，阶段取最后一个 Beta 的下一号。正式版标题栏只显示应用名。按 [System.Version 的数字顺序](https://learn.microsoft.com/dotnet/api/system.version.compareto) 比较更新，`2.0.0` 会早于 `2.0.4.5`，因此同一产品版本转正时不回退到零阶段。
- 文件名与标签统一使用 ASCII 连字符，保留主次版本之间的小数点。同一 Beta 的各轮共用一个文件名和发布目录。标签仅在获准发布时创建，日常提交不移动已有标签。

### 更新记录

[Beta 1](Docs/UpdateHistory/v2.0-Beta-1-UpdateHistory.txt)、[Beta 2](Docs/UpdateHistory/v2.0-Beta-2-UpdateHistory.txt)、[Beta 3](Docs/UpdateHistory/v2.0-Beta-3-UpdateHistory.txt)、[Beta 4](Docs/UpdateHistory/v2.0-Beta-4-UpdateHistory.txt)、[Beta 5](Docs/UpdateHistory/v2.0-Beta-5-UpdateHistory.txt) 和 [Beta 6](Docs/UpdateHistory/v2.0-Beta-6-UpdateHistory.txt) 各使用一个 `<标签>-UpdateHistory.txt`。以 Beta 6 为例，标题写作 `v2.0 Beta 6`，最新一轮放在标题下，轮次行写作 `第 5 轮（2026-12-17 22:45:00）`，每项以 `- ` 开头。Launcher 自动嵌入这些文件，关于页按时间倒序展示。旧版记录见[历史归档](Docs/UpdateHistory/Legacy_UpdateHistory.md)。

时间取本轮交付前写入记录的北京时间（UTC+8），精确到秒，重新打包不改时间。每轮分别列出新增、行为变化、修复和移除。遵循 [历史保留规则](AGENTS.md#交付权限)，同一轮的后续提交在该轮追加记录，保留已有条目。补录时查不到推送时间则用最后一次提交时间。未编号的提交归入之后第一个有编号的版本。

## 构建与发布

在仓库根目录运行 `pwsh -NoProfile -File Scripts/BuildRelease.ps1` 生成当前版本的 EXE 和 ZIP。已有适用的 Release 还原结果时可传入 `-NoRestore`。脚本只负责本地打包。

1. **确定版本与说明。** 同步四段版本和本轮记录。打包脚本从同一版本推导标签及产物名。
2. **生成程序。** 以 Launcher 为发布入口，使用 `Release` 配置和 `win-x64` 运行时。采用非 MSIX 部署，.NET 与 Windows App SDK 均自包含。启用单文件压缩和原生依赖自解压。编译与发布阶段使用一致的单文件属性，避免复用配置不匹配的中间产物。
3. **生成压缩包。** 从发布目录取出 `KairosoftGameToolbox.exe`，直接放在 ZIP 根目录。EXE 名称固定，版本和平台写入 ZIP 文件名。同版本重新打包时覆盖对应产物。
4. **发布到 GitHub 时**，标签使用表中的连字符格式，发行标题使用界面展示版本，正文使用本次更新说明。Beta 标记为预发行，Release 标记为正式发行。

以 v2.0 Beta 6 为例，产物路径如下。

```text
.Build/Publish/v2.0-Beta-6/KairosoftGameToolbox.exe
.Build/Package/KairosoftGameToolbox-v2.0-Beta-6-win-x64.zip
```

构建配置中的 `Release` 只决定编译方式，Beta 交付也使用该配置。产品通道由第四段决定。Release 配置禁用调试符号，Debug 构建仍可生成 PDB。

## 后续规划

以下是设计方向，尚未实现，未指定开发轮次。

1. 完善工具箱主体。重构游戏详情时再传递各安装来源的具体路径，按用户选择的目录处理启动和文件操作。游戏卡片快捷操作与右键菜单留待后续设计。
2. 主体完成后设计模组模块，届时再处理存档。自制模组通过线上仓库分发，详情页提供说明、安装状态、安装、更新和卸载。包的组织方式待定，不提供运行时控制和参数设置。
3. 最后接入攻略。首版按游戏汇总网页链接，用系统浏览器打开，暂不做应用内阅读。
