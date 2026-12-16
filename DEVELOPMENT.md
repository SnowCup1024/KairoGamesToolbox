# 开罗游戏工具箱开发指南

本文记录 v2.0 的技术方案和工程约定。Beta 1 已建立 Core、Launcher 和打包脚本，当前实现范围见[本版更新记录](Docs/UpdateHistory/v2.0_UpdateHistory.txt)。下文的模块划分和功能边界包含后续开发目标。

产品使用说明见根目录 `README.md`。Agent 的工作边界、检查原则、升版时机和交付权限见 [AGENTS.md](AGENTS.md)。

## 开发环境与技术选型

| 项目 | 约定 |
| --- | --- |
| 开发环境 | Windows x64、.NET 10 SDK、Windows SDK、PowerShell |
| 语言与运行框架 | C# 14、.NET 10，启用可空引用类型 |
| 桌面界面 | WinUI 3、Windows App SDK、XAML |
| 界面架构 | MVVM，使用 `CommunityToolkit.Mvvm` |
| 依赖注入 | `Microsoft.Extensions.DependencyInjection` |
| 数据格式 | JSON，用于游戏目录、设置和本地化资源 |
| 构建与交付 | MSBuild、.NET CLI、PowerShell，目标为 `win-x64` |

根目录 `global.json` 沿用 `10.0.400`、`rollForward: latestPatch`、`allowPrerelease: false`，允许同一 SDK 功能带内的补丁更新。项目使用 .NET 10 默认的 C# 14，避免随本机 SDK 改变语言版本。

Core 目标框架为 `net10.0`，Launcher 为 `net10.0-windows10.0.26100.0`。后者的 Windows 版本用于选择编译时可用的 API。最低运行系统暂以 Windows 10 1809 为目标，实际兼容范围尚未实测。Windows App SDK 分包版本见 `Src/Launcher/Launcher.csproj`。

## 项目结构

保留两个主要项目，依赖方向为 `Launcher → Core`。目录按实际代码需要创建。

```text
Src/
  Core/
    Models/          游戏、安装记录等数据模型
    Games/           游戏目录、识别、搜索与排序
    Steam/           Steam 库解析、账号和网络数据
    Settings/        设置模型与持久化
    Services/        跨模块业务服务
  Launcher/
    App.xaml         启动入口与应用资源
    MainWindow.xaml  主窗口与导航
    Views/           页面
    ViewModels/      页面状态与命令
    Controls/        可复用控件
    Converters/      界面绑定转换
    Services/        窗口、导航和其他界面服务
    Assets/          图标和静态素材
    Resources/       样式、主题与本地化资源
Scripts/             构建和打包工具
Docs/                需要独立维护的专题资料
global.json          SDK 选择
Directory.Build.props  公共构建属性与输出路径
Version.props        产品数字版本和发布通道
```

### 页面与服务如何协作

以游戏库刷新为例，页面将刷新按钮绑定到 `LibraryViewModel.RefreshCommand`。命令调用 `GameLibraryService`，由服务合并游戏目录、Steam 扫描结果和手动添加的游戏。ViewModel 更新列表、加载状态和错误提示，页面通过绑定显示结果。

- **Core** 不引用 WinUI 控件或页面。业务服务返回数据和可区分的错误，由界面决定如何呈现。
- **View** 用 XAML 表达布局和绑定。焦点、动画、窗口拖动等界面行为可放在 `.xaml.cs`。
- **ViewModel** 使用 `ObservableObject`、`ObservableProperty` 和 `RelayCommand` 管理可观察状态与命令。异步刷新应能取消，过期结果不能覆盖较新的数据。
- **依赖注入** 在应用启动入口集中注册，通过构造函数传入依赖。设置、目录和封面缓存等共享服务按应用复用，详情页状态按访问创建。接口按实际替换需求引入。

## 功能边界与开发约定

### 游戏库与详情

游戏库是首页，展示完整目录。按已安装、已拥有但未安装、未拥有或状态未知分区。已安装游戏按最近游玩排序，其他分区沿用可配置排序。没有 Steam 账号数据时保留未知状态，不推断为未拥有。

所有游戏均可进入详情页。保留 Steam 集成和手动添加非 Steam 游戏的入口。同一游戏可关联不同安装目录，涉及文件的操作以选定目录为准。移除库记录只解除关联，保留游戏文件。

### 模组与攻略

先完成工具箱主体，再设计模组模块，最后接入攻略。

- 项目自制模组由线上仓库分发。详情页展示说明和安装状态。安装、更新时下载对应内容并释放到有效游戏目录，支持卸载。取消运行时控制与参数设置。一个游戏对应多少个模组包留到模块设计时确定。
- 首版攻略按游戏汇总网页链接，使用系统浏览器打开。应用内阅读暂不纳入首版。

