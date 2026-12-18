# 开罗游戏工具箱开发指南

本文记录 v2.0 的技术方案和工程约定。当前实现范围见[本版更新记录](Docs/UpdateHistory/v2.0-Beta-6-UpdateHistory.txt)。下文的模块划分和功能边界包含后续开发目标。

Agent 的工作边界、检查原则、升版时机和交付权限见 [AGENTS.md](AGENTS.md)。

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
    Games/           在线目录、游戏数据与名称搜索
    Settings/        设置模型与持久化
  Launcher/
    App.xaml         启动入口与应用资源
    MainWindow.xaml  主窗口与导航
    Views/           页面
    ViewModels/      页面状态与命令
    Services/        数据目录初始化、封面加载与缓存
    Resources/       应用图片资源
Catalog/             Steam 目录采集、人工修正与在线数据
Scripts/             构建和打包工具
Docs/                需要独立维护的专题资料
global.json          SDK 选择
Directory.Build.props  公共构建属性与输出路径
Version.props        产品数字版本和发布通道
```

### 页面与服务如何协作

同一 Windows 会话通过命名事件限制主窗口为单实例。再次启动通知已有窗口还原并激活，Steam 查询子进程在检查单实例前单独分流。

游戏库启动时先读取活动 Steam 账号的 `Cache/library-<SteamID>.json` 与已确认的本地游戏关联，再在后台重新扫描并同步。Steam 缓存只用于展示，包含账号标识、目录内游戏的归属、安装状态与游玩统计。账号或目录 AppID 集合不匹配时不用该缓存。客户端查询失败时，同一活动账号继续展示匹配的缓存，设置页标明同步失败。缺少缓存时优先展示客户端结果，随后合并 Web API 数据。后台刷新保留滚动位置，不恢复搜索词和上次页面。排序单独记在 `Settings/library.json`，不随外观重置。

游戏库由 `LibraryViewModel.RefreshAsync` 调用 `CatalogService`，先读取随包目录或本地缓存，再从 GitHub 刷新。封面由 `CoverService` 按需下载到用户缓存，仓库只保存 URL。

- **Core** 不引用 WinUI 控件或页面。业务服务返回数据和可区分的错误，由界面决定如何呈现。
- **View** 用 XAML 表达布局和绑定。焦点、动画、窗口拖动等界面行为可放在 `.xaml.cs`。
- **ViewModel** 使用 `ObservableObject`、`ObservableProperty` 和 `RelayCommand` 管理可观察状态与命令。异步刷新应能取消，过期结果不能覆盖较新的数据。
- **依赖注入** 在应用启动入口集中注册，通过构造函数传入依赖。设置、目录和封面缓存等共享服务按应用复用，详情页状态按访问创建。接口按实际替换需求引入。

## 功能边界与开发约定

### 游戏库与详情

游戏库是首页，展示完整目录。封面网格自动适配窗口，按安装和授权状态显示原色、低饱和度或灰度。启动时固定自动扫描，保留手动刷新入口。排序入口位于游戏库。默认按发售时间倒序，Steam 分组有游玩记录时优先按最近游玩排序。手动选择的排序适用于所有分组，重启后沿用。中文名和原始简体中文名允许按顺序跳字匹配，连续匹配优先。使用 TinyPinyin.Net 按需生成音节。搜索可混用连续音节的首字母、部分拼写和全拼。至少五个英文字母的全拼允许一次增删、替换或相邻换位。没有 Steam 账号数据时保留未知状态，不推断为未拥有。

Steam 接入限定 Windows x64。仅在活动进程路径、当前账号和客户端登录状态一致时使用本地接口。独立子进程按目录 AppID 查询授权和安装状态，不依赖第三方 Steam 组件。三区按当前授权划分，未授权的本地残留归入未拥有。查询失败时按上面的缓存规则处理。退出账号或无法确认活动会话时不展示之前的账号数据。Steam 客户端路径自动检测。仅对已安装的目录内 AppID 调用 GetAppInstallDir，存在的本机目录按 AppID 保存在实时会话中，不写入缓存。安装路径不可用时不改变安装标记。授权清单、昵称和游玩统计优先使用当前账号的 Web API 数据。未返回的游戏保留客户端授权，缺失的时间字段逐项回退至当前账号 localconfig.vdf，安装状态始终取本地。卡片分行显示游戏时间、近两周时长和最近运行日期。全部缺失时提示未读取到时间数据，仅缺近期记录时提示近两周没有启动游戏。

本地游戏页的目录卡片和设置页的 Steam、更新、存储与缓存三个分组默认展开，可分别收起。目录重扫和排序保留本次运行中的收起状态，重启后恢复默认。每个目录内按游戏库当前排序展示，不随搜索条件过滤。同一游戏的多个副本按路径排序。启动、刷新游戏库和手动扫描时在后台遍历所选目录及子目录，跳过重解析点。只检查 KairoGames.exe 是否存在，读取 KairoGames_Data/app.info 的开发商和名称，与目录名称及 Steam 原名匹配。精确匹配未命中时忽略空白和标点，兼容附带对应英文原名的括号后缀。steam_appid.txt 可辅助识别，冲突时不添加。识别不运行游戏。

Settings/local-games.json 按根目录保存已确认的 AppID 与安装路径。根目录不得重叠。每个新路径或变更后的身份都须勾选确认，取消后保留根目录，下次扫描重新询问。完整扫描后解除已消失的关联，扫描不完整时保留未能检查的记录，仅本次确认有效的路径参与分组。移除目录或单个关联均保留文件。

同一 AppID 的多个本地副本和 Steam 版合并为一张卡片，来源角标在卡片文字下方横向排列，三个分区按相同的可用宽高计算列数。有效本地游戏归入已安装，纯本地游戏显示发行时间。Steam 未连接时其余游戏保持未知。所有游戏均可进入详情页，启动来源和文件操作留待详情页重构时按所选目录处理。

### 模组与攻略

先完成工具箱主体，再设计模组模块，最后接入攻略。

- 项目自制模组由线上仓库分发。详情页展示说明和安装状态。安装、更新时下载对应内容并释放到有效游戏目录，支持卸载。取消运行时控制与参数设置。一个游戏对应多少个模组包留到模块设计时确定。
- 首版攻略按游戏汇总网页链接，使用系统浏览器打开。应用内阅读暂不纳入首版。

### 数据与界面

- 以 Steam AppID 识别游戏。本地游戏以 app.info 名称和可选的 steam_appid.txt 匹配目录，不使用拼音猜测身份。发行时间按 Steam 时间戳转换为本地日期，模糊档期展示目录中的说明。
- 自定义图标直接在使用处绘制。导航栏使用 16 × 16 逻辑像素的图标区域，轮廓留在边界内，线宽与相邻系统图标协调。
- 当前界面固定使用简体中文，不维护其他语言的界面文案和日志副本，不提供语言或启动状态选择。主题支持跟随系统、浅色和深色。手动卡片只在本次运行中记住最近的选择，切回自动模式后重新启动，手动预览恢复深色和亚克力。
- 临时反馈通过 `ShellViewModel.Notify` 发送到窗口底部，按信息、成功、警告、错误区分。最多同时显示三条，各自显示六秒，超出的排队等待。持续异常保留在对应页面。
- 设置按功能分组使用卡片。外观与窗口设置保存到应用数据目录的 `Settings/appearance.json`。文件采用 UTF-8、两空格缩进和区分大小写的 camelCase 字段名。`theme` 取 Default、Light 或 Dark，`backdrop` 取 Recommended（默认）、Solid、Mica 或 Acrylic。推荐搭配按 [Windows 材质指南](https://learn.microsoft.com/windows/apps/design/signature-experiences/materials) 将主窗口设为云母，菜单沿用 WinUI 的亚克力。手动选择亚克力但系统不支持时尝试云母，云母不可用时使用纯色。`rememberWindow` 默认开启。`bounds` 为普通窗口的像素坐标和尺寸（x、y、width、height），关闭记忆或重置后为 null，下次居中启动。更新设置暂为分组预览。恢复默认设置需确认，仅重置主题、窗口材质、窗口记忆和位置。
- Beta 2.4 首次初始化在读取设置前清空应用数据根目录内的所有旧内容，不跟随目录链接。成功后写入当前用户注册表 `HKCU\Software\KairoGamesToolbox` 的 `StorageInitialized`。此标记跨版本保留，禁止随日常升版、偏好重置或缓存清理删除。
- Beta 在应用数据目录的 `Logs/Beta.log` 记录启动阶段、异常类型、错误码、调用栈及 XAML 解析消息。达到 1 MiB 后轮换，保留上一份 `Beta.previous.log`。只存本机，禁止写入账号、凭据和接口响应。原生进程直接终止时结合 Windows 应用程序事件排查。
- `Cache/Catalog/games.json` 用于离线目录。`Cache/Covers` 按 AppID 和 URL 摘要保存封面。新图解码并写入成功后才删除同一游戏的旧图。手动清理只影响封面内存和磁盘缓存。
- 设置、手动添加的游戏记录和封面缓存存放在 `%LocalAppData%\KairoGamesToolbox`。Steam Web API Key 在设置中直接保存，使用 Windows DataProtectionProvider（LOCAL=user）加密，按 SteamID 存放于 Settings/steam-<SteamID>.bin。移除只删除本机副本。密钥只通过 HTTPS 请求头 x-webapi-key 发送到 api.steampowered.com，不跟随重定向，不写入 URL 或日志。
- 保存后直接同步当前 Steam 账号，不请求网页登录或检查密钥归属。GetPlayerSummaries 只用于获取昵称。接口不可用时使用本地数据。
- GetOwnedGames 和 GetRecentlyPlayedGames 的原始响应仅在内存中处理，只缓存工具箱目录内游戏的合并结果。设置页仅显示同步状态与游戏数据来源。仅获取昵称时不算游戏库已使用 API 数据。
- 整个工具箱只使用当前代码和数据格式。首次初始化仅清空应用数据目录，不读取或迁移旧数据。禁止引入旧版路径探测、字段别名、格式转换或兼容分支。
- 维护文档使用中文。注释说明设计原因、边界条件和兼容取舍，避免逐行复述代码。

## 版本命名

只修改根目录 `Version.props` 中的 `ToolboxVersion`。格式为 `主版本.次版本.阶段.轮次`。四段都用十进制整数。程序集、Windows 文件版本、产品版本和关于页的内部版本使用同一组数字。

| 产品 | 阶段 | 轮次 | 内部及 Windows 版本 | 关于页 | GitHub 标签与文件名中的版本 |
| --- | --- | --- | --- | --- | --- |
| v2.0 | Beta 4 | 5 | 2.0.4.5 | v2.0 Beta 4.5 | v2.0-Beta-4 |
| v2.0 | Beta 5 | 4 | 2.0.5.4 | v2.0 Beta 5.4 | v2.0-Beta-5 |
| v2.0 | Beta 6 | 7 | 2.0.6.7 | v2.0 Beta 6.7 | v2.0-Beta-6 |
| v2.0 | Release（假设 Beta 6 后转正） | 0 | 2.0.7.0 | v2.0 Release | v2.0-Release |
| v2.1 | Beta 1 | 1 | 2.1.1.1 | v2.1 Beta 1.1 | v2.1-Beta-1 |

- 阶段从 1 开始。Beta 轮次从 1 递增，进入下一 Beta 时轮次重新从 1 开始。标题栏显示应用名和完整 Beta 版本。关于页点击版本号切换内部数字。
- 轮次 0 专用于正式版，阶段取最后一个 Beta 的下一号。正式版标题栏只显示应用名。按 [System.Version 的数字顺序](https://learn.microsoft.com/dotnet/api/system.version.compareto) 比较更新，`2.0.0` 会早于 `2.0.4.5`，因此同一产品版本转正时不回退到零阶段。
- 文件名与标签统一使用 ASCII 连字符，保留主次版本之间的小数点。同一 Beta 的各轮共用一个文件名和发布目录。标签仅在获准发布时创建，日常提交不移动已有标签。

### 更新记录

[Beta 1](Docs/UpdateHistory/v2.0-Beta-1-UpdateHistory.txt)、[Beta 2](Docs/UpdateHistory/v2.0-Beta-2-UpdateHistory.txt)、[Beta 3](Docs/UpdateHistory/v2.0-Beta-3-UpdateHistory.txt)、[Beta 4](Docs/UpdateHistory/v2.0-Beta-4-UpdateHistory.txt)、[Beta 5](Docs/UpdateHistory/v2.0-Beta-5-UpdateHistory.txt) 和 [Beta 6](Docs/UpdateHistory/v2.0-Beta-6-UpdateHistory.txt) 各使用一个 `<标签>-UpdateHistory.txt`。标题写作 `v2.0 Beta 4`，最新一轮放在标题下，轮次行写作 `第 5 轮（2026-12-17 22:45:00）`，每项以 `- ` 开头。Launcher 自动嵌入这些文件，关于页按时间倒序展示。旧版记录见[历史归档](Docs/UpdateHistory/Legacy_UpdateHistory.md)。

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
