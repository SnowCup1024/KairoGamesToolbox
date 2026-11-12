# 开罗游戏工具箱

Windows x64 游戏管理器。当前版本 **v1.1 Beta 6**（1.1.6），支持简体中文、繁体中文、英文和日文，以及系统、浅色和深色主题。

内置 65 款游戏目录，支持 Steam 与非 Steam 游戏识别、名称及拼音搜索、封面、启动、商店和存档目录入口。Steam API Key 为可选项，用于拥有状态和游玩统计。

**当前版本不附带任何游戏模组。** 模组平台保留供后续适配使用，旧版已安装到游戏目录的文件不会被自动删除；有有效安装记录时仍可卸载。

## 使用

启动工具箱后选择游戏。Steam 路径可自动识别或在设置中指定；非 Steam 游戏通过选择包含 KairoGames.exe 的目录添加，并根据 app.info 核对身份。移除库记录不会删除游戏。

用户设置、非 Steam 库和封面缓存位于 %LocalAppData%/KairoGamesToolbox，API Key 使用 Windows 用户加密保存。启动器保持单实例，切换旧版本时由用户选择。

## 开发

使用 global.json 指定的 SDK 和 Windows 桌面构建环境：

```powershell
dotnet build Windows/KairosoftGameToolbox.sln
dotnet run --project Windows/Test/LauncherSmokeTest.csproj
./Scripts/BuildRelease.ps1
```

数字版本和测试版标记统一维护在 Version.props。程序为自包含的 Windows x64 单文件 EXE，交付包位于 .Build/Package。

[维护入口](CONTRIBUTING.md) · [模组接入](Docs/ModDevelopment.md) · [最新变化](CHANGELOG.md) · [历史摘要](Docs/UpdateHistory.md)

采用 [GPL-3.0](LICENSE)，第三方许可见 Mods/Notices。
