using KairosoftGameToolbox.Core;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using KairosoftGameToolbox.Core.Settings;
using System.Globalization;

namespace KairosoftGameToolbox;

public partial class App : Application
{
    private readonly long startedAt = Environment.TickCount64;
    private readonly ServiceProvider services;
    private EventWaitHandle? activation;

    public App()
    {
        if (Environment.GetCommandLineArgs() is [_, Services.SteamClient.Worker])
            Environment.Exit(Services.SteamClient.RunWorker());

        if (ProductVersion.IsBeta)
        {
            AppDomain.CurrentDomain.UnhandledException += (_, e) =>
                BetaLog.Write("未处理的运行时异常", e.ExceptionObject as Exception);
            UnhandledException += (_, e) => BetaLog.Write("未处理的 WinUI 异常", e.Exception);
            TaskScheduler.UnobservedTaskException += (_, e) => BetaLog.Write("未观察的异步异常", e.Exception);
        }
        CultureInfo.CurrentUICulture = CultureInfo.DefaultThreadCurrentUICulture = CultureInfo.GetCultureInfo("zh-CN");
        try { InitializeComponent(); }
        catch (Exception error)
        {
            BetaLog.Write("应用资源初始化失败", error);
            throw;
        }
        services = new ServiceCollection()
            .AddSingleton<SettingsStore>()
            .AddSingleton<ShellViewModel>()
            .AddSingleton<Core.Games.CatalogService>()
            .AddSingleton<ViewModels.SteamLibrary>()
            .AddSingleton<Services.GameRuntime>()
            .AddSingleton<ViewModels.LibraryViewModel>()
            .AddSingleton<Services.CoverService>()
            .AddSingleton<MainWindow>()
            .BuildServiceProvider();
    }

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        // 查询 Steam 的子进程已在构造函数中分流。主窗口就绪前收到的唤起信号也会保留。
        activation = Services.InstanceSwitch.Acquire();
        if (activation == null)
        {
            Exit();
            return;
        }
        try { Services.StorageSetup.Initialize(); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            BetaLog.Write("数据目录初始化失败", error);
            var errorWindow = new Window
            {
                Title = "开罗游戏工具箱",
                Content = new Microsoft.UI.Xaml.Controls.TextBlock
                {
                    Text = $"无法初始化应用数据，请检查目录权限或关闭占用文件的程序后重试。\n{error.Message}",
                    TextWrapping = TextWrapping.Wrap, Margin = new Thickness(32)
                }
            };
            ActivateWindow(errorWindow);
            return;
        }
        try
        {
            BetaLog.Write($"创建主窗口（初始化耗时 {Environment.TickCount64 - startedAt} ms）");
            var window = services.GetRequiredService<MainWindow>();
            window.Closed += (_, _) => services.Dispose();
            ActivateWindow(window);
            BetaLog.Write("主窗口已激活");
        }
        catch (Exception error)
        {
            BetaLog.Write("主窗口启动失败", error);
            throw;
        }
    }

    private void ActivateWindow(Window window)
    {
        var queue = window.DispatcherQueue;
        var requests = new Services.InstanceSwitch();
        _ = requests.ListenAsync(() => queue.TryEnqueue(() =>
        {
            if (window is MainWindow main) main.ExitToolbox();
            else window.Close();
        }), shortcut => queue.TryEnqueue(() =>
        {
            if (window is MainWindow main) main.LaunchShortcut(shortcut);
        }));
        var wait = ThreadPool.RegisterWaitForSingleObject(activation!, (_, _) =>
            queue.TryEnqueue(() =>
            {
                if (activation == null) return;
                if (window is MainWindow main) { main.ShowToolbox(); return; }
                if (window.AppWindow.Presenter is Microsoft.UI.Windowing.OverlappedPresenter
                    { State: Microsoft.UI.Windowing.OverlappedPresenterState.Minimized } presenter)
                    presenter.Restore();
                window.Activate();
            }), null, Timeout.Infinite, false);
        window.Closed += (_, _) =>
        {
            requests.Dispose();
            wait.Unregister(null);
            activation?.Dispose();
            activation = null;
        };
        window.Activate();
    }
}
