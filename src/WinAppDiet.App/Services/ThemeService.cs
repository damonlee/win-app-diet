using System.Windows;
using Wpf.Ui.Appearance;
using Wpf.Ui.Controls;
using WinAppDiet.App.Settings;

namespace WinAppDiet.App.Services;

public sealed class ThemeService
{
    private Window? _watched;

    /// <summary>Auto면 앱을 켜 둔 채 Windows 테마를 바꿔도 따라간다.</summary>
    public void Apply(AppTheme theme)
    {
        if (_watched is not null)
        {
            SystemThemeWatcher.UnWatch(_watched);
            _watched = null;
        }

        if (theme != AppTheme.Auto)
        {
            ApplicationThemeManager.Apply(theme == AppTheme.Light ? ApplicationTheme.Light : ApplicationTheme.Dark, WindowBackdropType.None);
            return;
        }

        // ApplySystemTheme은 반투명 배경을 켜므로 테마만 읽어 직접 적용한다.
        SystemThemeManager.UpdateSystemThemeCache();
        var systemIsDark = SystemThemeManager.GetCachedSystemTheme() is SystemTheme.Dark or SystemTheme.CapturedMotion or SystemTheme.Glow;
        ApplicationThemeManager.Apply(
            SystemThemeManager.HighContrast ? ApplicationTheme.HighContrast : systemIsDark ? ApplicationTheme.Dark : ApplicationTheme.Light,
            WindowBackdropType.None);
        if (Application.Current.MainWindow is { IsLoaded: true } window)
        {
            SystemThemeWatcher.Watch(window, WindowBackdropType.None);
            _watched = window;
        }
    }
}
