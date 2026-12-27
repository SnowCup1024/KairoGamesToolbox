using KairosoftGameToolbox.Core;
using KairosoftGameToolbox.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace KairosoftGameToolbox.Views;

public sealed partial class GameDetailsPage
{
    private uint modGame;
    private string? offeredVersion;
    private bool modBusy, checking, canInstall, hasMod;
    private CancellationTokenSource? modRequest;
    private void UpdateModButtons()
    {
        CheckMod.IsEnabled = !checking && !modBusy;
        bool idle = CheckMod.IsEnabled && !requesting &&
            selected is { Action: Operation.Play, Path: { } path } && model.Runtime.Status(path) == null;
        InstallMod.Visibility = Show(canInstall);
        ModInstalledButton.Visibility = Show(hasMod && !canInstall);
        bool checkOnly = !hasMod && !canInstall;
        Grid.SetColumn(CheckMod, checkOnly ? 0 : 1);
        Grid.SetColumnSpan(CheckMod, checkOnly ? 3 : 1);
        InstallMod.IsEnabled = idle && canInstall;
        RemoveMod.IsEnabled = idle && hasMod;
        RemoveMod.Visibility = Show(hasMod);
    }

    private void CheckModClick(object sender, RoutedEventArgs args) => RefreshMod(true);

    private async void RefreshMod(bool manual = false)
    {
        modRequest?.Cancel();
        if (modBusy) return;
        using var request = modRequest = new CancellationTokenSource();
        checking = true;
        hasMod = canInstall = false;
        offeredVersion = null;
        ModSource.Text = selected?.Name ?? "未选择副本";
        ModProgress.Visibility = Visibility.Visible;
        ModProgress.IsIndeterminate = true;
        ModBadge.Text = "检查中";
        CheckMod.Content = "检查中…";
        ModTestBadge.Visibility = Visibility.Collapsed;
        ModState.Text = "";
        ModState.Visibility = Visibility.Collapsed;
        UpdateModButtons();
        string stamp = manual ? $"上次检查 {DateTime.Now:HH:mm:ss} · " : "";
        try
        {
            var path = selected is { Action: Operation.Play } ? selected.Path : null;
            string? version = null;
            string? localIssue = null;
            if (path != null)
            {
                try
                {
                    if (GameMod.Installed(path) is { } installed)
                    {
                        var updated = File.GetCreationTime(installed.File);
                        ModInstalledInfo.Text = $"v{installed.Version} · 更新于 {updated:yyyy-MM-dd HH:mm}";
                        version = installed.Version;
                        hasMod = true;
                    }
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException)
                {
                    BetaLog.Write("读取本地模组失败", e);
                    localIssue = e is DirectoryNotFoundException ? "找不到游戏目录，请重新扫描。" :
                        "无法读取本地模组，请检查目录权限、链接或文件冲突。";
                }
            }
            var release = await GameMod.LatestAsync(modGame, request.Token, manual);
            if (request.IsCancellationRequested) return;
            ModBadge.Text = version != null ? $"v{version}" : release == null ? "暂无可用模组" :
                path == null ? "未安装游戏" : localIssue != null ? "目录异常" : "未安装";
            CheckMod.Content = "检查更新";
            if (release == null)
            {
                if (hasMod) ModState.Text = stamp + "暂无可用模组";
                else if (manual) CheckMod.Content = $"检查更新（上次检查 {DateTime.Now:HH:mm:ss}）";
                return;
            }
            ModTestBadge.Visibility = Visibility.Visible;
            if (localIssue != null || path == null)
            {
                ModState.Text = stamp + $"可用版本 {release.Version} · " + (localIssue ?? "请选择已安装的游戏副本。");
                return;
            }
            offeredVersion = release.Version;
            canInstall = version == null || GameMod.Newer(release.Version, version);
            InstallMod.Content = hasMod ? "更新模组" : "安装模组";
            ModState.Text = stamp + (canInstall ? $"可用版本 {release.Version} · 需在设置中下载共用依赖" :
                "已是最新版本。");
        }
        catch (Exception error) when (!request.IsCancellationRequested)
        {
            string reason = error switch
            {
                HttpRequestException { StatusCode: { } code } => $"GitHub 返回 HTTP {(int)code}",
                OperationCanceledException => "连接 GitHub 超时",
                InvalidDataException or System.Text.Json.JsonException => "模组版本信息无效",
                _ => "无法连接 GitHub，请检查网络"
            };
            BetaLog.Write($"检查游戏模组失败 · {reason}", error);
            ModTestBadge.Visibility = Visibility.Collapsed;
            CheckMod.Content = "重新检查";
            ModBadge.Text = "检查失败";
            ModState.Text = stamp + reason + (hasMod ? "。已安装版本可离线使用。" : "。");
            if (manual) warn($"模组检查失败，{reason}。");
        }
        catch (Exception) when (request.IsCancellationRequested) { }
        finally
        {
            if (modRequest == request)
            {
                modRequest = null;
                checking = false;
                ModState.Visibility = Show(ModState.Text.Length > 0);
                ModProgress.IsIndeterminate = false;
                ModProgress.Visibility = Visibility.Collapsed;
                UpdateModButtons();
            }
        }
    }

    private async void ChangeMod(object sender, RoutedEventArgs args)
    {
        if (modBusy || checking ||
            selected is not { Action: Operation.Play, Path: { } path } target) return;
        bool remove = ReferenceEquals(sender, RemoveMod);
        if (!remove && !canInstall) return;
        var id = modGame;
        modBusy = true;
        SourceList.IsHitTestVisible = false;
        UpdateAction();
        ModState.Visibility = Visibility.Visible;
        ModState.Text = remove ? "正在卸载模组，保留共用运行环境和设置…" : "正在检查共用依赖…";
        ModProgress.Visibility = Visibility.Visible;
        ModProgress.IsIndeterminate = true;
        using var request = modRequest = new CancellationTokenSource();
        try
        {
            if (target.Local) await model.ResolveLaunchFileAsync(new(id, path));
            await model.Runtime.RefreshAsync();
            request.Token.ThrowIfCancellationRequested();
            if (target != selected || model.Runtime.Status(path) != null)
            {
                warn("请选择已退出游戏的副本。");
                return;
            }
            if (remove) await Task.Run(() => GameMod.Remove(path));
            else
            {
                ModState.Text = "正在下载并校验模组，随后安装到当前副本…";
                var current = await GameMod.LatestAsync(id, request.Token, manual: true)
                    ?? throw new InvalidDataException("暂无可用模组。");
                if (offeredVersion != null && GameMod.Newer(offeredVersion, current.Version))
                    throw new InvalidDataException("服务器返回了较旧的模组版本，请稍后重新检查。");
                if (!await current.Framework.AvailableAsync())
                {
                    warn($"请先在设置 → 模组管理中下载 {current.Framework.Runtime} 共用依赖。");
                    return;
                }
                await Task.Run(() => GameMod.InstallAsync(path, id, current, request.Token));
            }
        }
        catch (OperationCanceledException) when (request.IsCancellationRequested) { }
        catch (Exception error)
        {
            BetaLog.Write("管理游戏模组失败", error);
            warn(error is InvalidDataException or IOException ? error.Message : "操作失败，请检查网络和游戏目录写入权限。");
        }
        finally
        {
            modRequest = null;
            modBusy = false;
            SourceList.IsHitTestVisible = true;
            if (IsLoaded && modGame != 0) { RefreshMod(); UpdateAction(); }
        }
    }
}
