using WinAppDiet.Core;
using WinAppDiet.Core.Files;
using WinAppDiet.Core.Msi;
using WinAppDiet.Core.Privileged;
using WinAppDiet.Core.Registry;
using WinAppDiet.Core.Removal;
using WinAppDiet.Core.Scanning;

namespace WinAppDiet.App.Services;

/// <summary>실제 Windows 부품으로 Core를 조립한다. 모든 작업은 UI 스레드 밖에서 돈다.</summary>
public sealed class WindowsAppService : IAppService
{
    private readonly WindowsAdapters _windows = new();
    private readonly AttemptStore _attempts;
    private readonly BackupStore _backups;
    private readonly AppClassifier _classifier;

    public WindowsAppService(string dataFolder)
    {
        _attempts = new AttemptStore(Path.Combine(dataFolder, "attempts.json"));
        _backups = new BackupStore(Path.Combine(dataFolder, "backups"));
        _classifier = new AppClassifier(_windows.Files, new WindowsMsiCatalog(), _attempts);
        LogFolder = Path.Combine(dataFolder, "logs");
    }

    public string LogFolder { get; }

    public Task<ScanResult> ScanAsync(CancellationToken ct) => Task.Run(async () =>
    {
        var apps = await new AppScanner(_windows.Registry, _classifier, _attempts).ScanAsync(ct);
        var all = _windows.Registry.ReadAllApps();
        var unlisted = new UnlistedFinder(_windows.Files, UnlistedFinder.DefaultRoots()).Find(all);
        var guessed = new FolderGuesser(_windows.Files, FolderGuard.SystemFolders()).Guess(all);
        return new ScanResult([.. apps.Select(a => a with { GuessedFolder = guessed.GetValueOrDefault(a.App.Key) })], unlisted);
    }, ct);

    public Task<RemovalPlan> PlanAsync(RemovalKind kind, IReadOnlyList<ScannedApp> apps) => Task.Run(() =>
    {
        if (kind == RemovalKind.Uninstall)
        {
            return new RemovalPlan([], [], [], [.. apps.Select(a => $"{a.App.DisplayName}: {a.App.UninstallString}")]);
        }

        var all = _windows.Registry.ReadAllApps();
        var folders = kind == RemovalKind.ForceRemove
            ? apps.Where(a => _windows.Guard.Check(a.App, all) == GuardResult.Allowed
                && _windows.Files.GetState(a.App.InstallLocation!) != PathState.Missing).Select(a => a.App.InstallLocation!)
            : [];
        var finder = _windows.CreateBatchShortcutFinder();
        var shortcuts = kind == RemovalKind.RemoveEntry ? apps.SelectMany(a => finder.FindBroken(a.App, all)) : [];
        return new RemovalPlan(
            [.. apps.Select(a => $"{a.App.DisplayName}: {RegFile.FullPath(a.App.Key)}")], [.. folders], [.. shortcuts], []);
    });

    public Task RunAsync(RemovalRequest request, Action<AppKey, OperationResult?> progress, Action<LogEntry> log, CancellationToken stop) =>
        Task.Run(async () =>
        {
            using var file = new FileOperationLog(LogFolder, log);
            await using var elevated = new ElevatedPrivilegedActions(HelperProcess.LaunchAsync);
            var services = new RemovalServices(
                _windows.Registry, _windows.Files, _classifier, _attempts, _backups, _windows.Guard, _windows.CreateBatchShortcutFinder(),
                new WindowsProcessInspector(), new RoutingPrivilegedActions(_windows.Local, elevated));
            IRemovalOperation operation = request.Kind switch
            {
                RemovalKind.RemoveEntry => new RemoveEntryOperation(services, request.Shortcuts),
                RemovalKind.ForceRemove => new ForceRemoveOperation(services, request.Folders),
                RemovalKind.ForceRemoveEntryOnly => new ForceRemoveOperation(services, request.Folders, entryOnly: true),
                RemovalKind.Uninstall => new RunUninstallerOperation(services, RunUninstallerOperation.StartProcessAsync),
                _ => throw new ArgumentOutOfRangeException(nameof(request)),
            };
            var runner = new RemovalRunner();
            runner.Progress += progress;
            await runner.RunAsync(request.Apps, operation, file, stop);
        }, CancellationToken.None);

    public Task<IReadOnlyList<BackupInfo>> ListBackupsAsync() => Task.Run(_backups.List);

    public Task RestoreAsync(BackupInfo backup, Action<LogEntry> log) => Task.Run(async () =>
    {
        using var file = new FileOperationLog(LogFolder, log);
        var (key, node) = _backups.Load(backup.Path);
        file.Write(LogKind.Restore, backup.Path);
        try
        {
            await using var elevated = new ElevatedPrivilegedActions(HelperProcess.LaunchAsync);
            await new RoutingPrivilegedActions(_windows.Local, elevated).RestoreAsync(RegFile.Write(key, node), CancellationToken.None);
        }
        catch (Exception e)
        {
            file.Write(LogKind.Error, e.Message, failed: true);
            throw;
        }

        var restored = _windows.Registry.Read(key)?.ComputeFingerprint() == node.ComputeFingerprint();
        file.Write(LogKind.Verify, RegFile.FullPath(key), failed: !restored);
        if (!restored)
        {
            throw new IOException("The restored entry does not match the backup.");
        }
    });

    public Task<string?> ReadRegistryTextAsync(AppKey key) => Task.Run(() =>
    {
        if (_windows.Registry.Read(key) is { } node)
        {
            return RegFile.Write(key, node);
        }

        return _backups.List().FirstOrDefault(b => b.Key == key) is { } backup ? File.ReadAllText(backup.Path) : null;
    });
}
