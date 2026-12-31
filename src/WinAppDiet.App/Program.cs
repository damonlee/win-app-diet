using System.Globalization;
using Microsoft.Extensions.DependencyInjection;
using WinAppDiet.App.Localization;
using WinAppDiet.App.Services;
using WinAppDiet.App.Settings;
using WinAppDiet.App.ViewModels;
using WinAppDiet.Core;
using WinAppDiet.Core.Privileged;

namespace WinAppDiet.App;

public static class Program
{
    private const int HelperFailed = 2;

    [STAThread]
    public static int Main(string[] args)
    {
        if (args is [HelperProcess.Argument, ..])
        {
            return args is [_, var pipe, var user] ? RunHelper(pipe, user) : HelperFailed;
        }

        var app = new App();
        app.InitializeComponent();
        using var services = ConfigureServices();
        // 창이 뜬 뒤에 바꾸면 잠깐 다른 색으로 깜박인다.
        services.GetRequiredService<ThemeService>().Apply(services.GetRequiredService<AppSettings>().Theme);
        return app.Run(services.GetRequiredService<MainWindow>());
    }

    private static ServiceProvider ConfigureServices()
    {
        var data = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "win-app-diet");
        var settingsPath = Path.Combine(data, "settings.json");
        var settings = AppSettings.Load(settingsPath);
        Localizer.Instance.SetLanguage(settings.Language, CultureInfo.CurrentUICulture);
        return new ServiceCollection()
            .AddSingleton(settings)
            .AddSingleton(Localizer.Instance)
            .AddSingleton<Action<AppSettings>>(s => TrySave(s, settingsPath))
            .AddSingleton<ThemeService>()
            .AddSingleton<Action<AppTheme>>(p => p.GetRequiredService<ThemeService>().Apply)
            .AddSingleton<IDialogs, WindowDialogs>()
            .AddSingleton<IAppService>(_ => new WindowsAppService(data))
            .AddSingleton<MainViewModel>()
            .AddSingleton<MainWindow>()
            .BuildServiceProvider();
    }

    private static void TrySave(AppSettings settings, string path)
    {
        try
        {
            settings.Save(path);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // 설정을 저장하지 못해도 앱은 계속 쓸 수 있어야 한다.
        }
    }

    private static int RunHelper(string pipe, string user)
    {
        try
        {
            HelperProcess.RunAsync(pipe, user, new WindowsAdapters().Local, CancellationToken.None).GetAwaiter().GetResult();
            return 0;
        }
        catch (Exception e) when (e is IOException or TimeoutException or UnauthorizedAccessException)
        {
            return HelperFailed;
        }
    }
}
