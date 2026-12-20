using KairosoftGameToolbox.Core;
using KairosoftGameToolbox.Core.Games;
using KairosoftGameToolbox.ViewModels;
using System.Diagnostics;
using Windows.System;

namespace KairosoftGameToolbox.Views;

internal enum Operation { Play, Install, Store }
internal sealed record Source(string Name, string? Path, Operation Action, bool Local = false)
{
    public string Key => Local ? Path! : "Steam";
}

internal sealed class GameActions(LibraryViewModel model, Action<string> warn)
{
    public List<Source> Options(LibraryTile tile)
    {
        var id = tile.Game.Appid;
        List<Source> sources = [];
        if (tile.SteamOwned && model.Steam.Installed(id))
            sources.Add(new("Steam 版", model.Steam.InstallDirectory(id), Operation.Play));
        var copies = model.Copies(id).ToArray();
        for (int i = 0; i < copies.Length; i++)
        {
            var path = copies[i].Directory;
            var name = model.CopyName(id, path) ?? (copies.Length == 1 ? "本地游戏" : $"本地游戏 {i + 1}");
            sources.Add(new(name, path, Operation.Play, Local: true));
        }
        if ((tile.SteamOwned || tile.Local) && !model.Steam.Installed(id) && !tile.Game.Release.ComingSoon)
            sources.Add(new("Steam 版", null, Operation.Install));
        if (sources.Count == 0)
            sources.Add(new(tile.Game.Release.ComingSoon ? "即将推出" :
                tile.Section.Length == 0 ? "Steam 商店" : tile.Section, null, Operation.Store));

        return sources;
    }

    public Source? Preferred(uint id, List<Source> versions)
    {
        var key = model.PreferredSource(id);
        return versions.Find(s => string.Equals(s.Key, key, StringComparison.OrdinalIgnoreCase))
            ?? versions.FirstOrDefault();
    }

    public async Task OpenFolderAsync(string path)
    {
        try
        {
            var folder = await Windows.Storage.StorageFolder.GetFolderFromPathAsync(path);
            if (!await Windows.System.Launcher.LaunchFolderAsync(folder)) warn("无法打开游戏目录。");
        }
        catch (Exception ex)
        {
            BetaLog.Write("打开游戏目录失败", ex);
            warn("游戏目录不可用，请刷新游戏库。");
        }
    }

    public async Task OpenStoreAsync(uint id)
    {
        var client = new Uri($"steam://store/{id}");
        try
        {
            var support = await Windows.System.Launcher.QueryUriSupportAsync(client, LaunchQuerySupportType.Uri);
            if (support == LaunchQuerySupportStatus.Available &&
                await Windows.System.Launcher.LaunchUriAsync(client)) return;
        }
        catch (Exception ex) { BetaLog.Write($"Steam 商店协议调用失败 {id}", ex); }

        try
        {
            var web = new Uri($"https://store.steampowered.com/app/{id}/");
            if (await Windows.System.Launcher.LaunchUriAsync(web)) return;
        }
        catch (Exception ex) { BetaLog.Write($"浏览器打开 Steam 商店失败 {id}", ex); }
        warn("无法打开商店页面，请检查 Steam 客户端或默认浏览器。");
    }

    public async Task ExecuteAsync(uint id, Source source, Func<bool> current)
    {
        try
        {
            if (source.Action == Operation.Play)
            {
                if (source.Path == null)
                {
                    warn("尚未获取 Steam 安装目录，请同步游戏库后再试。");
                    return;
                }
                var file = source.Local ? await model.ResolveLaunchFileAsync(new(id, source.Path))
                    : Path.Combine(source.Path, LocalGames.DefaultEntry(id));
                if (!current()) return;
                await model.Runtime.StartAsync(file, async () =>
                {
                    if (!current()) throw new OperationCanceledException();
                    if (source.Local)
                    {
                        var process = Process.Start(new ProcessStartInfo(file)
                        {
                            WorkingDirectory = source.Path, UseShellExecute = false
                        });
                        var pid = process?.Id ?? throw new InvalidOperationException();
                        if (model.IsSteamDirectory(id, source.Path))
                            process.Dispose();
                        else
                            model.Clock.Track(new(id, source.Path), process);
                        return pid;
                    }
                    if (!model.Steam.CurrentSession ||
                        !await Windows.System.Launcher.LaunchUriAsync(new Uri($"steam://run/{id}")))
                        throw new InvalidOperationException();
                    return null;
                });
                return;
            }
            if (source.Action == Operation.Store)
            {
                await OpenStoreAsync(id);
                return;
            }
            if (!model.Steam.CurrentSession)
            {
                warn("请先登录 Steam 并等待游戏库同步后再试。");
                return;
            }
            var uri = new Uri($"steam://install/{id}");
            if (!await Windows.System.Launcher.LaunchUriAsync(uri)) warn("无法打开 Steam 安装界面。");
            else model.Steam.WatchInstall(id);
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            BetaLog.Write($"游戏操作失败 {id}", ex);
            warn(source.Local ? "无法启动本地游戏，请检查游戏文件并重新扫描。" : "操作失败，请检查 Steam 客户端。");
        }
    }
}
