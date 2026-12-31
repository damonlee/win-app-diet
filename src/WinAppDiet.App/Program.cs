using System.Globalization;
using System.Runtime.CompilerServices;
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
    private const string SampleArgument = "--sample";
    private const int Crashed = 1, HelperFailed = 2;

    private static readonly string Data =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "win-app-diet");

    private static readonly string Logs = Path.Combine(Data, "logs");

    [STAThread]
    public static int Main(string[] args)
    {
        if (args is [HelperProcess.Argument, ..])
        {
            return args is [_, var pipe, var user] ? RunHelper(pipe, user) : HelperFailed;
        }

        Localizer.Instance.SetLanguage(AppLanguage.Auto, CultureInfo.CurrentUICulture);
        AppDomain.CurrentDomain.UnhandledException += (_, e) => CrashReport.Show(Logs, (Exception)e.ExceptionObject);
        TaskScheduler.UnobservedTaskException += (_, e) => CrashReport.Write(Logs, e.Exception);
        try
        {
            return RunApp(isSample: args is [SampleArgument]);
        }
        catch (Exception e)
        {
            CrashReport.Show(Logs, e);
            return Crashed;
        }
    }

    // WPF를 쓰는 코드를 분리한다. 그래야 WPF를 읽지 못한 오류도 Main에서 잡히고, 관리자 도우미는 WPF를 읽지 않는다.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static int RunApp(bool isSample)
    {
#if !DEBUG
        if (isSample)
        {
            // 예시인 줄 알고 실제 앱을 지우지 않게 한다.
            throw new InvalidOperationException("Sample data is available only in Debug builds.");
        }
#endif
        var app = new App();
        app.InitializeComponent();
        using var services = ConfigureServices(isSample);
        // 창이 뜬 뒤에 바꾸면 잠깐 다른 색으로 깜박인다.
        services.GetRequiredService<ThemeService>().Apply(services.GetRequiredService<AppSettings>().Theme);
        var window = services.GetRequiredService<MainWindow>();
        if (isSample)
        {
            window.Title = window.Caption.Title = "win-app-diet [SAMPLE]";
        }

        return app.Run(window);
    }

    private static ServiceProvider ConfigureServices(bool isSample)
    {
        var settingsPath = Path.Combine(Data, "settings.json");
        var settings = isSample ? new AppSettings() : AppSettings.Load(settingsPath);
        Localizer.Instance.SetLanguage(settings.Language, CultureInfo.CurrentUICulture);
        return new ServiceCollection()
            .AddSingleton(settings)
            .AddSingleton(Localizer.Instance)
            .AddSingleton<Action<AppSettings>>(s =>
            {
                if (!isSample)
                {
                    TrySave(s, settingsPath);
                }
            })
            .AddSingleton<ThemeService>()
            .AddSingleton<Action<AppTheme>>(p => p.GetRequiredService<ThemeService>().Apply)
            .AddSingleton<IDialogs, WindowDialogs>()
            .AddSingleton(_ => CreateAppService(isSample))
            .AddSingleton<MainViewModel>()
            .AddSingleton<MainWindow>()
            .BuildServiceProvider();
    }

    private static IAppService CreateAppService(bool isSample)
    {
#if DEBUG
        if (isSample)
        {
            return new Design.SampleAppService(TimeSpan.FromMilliseconds(250));
        }
#endif
        return new WindowsAppService(Data);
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
