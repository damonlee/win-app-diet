using WinAppDiet.Core.Registry;
using WinAppDiet.Core.Scanning;

namespace WinAppDiet.Core.Removal;

/// <summary>삭제 방식들이 함께 쓰는 단계: 재확인, 백업, 키 삭제.</summary>
internal static class EntrySteps
{
    /// <summary>검사한 뒤로 바뀐 것이 없을 때만 현재 내용을 돌려준다.</summary>
    public static RegNode? Recheck(RemovalServices services, ScannedApp app, IOperationLog log)
    {
        var node = services.Registry.Read(app.App.Key);
        var current = node is null ? null : AppReader.Read(app.App.Key, node);
        var unchanged = current?.Fingerprint == app.App.Fingerprint
            && services.Classifier.Classify(current) is var now
            && (now.Verdict, now.Reason) == (app.Verdict, app.Reason);
        log.Write(LogKind.Check, app.App.InstallLocation ?? app.App.UninstallString ?? app.App.Key.Name, failed: !unchanged);
        return unchanged ? node : null;
    }

    public static bool TryBackup(RemovalServices services, ScannedApp app, RegNode node, IOperationLog log)
    {
        try
        {
            log.Write(LogKind.Backup, services.Backups.Save(app.App, node));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            log.Write(LogKind.Backup, e.Message, failed: true);
            return false;
        }

        foreach (var value in node.Values)
        {
            log.Write(LogKind.Read, $"{(value.Name.Length == 0 ? "@" : value.Name)} = {Format(value.Data)}");
        }

        return true;
    }

    public static async Task<OperationResult> DeleteKeyAsync(RemovalServices services, ScannedApp app, IOperationLog log, CancellationToken ct)
    {
        var path = RegFile.FullPath(app.App.Key);
        log.Write(LogKind.Delete, path);
        await services.Actions.DeleteKeyAsync(app.App.Key, app.App.Fingerprint, ct);

        var removed = services.Registry.Read(app.App.Key) is null;
        log.Write(LogKind.Verify, path, failed: !removed);
        return new OperationResult(removed ? Outcome.Removed : Outcome.Failed);
    }

    private static string Format(object data) => data switch
    {
        byte[] bytes => $"{bytes.Length} bytes",
        string[] strings => string.Join(" | ", strings),
        _ => Convert.ToString(data, System.Globalization.CultureInfo.InvariantCulture) ?? "",
    };
}
