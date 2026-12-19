using CommunityToolkit.Mvvm.ComponentModel;
using KairosoftGameToolbox.Core.Settings;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace KairosoftGameToolbox;

public sealed class ShellViewModel : ObservableObject
{
    public event Action<string, InfoBarSeverity>? Notification;
    public void Notify(string message, InfoBarSeverity severity = InfoBarSeverity.Success) =>
        Notification?.Invoke(message, severity);

    private readonly SettingsStore store;
    private ElementTheme theme;
    private string backdrop;
    private bool rememberWindow;
    private bool minimizeOnPlay;
    private bool minimizeToTray, closeToMinimize;
    private bool resetBoundsPending;
    private bool saveFailed;

    public ShellViewModel(SettingsStore store)
    {
        this.store = store;
        var saved = store.Load();
        theme = saved.Theme switch { "Light" => ElementTheme.Light, "Dark" => ElementTheme.Dark, _ => ElementTheme.Default };
        backdrop = saved.Backdrop;
        rememberWindow = saved.RememberWindow;
        minimizeOnPlay = saved.MinimizeOnPlay;
        minimizeToTray = saved.MinimizeToTray;
        closeToMinimize = saved.CloseToMinimize;
        Bounds = rememberWindow ? saved.Bounds : null;
    }

    public ElementTheme Theme
    {
        get => theme;
        set { if (SetProperty(ref theme, value)) Save(); }
    }

    public string Backdrop
    {
        get => backdrop;
        set { if (SetProperty(ref backdrop, value)) Save(); }
    }

    public bool RememberWindow
    {
        get => rememberWindow;
        set
        {
            if (!SetProperty(ref rememberWindow, value)) return;
            resetBoundsPending = false;
            Save();
        }
    }

    public bool MinimizeOnPlay
    {
        get => minimizeOnPlay;
        set { if (SetProperty(ref minimizeOnPlay, value)) Save(); }
    }

    public bool MinimizeToTray
    {
        get => minimizeToTray;
        set { if (SetProperty(ref minimizeToTray, value)) Save(); }
    }

    public bool CloseToMinimize
    {
        get => closeToMinimize;
        set { if (SetProperty(ref closeToMinimize, value)) Save(); }
    }

    public WindowBounds? Bounds
    {
        get => resetBoundsPending ? null : field;
        set;
    }
    public bool SaveFailed
    {
        get => saveFailed;
        private set => SetProperty(ref saveFailed, value);
    }

    public void ResetAppearance()
    {
        // 重置后仍会收到窗口移动事件，关闭时不能把新位置写回下次启动配置。
        resetBoundsPending = true;
        Bounds = null;
        SetProperty(ref theme, ElementTheme.Default, nameof(Theme));
        SetProperty(ref backdrop, "Recommended", nameof(Backdrop));
        SetProperty(ref rememberWindow, true, nameof(RememberWindow));
        SetProperty(ref minimizeOnPlay, true, nameof(MinimizeOnPlay));
        SetProperty(ref minimizeToTray, true, nameof(MinimizeToTray));
        SetProperty(ref closeToMinimize, false, nameof(CloseToMinimize));
        Save();
    }

    public void Save() => SaveFailed = !store.Save(new(Theme.ToString(), RememberWindow, RememberWindow ? Bounds : null,
        Backdrop, MinimizeOnPlay, MinimizeToTray, CloseToMinimize));
}
