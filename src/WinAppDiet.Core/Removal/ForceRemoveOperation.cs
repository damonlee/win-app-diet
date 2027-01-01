using WinAppDiet.Core.Files;
using WinAppDiet.Core.Registry;

namespace WinAppDiet.Core.Removal;

/// <summary>정상 삭제가 안 되는 앱의 폴더를 휴지통으로 보내고 목록에서 지운다.</summary>
/// <param name="approvedFolders">확인 창에 나온 폴더. 앞의 앱을 지우면서 조건이 바뀌어도 이 밖의 폴더는 지우지 않는다.</param>
public sealed class ForceRemoveOperation(RemovalServices services, IReadOnlySet<string> approvedFolders, bool entryOnly = false) : IRemovalOperation
{
    public async Task<OperationResult> RunAsync(ScannedApp app, IOperationLog log, CancellationToken ct)
    {
        if (app.Verdict != Verdict.Broken || EntrySteps.Recheck(services, app, log) is not { } node)
        {
            return new OperationResult(Outcome.Skipped);
        }

        var recycleFolder = !entryOnly && FolderMayExist(app.App);
        if (recycleFolder)
        {
            var guard = services.Guard.Check(app.App, services.Registry.ReadAllApps());
            if (guard == GuardResult.Allowed && !approvedFolders.Contains(app.App.InstallLocation!))
            {
                guard = GuardResult.UsedByOtherApp;
            }

            if (guard != GuardResult.Allowed)
            {
                log.Write(LogKind.Check, $"{app.App.InstallLocation}: {guard}", failed: true);
                return new OperationResult(Outcome.NeedsEntryOnlyConfirmation, guard.ToString());
            }

            if (FindRunning(app.App, log) is { } inUse)
            {
                return inUse;
            }
        }

        await services.Actions.PrepareAsync(app.App.Key, ct);
        // 권한 창이 떠 있는 동안 앱이 시작되었을 수 있다.
        if (recycleFolder && FindRunning(app.App, log) is { } started)
        {
            return started;
        }

        if (!EntrySteps.TryBackup(services, app, node, log))
        {
            return new OperationResult(Outcome.Failed);
        }

        if (recycleFolder && await RecycleFolderAsync(app, log, ct) is { } failure)
        {
            return failure;
        }

        return await EntrySteps.DeleteKeyAsync(services, app, log, ct);
    }

    private OperationResult? FindRunning(InstalledApp app, IOperationLog log)
    {
        var running = services.Processes.FindRunning(app.InstallLocation!);
        if (running.Count == 0)
        {
            return null;
        }

        var names = string.Join(", ", running);
        log.Write(LogKind.Check, names, failed: true);
        return new OperationResult(Outcome.InUse, names);
    }

    private bool FolderMayExist(InstalledApp app) =>
        app.InstallLocation is { } location && services.Files.GetState(location) != PathState.Missing;

    private async Task<OperationResult?> RecycleFolderAsync(ScannedApp app, IOperationLog log, CancellationToken ct)
    {
        try
        {
            log.Write(LogKind.Delete, app.App.InstallLocation!);
            await services.Actions.RecycleFolderAsync(app.App.Key, app.App.Fingerprint, ct);
            return null;
        }
        catch (UnauthorizedAccessException e) when (app.App.Key.Hive == Hive.CurrentUser)
        {
            log.Write(LogKind.Error, e.Message, failed: true);
            return new OperationResult(Outcome.NeedsEntryOnlyConfirmation, nameof(Reason.AccessDenied));
        }
        catch (Exception e) when (e is IOException and not PermanentlyDeletedException or UnauthorizedAccessException)
        {
            log.Write(LogKind.Error, e.Message, failed: true);
            return new OperationResult(Outcome.Failed, e.Message);
        }
    }
}
