using CommunityToolkit.Mvvm.ComponentModel;
using Microsoft.UI.Xaml;

namespace KairosoftGameToolbox;

public sealed class ShellViewModel : ObservableObject
{
    private ElementTheme theme;

    public ElementTheme Theme
    {
        get => theme;
        set => SetProperty(ref theme, value);
    }
}
