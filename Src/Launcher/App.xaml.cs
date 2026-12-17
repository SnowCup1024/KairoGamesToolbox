using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using KairosoftGameToolbox.Core.Settings;
using System.Globalization;

namespace KairosoftGameToolbox;

public partial class App : Application
{
    private readonly ServiceProvider services;

    public App()
    {
        if (Environment.GetCommandLineArgs() is [_, Services.SteamClient.Worker])
            Environment.Exit(Services.SteamClient.RunWorker());

        CultureInfo.CurrentUICulture = CultureInfo.DefaultThreadCurrentUICulture = CultureInfo.GetCultureInfo("zh-CN");
        InitializeComponent();
        services = new ServiceCollection()
            .AddSingleton<SettingsStore>()
            .AddSingleton<ShellViewModel>()
            .AddSingleton<Core.Games.CatalogService>()
            .AddSingleton<ViewModels.SteamLibrary>()
            .AddSingleton<ViewModels.LibraryViewModel>()
            .AddSingleton<Services.CoverService>()
            .AddSingleton<MainWindow>()
            .BuildServiceProvider();
    }

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        try { Services.StorageSetup.Initialize(); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            var errorWindow = new Window
            {
                Title = "开罗游戏工具箱",
                Content = new Microsoft.UI.Xaml.Controls.TextBlock
                {
                    Text = $"无法初始化应用数据，请检查目录权限或关闭占用文件的程序后重试。\n{error.Message}",
                    TextWrapping = TextWrapping.Wrap, Margin = new Thickness(32)
                }
            };
            errorWindow.Activate();
            return;
        }
        var window = services.GetRequiredService<MainWindow>();
        window.Closed += (_, _) => services.Dispose();
        window.Activate();
    }
}
