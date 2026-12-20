using KairosoftGameToolbox.Core;
using KairosoftGameToolbox.Services;
using Microsoft.UI.Xaml;

namespace KairosoftGameToolbox.Views;

public sealed partial class GameDetailsPage
{
    private uint modGame;
    private bool modBusy, checking, canInstall, hasMod;
    private CancellationTokenSource? modRequest;
    private GameMod.Release? latest;

    private void UpdateModButtons()
    {
        if (modGame != GameMod.Id) return;
        bool idle = !modBusy && !checking && !requesting &&
            selected is { Action: Operation.Play, Path: { } path } && model.Runtime.Status(path) == null;
        InstallMod.IsEnabled = idle && (canInstall || latest == null);
        RemoveMod.IsEnabled = idle && hasMod;
        RemoveMod.Visibility = Show(hasMod);
    }

    private async void RefreshMod()
    {
        modRequest?.Cancel();
        ModPanel.Visibility = Show(modGame == GameMod.Id);
        ModBadge.Text = "暂未开放";
        if (modGame != GameMod.Id || modBusy) return;
        hasMod = checking = canInstall = false;
        latest = null;
        ModProgress.Visibility = Visibility.Collapsed;
        ModProgress.IsIndeterminate = false;
        InstallMod.Content = "安装模组";
        ModSource.Text = selected?.Name ?? "未选择副本";
        if (selected is not { Action: Operation.Play, Path: { } path })
        {
            ModBadge.Text = "未安装游戏";
            ModState.Text = "请先安装游戏，或在启动卡片中选择已安装的副本。";
            UpdateModButtons();
            return;
        }
        using var request = modRequest = new CancellationTokenSource();
        checking = true;
        UpdateModButtons();
        ModBadge.Text = "检查中";
        ModState.Text = "正在检查此副本及最新模组…";
        try
        {
            var version = GameMod.Installed(path);
            hasMod = version != null;
            ModBadge.Text = version == null ? "未安装" : $"v{version}";
            var release = await GameMod.LatestAsync(request.Token);
            if (request.IsCancellationRequested) return;
            canInstall = version == null || GameMod.Newer(release.Version, version);
            latest = release;
            InstallMod.Content = version == null ? "安装模组" : canInstall ? "更新模组" : "已是最新版本";
            ModState.Text = canInstall ? $"可用版本  {release.Version}  ·  需在设置中下载共用依赖" :
                "游戏内开关面板，支持拖动、主题色、缩放和不透明度。";
        }
        catch (Exception error) when (!request.IsCancellationRequested)
        {
            BetaLog.Write("检查海洋盛宴模组失败", error);
            InstallMod.Content = "重新检查";
            ModBadge.Text = hasMod ? ModBadge.Text : "检查失败";
            ModState.Text = error is InvalidDataException && hasMod ? "本地版本信息无效，请卸载后重新安装。" :
                "无法确认最新版本，请检查网络和目录权限。已安装的面板可离线使用。";
        }
        catch (Exception) when (request.IsCancellationRequested) { }
        finally
        {
            if (modRequest == request)
            {
                modRequest = null;
                checking = false;
                UpdateModButtons();
            }
        }
    }

    private async void ChangeMod(object sender, RoutedEventArgs args)
    {
        if (modBusy || checking || modGame != GameMod.Id ||
            selected is not { Action: Operation.Play, Path: { } path } target) return;
        bool remove = ReferenceEquals(sender, RemoveMod);
        if (!remove && latest == null) { RefreshMod(); return; }
        modBusy = true;
        SourceList.IsHitTestVisible = false;
        UpdateAction();
        ModState.Text = remove ? "正在卸载面板，保留共用运行环境和设置…" : "正在检查共用依赖…";
        ModProgress.Visibility = Visibility.Visible;
        ModProgress.IsIndeterminate = true;
        using var request = modRequest = new CancellationTokenSource();
        try
        {
            if (target.Local) await model.ResolveLaunchFileAsync(new(GameMod.Id, path));
            if (!remove && !await ModDependency.AvailableAsync())
            {
                warn("请先在设置 → 模组管理中下载共用依赖。");
                return;
            }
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
                var current = await GameMod.LatestAsync(request.Token);
                await Task.Run(() => GameMod.InstallAsync(path, current, request.Token));
            }
        }
        catch (OperationCanceledException) when (request.IsCancellationRequested) { }
        catch (Exception error)
        {
            BetaLog.Write("管理海洋盛宴模组失败", error);
            warn(error is InvalidDataException or IOException ? error.Message : "操作失败，请检查网络和游戏目录写入权限。");
        }
        finally
        {
            modRequest = null;
            modBusy = false;
            SourceList.IsHitTestVisible = true;
            if (IsLoaded) { RefreshMod(); UpdateAction(); }
        }
    }
}
