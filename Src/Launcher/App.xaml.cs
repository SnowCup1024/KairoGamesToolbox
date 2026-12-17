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
        CultureInfo.CurrentUICulture = CultureInfo.DefaultThreadCurrentUICulture = CultureInfo.GetCultureInfo("zh-CN");
        InitializeComponent();
        services = new ServiceCollection()
            .AddSingleton<SettingsStore>()
            .AddSingleton<ShellViewModel>()
            .AddSingleton<Core.Games.CatalogService>()
            .AddSingleton<ViewModels.LibraryViewModel>()
            .AddSingleton<Services.CoverService>()
            .AddSingleton<MainWindow>()
            .BuildServiceProvider();
    }

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        var window = services.GetRequiredService<MainWindow>();
        window.Closed += (_, _) => services.Dispose();
        window.Activate();
    }
}
