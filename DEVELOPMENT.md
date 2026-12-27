# 开罗游戏工具箱开发指南

维护工程时按需查阅[项目结构](#项目结构)、[版本命名](#版本命名)、[更新记录](#更新记录)和[构建与发布](#构建与发布)。

应用的数据流和存储约定见[运行说明](Docs/Runtime.md)。公开游戏目录独立维护，采集和修正见[目录维护指南](Catalog/README.md)。Agent 是否开启新轮次、提交或打包，遵循[协作规则](AGENTS.md#判断交付范围)。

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

SDK 版本以 [global.json](global.json) 为准，允许同一功能带内的稳定补丁更新。项目使用 .NET 10 默认的 C# 14。

[Core](Src/Core/Core.csproj) 面向 `net10.0`。[Launcher](Src/Launcher/Launcher.csproj) 的目标框架决定编译时可用的 Windows API，`TargetPlatformMinVersion` 声明最低系统版本为 Windows 10 1809。实际兼容范围尚未实测。

## 项目结构

依赖方向为 `Launcher → Core`。应用与公开目录的交界是 [games.json](Catalog/games.json)，Core 在构建时嵌入该文件，运行时可从 GitHub 获取更新。

```text
Src/
  Core/
    Games/           公开目录、游戏识别、本地目录关联、搜索与 Steam 游玩记录
    Settings/        外观、窗口与游戏库排序的持久化
  Launcher/
    App.xaml         启动入口与应用资源
    MainWindow.xaml  主窗口与导航
    Views/           页面
    ViewModels/      页面状态与命令
    Services/        Steam 客户端与 Web API、存储初始化、缓存和封面
    Resources/       应用图片资源
Catalog/             Steam 目录采集、人工修正与在线数据
Mods/Shared/         游戏内面板、绘制和输入
Mods/Games/          各游戏独立的 BepInEx 插件工程
Scripts/             构建和打包工具
Docs/                需要独立维护的专题资料
global.json          SDK 选择
Directory.Build.props  公共构建属性与输出路径
Version.props        产品数字版本和发布通道
```

### 代码职责

游戏库的卡片数据见 [LibraryTile](Src/Launcher/ViewModels/LibraryTile.cs)，排序与筛选由 [LibraryViewModel](Src/Launcher/ViewModels/LibraryViewModel.cs) 管理。卡片菜单和悬浮操作集中在 [LibraryPage.Actions](Src/Launcher/Views/LibraryPage.Actions.cs)，与详情页共用 [GameActions](Src/Launcher/Views/GameActions.cs)。本地计时选择界面位于 [LocalGamesPage.Playtime](Src/Launcher/Views/LocalGamesPage.Playtime.cs)，分组读写由 [PlaytimeGroups](Src/Launcher/Services/PlaytimeGroups.cs) 负责。

[SteamLibrary](Src/Launcher/ViewModels/SteamLibrary.cs) 管理账号会话和游戏库同步，[SteamLibrary.Monitor](Src/Launcher/ViewModels/SteamLibrary.Monitor.cs) 负责安装跟踪和退出后刷新时间。跨进程请求由 [InstanceSwitch](Src/Launcher/Services/InstanceSwitch.cs) 接收，桌面快捷方式只传递已关联副本的标识。

- **Core** 管理数据模型、目录匹配、扫描及配置读写，不引用 WinUI。业务逻辑返回结果和可区分的错误，由界面决定如何呈现。
- **Launcher/Services** 封装 Windows 平台、Steam 接入与封面处理。Steam 原生调用限定在查询子进程内。
- **ViewModels** 通过可观察属性组织页面状态、筛选和排序。异步操作应支持取消，避免旧请求覆盖新结果。
- **Views** 使用 XAML 表达布局和绑定。焦点、动画、窗口拖动、目录选择和确认弹窗可放在对应的界面代码中。
- **App** 集中注册依赖，设置、目录和封面缓存等共享服务按应用复用。接口按实际替换需求引入。

维护文档使用中文。注释说明设计原因和边界条件，避免逐行复述代码。只使用当前数据格式，不引入旧版路径探测、字段别名、迁移或兼容分支。

## 游戏内面板

模组插件独立于 WinUI 工程。《ONE PIECE 海洋盛宴》和《飞空艇探险物语》，使用 BepInEx 6 IL2CPP x86 #794 自带的 .NET 6 运行时。将官方依赖包解压到 `.Build/Dependencies/BepInEx-794`。编译时使用同一游戏生成的 interop 引用，两个项目的默认目录分别为 `.Build/Dependencies/OPGG-interop` 和 `.Build/Dependencies/Sky-interop`，也可用 `-p:InteropDir=绝对路径` 指向测试副本的 `BepInEx/interop`。

Dorayaki 和 HotSprings 也使用 IL2CPP。DemonCastle 使用 BepInEx 6 Mono Windows x86 #794，将官方包解压到 `.Build/Dependencies/Mono794`，引用测试游戏 Managed 程序集。Mono 插件目标为 netstandard2.1。打包脚本按游戏写入 Runtime 并选择编译输出目录。

运行 `dotnet build Mods/Games/GrandGourmet -c Release`，将 `.Build/Output/GrandGourmet/Release/net6.0/KairoMods.GrandGourmet.dll` 放到已安装对应依赖的测试副本的 `BepInEx/plugins/GrandGourmet`。首次手动部署时在该副本的 BepInEx.cfg 中关闭 Logging 下的 UnityLogListening 和 Logging.Console 下的 Enabled，将 IL2CPP 下的 UnityBaseLibrariesSource 留空。快捷键由工具箱写入 BepInEx/config/KairoMods.shortcut，手动部署时填写一行组合键，例如 Ctrl + Alt + F10。依赖、生成引用与游戏文件均只保存在 Git 已忽略的目录。

模组可以单独发布。使用 `dotnet build Mods/Games/GrandGourmet -c Release -p:ModRevision=1` 编译，然后运行 `pwsh -NoProfile -File Scripts/PackageMod.ps1 -Game GrandGourmet -Revision 1`。《飞空艇探险物语》编译项目和打包参数中的 GrandGourmet 均换为 Skyship。示例中的 1 是当前工具箱轮次内该游戏的模组序号，同一轮迭代必须递增。包名与 DLL 产品版本使用 Version.props 的四段版本加序号，BepInEx 加载器使用阶段、轮次和序号。将生成的独立 ZIP 与 latest.json 一起提交到同仓库的 `Mods/Packages/<AppID>`，禁止混入第三方依赖和游戏文件。打包脚本将上一版 ZIP 移入 `Mods/Archive/<AppID>`，发布时一并提交归档移动。发布目录只保留最新包和清单。

## 版本命名

当前软件版本只在 [Version.props](Version.props) 的 `ToolboxVersion` 中维护。格式为 `主版本.次版本.阶段.轮次`，四段都用十进制整数。程序集、Windows 文件版本、产品版本和关于页的内部版本使用同一组数字。

下表用 `M`、`m`、`S`、`R` 分别表示四段数字。界面显示由 [ProductVersion](Src/Core/ProductVersion.cs) 生成，标签格式和产物名由[打包脚本](Scripts/BuildRelease.ps1)推导。

| 通道 | 内部及 Windows 版本 | 关于页 | GitHub 标签与文件名中的版本 |
| --- | --- | --- | --- |
| Beta | `M.m.S.R` | `vM.m Beta S.R` | `vM.m-Beta-S` |
| 正式版 | `M.m.S.0` | `vM.m Release` | `vM.m-Release` |

- 阶段从 1 开始。Beta 轮次从 1 递增，进入下一 Beta 时轮次重新从 1 开始。标题栏显示应用名和完整 Beta 版本。关于页点击版本号切换内部数字。
- 轮次 0 专用于正式版，阶段取最后一个 Beta 的下一号。正式版标题栏只显示应用名。同一产品版本转正时不回退到零阶段，保证按 [System.Version 的数字顺序](https://learn.microsoft.com/dotnet/api/system.version.compareto) 比较时正式版高于此前的 Beta。
- 文件名与标签统一使用 ASCII 连字符，保留主次版本之间的小数点。同一 Beta 的各轮共用一个文件名和发布目录。标签仅在获准发布时创建，日常提交不移动已有标签。

### 更新记录

每次开发提交都要单独记录，包括文档修改和同一轮的补充修正。按提交先后确定归属，版本号以提交明确标注的完整版本为准，包含 Beta 轮次。

- **未编号提交**归入其后第一个有明确版本号的版本。版本确定时，按顺序收录自上个版本以来的全部未编号提交，不回填上一轮。
- **连续同号提交**归入同一轮，以最后一次提交为交付依据。每次追加独立条目，保留先前各次提交的完整说明。

例如提交顺序为 `A → 未编号 → B → B`，B 下依次列出未编号提交、第一次 B 和第二次 B，共三条。

每个 Beta 在 [Docs/UpdateHistory](Docs/UpdateHistory/) 下维护一个 `<标签>-UpdateHistory.md`，格式见 [Beta 2 更新记录](Docs/UpdateHistory/v2.0-Beta-2-UpdateHistory.md)。

1. 一级标题标明阶段。顶部摘要用一句话概括该阶段实际交付的内容，另起一行统计轮次和已发生的推送次数。
2. 二级标题写完整版本号和本轮主题。按轮次从早到晚排列，同一轮内按提交顺序追加。每次提交用独立的 Markdown 列表说明实际变化、影响范围及必要的前因后果。
3. 每组列表上方写 GitHub 主分支活动中的原始推送时间和提交链接，格式为 `YYYY-MM-DD HH:mm:ss（UTC） · 提交` 后接指向完整提交的短提交号。同一次推送包含多笔提交时，逐笔使用该次推送时间，推送次数只计一次。
4. 当前提交先在 `**本次更新**` 下写全说明，未推送时不计入推送次数。推送后，**最迟在下一次提交前**，必须按第 3 项用该次实际推送时间、短提交号和完整提交链接替换此标记，更新顶部统计，随下一次提交一并保存。即使下一次只改文档或不带版本号，也要先补齐。

**除按第 4 项补齐上一笔提交的标记外，只可更新顶部摘要（含统计）和本次提交的条目。** 已有轮次标题、提交链接、时间、正文和顺序均须原样保留。撤回、改名和纠错写在发生变更的提交下，发现旧记录有误或遗漏时也在当前条目中说明原委。

[Launcher](Src/Launcher/Launcher.csproj) 自动嵌入匹配 `v*-UpdateHistory.md` 的文件。[关于页](Src/Launcher/Views/AboutPage.xaml.cs) 将本次更新所在轮次置顶，其他轮次按最后一次推送时间倒序展示，轮内顺序与文档一致。[旧版归档](Docs/UpdateHistory/Legacy_UpdateHistory.md) 独立保留。

## 构建与发布

在仓库根目录运行 `pwsh -NoProfile -File Scripts/BuildRelease.ps1` 生成当前版本的 EXE 和 ZIP。已有适用的 Release 还原结果时可传入 `-NoRestore`。脚本读取现有版本，只负责本地打包，不修改版本或更新记录。

脚本以 Launcher 为发布入口，使用 `Release` 配置和 `win-x64` 运行时。采用非 MSIX 部署，.NET 与 Windows App SDK 均自包含。启用单文件压缩和原生依赖自解压。编译与发布阶段使用一致的单文件属性，避免复用配置不匹配的中间产物。

ZIP 根目录只放程序 EXE，文件名固定。版本与平台写入 ZIP 文件名，路径中的 `<标签>` 按[版本命名](#版本命名)替换。

```text
.Build/Publish/<标签>/KairosoftGameToolbox.exe
.Build/Package/KairosoftGameToolbox-<标签>-win-x64.zip
```

构建配置中的 `Release` 只决定编译方式，Beta 交付也使用该配置。产品通道由第四段决定。Release 配置禁用调试符号，Debug 构建仍可生成 PDB。

获准发布到 GitHub 时，标签使用表中的连字符格式，发行标题使用界面展示版本，正文使用本次更新说明。Beta 标记为预发行，Release 标记为正式发行。
