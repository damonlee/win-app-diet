using WinAppDiet.Core.Files;
using WinAppDiet.Core.Registry;

namespace WinAppDiet.Core.Removal;

/// <summary>파일이 이미 사라진 앱을 목록에서 지운다.</summary>
/// <param name="approvedShortcuts">확인 창에서 승인한 바로가기. 이 밖의 바로가기는 지우지 않는다.</param>
public sealed class RemoveEntryOperation(RemovalServices services, IReadOnlySet<string> approvedShortcuts) : IRemovalOperation
{
    public async Task<OperationResult> RunAsync(ScannedApp app, IOperationLog log, CancellationToken ct)
    {
        if (app.Verdict != Verdict.MissingFiles || EntrySteps.Recheck(services, app, log) is not { } node)
        {
            return new OperationResult(Outcome.Skipped);
        }

        // 권한을 거절하면 백업도 남기지 않는다.
        await services.Actions.PrepareAsync(app.App.Key, ct);
        if (!EntrySteps.TryBackup(services, app, node, log))
        {
            return new OperationResult(Outcome.Failed);
        }

        await RecycleShortcutsAsync(app, log, ct);
        return await EntrySteps.DeleteKeyAsync(services, app, log, ct);
    }

    private async Task RecycleShortcutsAsync(ScannedApp app, IOperationLog log, CancellationToken ct)
    {
        foreach (var shortcut in services.Shortcuts.FindBroken(app.App, services.Registry.ReadAllApps()))
        {
            if (!approvedShortcuts.Contains(shortcut.Path))
            {
                continue;
            }

            try
            {
                log.Write(LogKind.Delete, shortcut.Path);
                await services.Actions.RecycleShortcutAsync(app.App.Key, app.App.Fingerprint, shortcut.Path, ct);
            }
            catch (Exception e) when (e is IOException and not PermanentlyDeletedException or UnauthorizedAccessException)
            {
                log.Write(LogKind.Error, $"{shortcut.Path}: {e.Message}", failed: true);
            }
        }
    }
}
