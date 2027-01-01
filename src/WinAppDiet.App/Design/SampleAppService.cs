#if DEBUG
using WinAppDiet.App.Services;
using WinAppDiet.Core;
using WinAppDiet.Core.Files;
using WinAppDiet.Core.Registry;
using WinAppDiet.Core.Removal;
using WinAppDiet.Core.Scanning;

namespace WinAppDiet.App.Design;

/// <summary>가짜 앱 목록. 메모리에서만 바뀌고 레지스트리와 파일은 읽지도 쓰지도 않는다.</summary>
/// <param name="step">로그 한 줄 사이의 시간. 진행 상태가 눈에 보이게 한다.</param>
public sealed class SampleAppService(TimeSpan step) : IAppService
{
    private const string InUseName = "Running App";

    private readonly List<BackupInfo> _backups = [];
    private readonly HashSet<AppKey> _removed = [];

    private readonly ScannedApp[] _apps =
    [
        App("Old Game", @"D:\Games\Old Game", Verdict.MissingFiles, Reason.FolderAndUninstallerMissing),
        App("Old Tool", @"D:\Tools\Old Tool", Verdict.MissingFiles, Reason.FolderAndUninstallerMissing),
        App("Broken App", @"C:\Program Files\Broken App", Verdict.Broken, Reason.UninstallerMissing),
        App(InUseName, @"C:\Program Files\Running App", Verdict.Broken, Reason.UninstallerMissing),
        App("Editor", null, Verdict.Normal, Reason.None) with { GuessedFolder = @"C:\Program Files\Editor" },
        App("Photo Viewer", @"C:\Program Files\Photo Viewer", Verdict.Normal, Reason.None),
        App("USB Tool", @"E:\USB Tool", Verdict.Unknown, Reason.DriveUnavailable),
    ];

    public string LogFolder => "";

    public Task<ScanResult> ScanAsync(CancellationToken ct) => Task.FromResult(new ScanResult(
        [.. _apps.Where(a => !_removed.Contains(a.App.Key))],
        [new UnlistedFolder(@"C:\Program Files\Leftover", @"C:\Program Files\Leftover\a.exe")]));

    public Task<RemovalPlan> PlanAsync(RemovalKind kind, IReadOnlyList<ScannedApp> apps) => Task.FromResult(
        kind == RemovalKind.Uninstall
            ? new RemovalPlan([], [], [], [.. apps.Select(a => $"{a.App.DisplayName}: {a.App.UninstallString}")])
            : new RemovalPlan(
                [.. apps.Select(a => $"{a.App.DisplayName}: {RegFile.FullPath(a.App.Key)}")],
                kind == RemovalKind.ForceRemove ? [.. apps.Select(a => a.App.InstallLocation).OfType<string>()] : [],
                kind == RemovalKind.RemoveEntry
                    ? [.. apps.Select(a => new Shortcut($@"C:\Users\Public\Desktop\{a.App.DisplayName}.lnk", $@"{a.App.InstallLocation}\a.exe", false))]
                    : [],
                []));

    public async Task RunAsync(RemovalRequest request, Action<AppKey, OperationResult?> progress, Action<LogEntry> log, CancellationToken stop)
    {
        foreach (var app in request.Apps.Select(a => a.App))
        {
            if (stop.IsCancellationRequested)
            {
                progress(app.Key, new OperationResult(Outcome.Cancelled));
                continue;
            }

            progress(app.Key, null);
            await WriteAsync(log, LogKind.App, app.DisplayName);
            await WriteAsync(log, LogKind.Check, app.InstallLocation ?? app.UninstallString ?? "");
            if (app.DisplayName == InUseName)
            {
                await WriteAsync(log, LogKind.Error, "a.exe", failed: true);
                progress(app.Key, new OperationResult(Outcome.InUse, "a.exe"));
                continue;
            }

            var backup = new BackupInfo($@"C:\Sample\{app.DisplayName}.reg", app.Key, app.DisplayName, DateTime.Now);
            await WriteAsync(log, LogKind.Backup, backup.Path);
            await WriteAsync(log, LogKind.Delete, RegFile.FullPath(app.Key));
            await WriteAsync(log, LogKind.Verify, RegFile.FullPath(app.Key));
            _backups.Insert(0, backup);
            _removed.Add(app.Key);
            progress(app.Key, new OperationResult(Outcome.Removed));
        }
    }

    public Task<IReadOnlyList<BackupInfo>> ListBackupsAsync() => Task.FromResult<IReadOnlyList<BackupInfo>>([.. _backups]);

    public async Task RestoreAsync(BackupInfo backup, Action<LogEntry> log)
    {
        await WriteAsync(log, LogKind.Restore, backup.Path);
        await WriteAsync(log, LogKind.Verify, RegFile.FullPath(backup.Key));
        _removed.Remove(backup.Key);
    }

    public Task<string?> ReadRegistryTextAsync(AppKey key) => Task.FromResult<string?>(
        $"Windows Registry Editor Version 5.00\r\n\r\n[{RegFile.FullPath(key)}]\r\n\"DisplayName\"=\"{key.Name}\"\r\n");

    private async Task WriteAsync(Action<LogEntry> log, LogKind kind, string detail, bool failed = false)
    {
        log(new LogEntry(DateTime.Now, kind, detail, failed));
        await Task.Delay(step);
    }

    private static ScannedApp App(string name, string? location, Verdict verdict, Reason reason) => new(
        new InstalledApp(new AppKey(Hive.LocalMachine64, name), name, location, $"\"{location ?? $@"C:\Program Files\{name}"}\\uninstall.exe\"", null, ""),
        verdict, reason);
}
#endif