### 数据、界面与旧代码复用

- 以 Steam AppID 识别游戏。名称、别名和拼音用于展示与搜索，切换语言不改变游戏身份。发售日期使用 `YYYY-MM-DD`，只有模糊档期时留空。
- 界面支持简体中文、繁体中文、英文和日文，主题支持跟随系统、浅色和深色。用户可见文本集中管理，动态内容使用占位符，布局为不同语言和窗口宽度留出空间。
- 单个设置项直接放在页面上，用标题、对齐和间距组织内容。只在需要将多个相关功能分组时使用卡片。
- 设置、手动添加的游戏记录和封面缓存存放在 `%LocalAppData%\KairoGamesToolbox`。Steam API Key 使用 Windows 当前用户凭据保护机制加密，不写入日志。
- 从 v1.1 按需复用游戏目录、翻译、图标、搜索排序算法、VDF 解析和游戏识别等实现。复用时去除对旧页面和全局状态的依赖。旧数据可直接复用或保留原状，无需专门实现旧版兼容层。
- 维护文档使用中文。注释说明设计原因、边界条件和兼容取舍，避免逐行复述代码。

## 版本命名

根目录 `Version.props` 是版本的唯一来源。`ToolboxVersion` 使用三段数字 `X.Y.Z`，其中 `Z` 从 1 开始。`ToolboxIsBeta` 决定展示通道。程序集版本、文件版本和程序内版本信息从同一组属性生成。

| 内部版本 | ToolboxIsBeta | 界面展示 | 标签及文件名中的版本 |
| --- | --- | --- | --- |
| 2.0.1 | true | v2.0 Beta 1.3（第 3 轮） | v2.0-Beta-1 |
| 2.0.2 | true | v2.0 Beta 2.1（第 1 轮） | v2.0-Beta-2 |
| 2.0.3 | false | v2.0 Release | v2.0-Release |

每轮 Beta 功能交付将 `Version.props` 的 `ToolboxRound` 与更新记录中的轮次同步。换新 Beta 时从 1 开始。轮次写入 Windows 文件版本的第四段，例如 `2.0.1.3`。同一 Beta 共用打包路径，比较构建先后时按文件版本的数字分段比较。

Beta 标题栏在应用名称后显示含轮次的版本，正式版标题栏只显示应用名称。关于页点击版本可切换显示三段内部版本。表中正式版仅演示在 Beta 2 后转正的情况，正式版占用下一个内部序号，对外省略第三段和轮次。

## 构建与发布

在仓库根目录运行 `pwsh -NoProfile -File Scripts/BuildRelease.ps1` 生成当前版本的 EXE 和 ZIP。已有适用的 Release 还原结果时可传入 `-NoRestore`。脚本只负责本地打包。

1. **确定版本与说明。** 从 `Version.props` 读取数字版本和通道，统一生成展示文字与文件名中的版本。v2.0 系列共用[更新记录](Docs/UpdateHistory/v2.0_UpdateHistory.txt)，文件和关于页均按时间倒序排列。新轮次插在对应版本标题下方，新版本放在文件顶部。旧版记录见[历史归档](Docs/UpdateHistory/Legacy_UpdateHistory.md)，应用内更新说明同步四种语言。
   关于页按文件顺序显示。时间统一使用北京时间（UTC+8），取该轮首次打包前写入更新记录的时刻，重打包不变。第 1 至 5 轮按对应 Git 提交时间补录。轮次标题写作 `第 3 轮（2026-12-16 22:24:58）`，每条变化以 `- ` 开头。在 `Src/Launcher/Resources/History.json` 中以简体中文原文为键维护繁体中文、日文和英文译文。
2. **生成程序。** 以 Launcher 为发布入口，使用 `Release` 配置和 `win-x64` 运行时。采用非 MSIX 部署，.NET 与 Windows App SDK 均自包含。启用单文件压缩和原生依赖自解压。编译与发布阶段使用一致的单文件属性，避免复用配置不匹配的中间产物。
3. **生成压缩包。** 从发布目录取出 `KairosoftGameToolbox.exe`，直接放在 ZIP 根目录。EXE 名称固定，版本和平台写入 ZIP 文件名。同版本重新打包时覆盖对应产物。
4. **发布到 GitHub 时**，标签使用表中的连字符格式，发行标题使用界面展示版本，正文使用本次更新说明。Beta 标记为预发行，Release 标记为正式发行。

以 v2.0 Beta 1 为例，产物路径如下。

```text
.Build/Publish/v2.0-Beta-1/KairosoftGameToolbox.exe
.Build/Package/KairosoftGameToolbox-v2.0-Beta-1-win-x64.zip
```

构建配置中的 `Release` 只决定编译方式，Beta 交付也使用该配置。产品是否为正式版由 `ToolboxIsBeta` 决定。
