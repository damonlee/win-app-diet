using CommunityToolkit.Mvvm.ComponentModel;
using WinAppDiet.App.Localization;

namespace WinAppDiet.App.ViewModels;

public enum AppTab { Missing, Broken, Unlisted, All }

public sealed partial class AppTabViewModel(AppTab tab, Localizer text) : ObservableObject
{
    [ObservableProperty]
    private int _count;

    public AppTab Tab => tab;

    public string Title => text[$"Tab_{tab}"];

    public void Refresh() => OnPropertyChanged(nameof(Title));
}
