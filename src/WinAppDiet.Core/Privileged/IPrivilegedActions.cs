namespace WinAppDiet.Core.Privileged;

/// <summary>시스템을 바꾸는 동작. 구현은 실행 직전에 대상을 다시 확인한다.</summary>
public interface IPrivilegedActions
{
    /// <summary>필요한 권한을 미리 얻는다. 사용자가 거절하면 OperationCanceledException.</summary>
    Task PrepareAsync(AppKey key, CancellationToken ct);

    Task DeleteKeyAsync(AppKey key, string fingerprint, CancellationToken ct);

    /// <summary>폴더 경로는 받지 않고 키에서 직접 읽는다.</summary>
    Task RecycleFolderAsync(AppKey key, string fingerprint, CancellationToken ct);

    Task RecycleShortcutAsync(AppKey key, string fingerprint, string shortcutPath, CancellationToken ct);

    Task RestoreAsync(string regText, CancellationToken ct);
}
