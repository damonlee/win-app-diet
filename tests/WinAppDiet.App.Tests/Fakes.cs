using WinAppDiet.App.Services;
using WinAppDiet.Core;
using WinAppDiet.Core.Files;
using WinAppDiet.Core.Registry;
using WinAppDiet.Core.Removal;
using WinAppDiet.Core.Scanning;

namespace WinAppDiet.App.Tests;

public sealed class FakeService : IAppService
{
    public ScanResult Scan { get; set; } = new([], []);
    public Exception? ScanError { get; set; }
    public RemovalPlan Plan { get; set; } = new([], [], [], []);
    public List<RemovalRequest> Requests { get; } = [];
    public Func<RemovalRequest, ScannedApp, OperationResult> Result { get; set; } = (_, _) => new(Outcome.Removed);
    public TaskCompletionSource? Gate { get; set; }

    /// <summary>실제 서비스처럼 화면이 아닌 스레드에서 진행 상황을 알린다.</summary>
    public bool ReportsFromBackground { get; set; }

    public CancellationToken Stop { get; private set; }
    public List<BackupInfo> Backups { get; } = [];
    public List<BackupInfo> Restored { get; } = [];
    public Exception? RestoreError { get; set; }

    public string LogFolder => @"C:\Logs";
    public Task<ScanResult> ScanAsync(CancellationToken ct) => ScanError is null ? Task.FromResult(Scan) : Task.FromException<ScanResult>(ScanError);
    public Task<RemovalPlan> PlanAsync(RemovalKind kind, IReadOnlyList<ScannedApp> apps) => Task.FromResult(Plan);

    public async Task RunAsync(RemovalRequest request, Action<AppKey, OperationResult?> progress, Action<LogEntry> log, CancellationToken stop)
    {
        Requests.Add(request);
        Stop = stop;
        foreach (var app in request.Apps)
        {
            progress(app.App.Key, null);
            log(new LogEntry(DateTime.Now, LogKind.App, app.App.DisplayName));
            if (Gate is not null)
            {
                await Gate.Task;
            }

            if (ReportsFromBackground)
            {
                await Task.Run(() => progress(app.App.Key, Result(request, app)));
                continue;
            }

            progress(app.App.Key, Result(request, app));
        }
    }

    public Task<IReadOnlyList<BackupInfo>> ListBackupsAsync() => Task.FromResult<IReadOnlyList<BackupInfo>>(Backups);

    public Task RestoreAsync(BackupInfo backup, Action<LogEntry> log)
    {
        Restored.Add(backup);
        return RestoreError is null ? Task.CompletedTask : Task.FromException(RestoreError);
    }

    public Task<string?> ReadRegistryTextAsync(AppKey key) => Task.FromResult<string?>("REG " + key.Name);
}

public sealed class FakeDialogs : IDialogs
{
    public List<ConfirmRequest> Requests { get; } = [];
    public Func<ConfirmRequest, ConfirmResult?> Answer { get; set; } = _ => new ConfirmResult(new HashSet<string>());
    public string? Copied { get; private set; }
    public List<string> Opened { get; } = [];

    public Task<ConfirmResult?> ConfirmAsync(ConfirmRequest request)
    {
        Requests.Add(request);
        return Task.FromResult(Answer(request));
    }

    public Task<BackupInfo?> PickBackupAsync(IReadOnlyList<BackupInfo> backups) => Task.FromResult(backups.FirstOrDefault());
    public void OpenFolder(string path) => Opened.Add(path);
    public void Copy(string text) => Copied = text;
}
