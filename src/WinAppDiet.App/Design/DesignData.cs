using System.Globalization;
using WinAppDiet.App.Localization;
using WinAppDiet.App.Services;
using WinAppDiet.App.Settings;
using WinAppDiet.App.ViewModels;
using WinAppDiet.Core;
using WinAppDiet.Core.Files;
using WinAppDiet.Core.Registry;
using WinAppDiet.Core.Removal;
using WinAppDiet.Core.Scanning;

namespace WinAppDiet.App.Design;

/// <summary>Visual Studio 디자이너에만 보이는 예시. 실제 앱 목록을 읽거나 바꾸지 않으며 배포본에는 빈 클래스만 남는다.</summary>
/// <remarks>XAML이 이 네임스페이스를 가리키므로 클래스 자체는 Release에도 있어야 빌드된다.</remarks>
public static class DesignData
{
#if DEBUG
    private const string Backup = @"C:\Users\me\AppData\Local\win-app-diet\backups\Old Game.reg";
    private static readonly DateTime Time = new(2027, 1, 1, 9, 0, 0);

    public static MainViewModel Main { get; } = CreateMain();

    public static ConfirmRequest Confirm { get; } = new(
        Localizer.Instance.Format("Confirm_RemoveEntry", 1), Localizer.Instance["Confirm_BackupNote"], Localizer.Instance["Action_RemoveEntry"], false,
        [new ConfirmSection(Localizer.Instance["Confirm_Keys"], [@"Old Game: HKEY_LOCAL_MACHINE\SOFTWARE\...\Uninstall\Old Game"])],
        [new Shortcut(@"C:\Users\Public\Desktop\Old Game.lnk", @"D:\Games\Old Game\game.exe", false)]);

    public static IReadOnlyList<BackupInfo> Backups { get; } =
        [new BackupInfo(Backup, Key("Old Game"), "Old Game", Time), new BackupInfo(Backup, Key("Old Tool"), "Old Tool", Time.AddDays(-1))];

    private static MainViewModel CreateMain()
    {
        Localizer.Instance.SetLanguage(AppLanguage.Auto, CultureInfo.CurrentUICulture);
        var model = new MainViewModel(new Service(), new Dialogs(), Localizer.Instance, new AppSettings(), _ => { }, _ => { });
        model.ScanCommand.Execute(null);
        model.Rows[0].IsSelected = true;
        LogEntry[] log =
        [
            new(Time, LogKind.App, "Old Game"),
            new(Time, LogKind.Check, @"D:\Games\Old Game"),
            new(Time, LogKind.Backup, Backup),
            new(Time, LogKind.Delete, @"HKEY_LOCAL_MACHINE\SOFTWARE\...\Uninstall\Old Game"),
            new(Time, LogKind.Error, "Access denied", Failed: true),
        ];
        foreach (var entry in log)
        {
            model.Panel.Lines.Add(entry);
        }

        return model;
    }

    private static AppKey Key(string name) => new(Hive.LocalMachine64, name);

    private static ScannedApp App(string name, string? location, Verdict verdict, Reason reason) =>
        new(new InstalledApp(Key(name), name, location, null, null, ""), verdict, reason);

    private sealed class Service : IAppService
    {
        public string LogFolder => "";

        public Task<ScanResult> ScanAsync(CancellationToken ct) => Task.FromResult(new ScanResult(
            [
                App("Old Game", @"D:\Games\Old Game", Verdict.MissingFiles, Reason.FolderAndUninstallerMissing),
                App("Old Tool", @"D:\Tools\Old Tool", Verdict.MissingFiles, Reason.FolderAndUninstallerMissing),
                App("Broken App", @"C:\Program Files\Broken App", Verdict.Broken, Reason.UninstallerMissing),
                App("Editor", null, Verdict.Normal, Reason.None) with { GuessedFolder = @"C:\Program Files\Editor" },
            ],
            [new UnlistedFolder(@"C:\Program Files\Leftover", @"C:\Program Files\Leftover\a.exe")]));

        public Task<RemovalPlan> PlanAsync(RemovalKind kind, IReadOnlyList<ScannedApp> apps) => Task.FromResult(new RemovalPlan([], [], [], []));

        public Task RunAsync(RemovalRequest request, Action<AppKey, OperationResult?> progress, Action<LogEntry> log, CancellationToken stop) => Task.CompletedTask;

        public Task<IReadOnlyList<BackupInfo>> ListBackupsAsync() => Task.FromResult(Backups);

        public Task RestoreAsync(BackupInfo backup, Action<LogEntry> log) => Task.CompletedTask;

        public Task<string?> ReadRegistryTextAsync(AppKey key) => Task.FromResult<string?>(null);
    }

    private sealed class Dialogs : IDialogs
    {
        public Task<ConfirmResult?> ConfirmAsync(ConfirmRequest request) => Task.FromResult<ConfirmResult?>(null);

        public Task<BackupInfo?> PickBackupAsync(IReadOnlyList<BackupInfo> backups) => Task.FromResult<BackupInfo?>(null);

        public void OpenFolder(string path)
        {
        }

        public void Copy(string text)
        {
        }
    }
#endif
}
