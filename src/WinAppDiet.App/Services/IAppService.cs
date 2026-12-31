using WinAppDiet.Core;
using WinAppDiet.Core.Files;
using WinAppDiet.Core.Registry;
using WinAppDiet.Core.Removal;
using WinAppDiet.Core.Scanning;

namespace WinAppDiet.App.Services;

public sealed record ScanResult(IReadOnlyList<ScannedApp> Apps, IReadOnlyList<UnlistedFolder> Unlisted);

public enum RemovalKind { RemoveEntry, ForceRemove, ForceRemoveEntryOnly, Uninstall }

/// <param name="Folders">사용자가 확인한 폴더. 이 밖의 폴더는 지우지 않는다.</param>
/// <param name="Shortcuts">사용자가 승인한 바로가기. 이 밖의 바로가기는 지우지 않는다.</param>
public sealed record RemovalRequest(RemovalKind Kind, IReadOnlyList<ScannedApp> Apps, IReadOnlySet<string> Folders, IReadOnlySet<string> Shortcuts);

/// <summary>실행 전에 사용자에게 보여 줄 실제 대상.</summary>
public sealed record RemovalPlan(
    IReadOnlyList<string> Keys, IReadOnlyList<string> Folders, IReadOnlyList<Shortcut> Shortcuts, IReadOnlyList<string> Commands);

/// <summary>ViewModel이 쓰는 Core 기능. 콜백은 어느 스레드에서든 올 수 있다.</summary>
public interface IAppService
{
    string LogFolder { get; }

    Task<ScanResult> ScanAsync(CancellationToken ct);

    Task<RemovalPlan> PlanAsync(RemovalKind kind, IReadOnlyList<ScannedApp> apps);

    Task RunAsync(RemovalRequest request, Action<AppKey, OperationResult?> progress, Action<LogEntry> log, CancellationToken stop);

    Task<IReadOnlyList<BackupInfo>> ListBackupsAsync();

    Task RestoreAsync(BackupInfo backup, Action<LogEntry> log);

    /// <summary>현재 내용. 지워졌으면 가장 최근 백업. 둘 다 없으면 null.</summary>
    Task<string?> ReadRegistryTextAsync(AppKey key);
}
