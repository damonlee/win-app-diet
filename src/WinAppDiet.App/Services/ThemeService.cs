using System.Windows;
using Wpf.Ui.Appearance;
using Wpf.Ui.Controls;
using WinAppDiet.App.Settings;

namespace WinAppDiet.App.Services;

public sealed class ThemeService
{
    private Window? _watched;

    public ThemeService() => ApplicationThemeManager.Changed += (theme, _) => ApplyConsoleColors(theme);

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

    /// <summary>로그와 레지스트리 패널 색도 바꾼다. Windows 테마를 따라 바뀔 때도 불린다.</summary>
    private static void ApplyConsoleColors(ApplicationTheme theme)
    {
        var name = theme == ApplicationTheme.Light ? "Light" : "Dark";
        var dictionaries = Application.Current.Resources.MergedDictionaries;
        var current = dictionaries.Single(d => d.Source?.OriginalString.Contains("Styles/Console.") == true);
        dictionaries[dictionaries.IndexOf(current)] = new ResourceDictionary
        {
            Source = new Uri($"pack://application:,,,/win-app-diet;component/Styles/Console.{name}.xaml"),
        };
    }
}
