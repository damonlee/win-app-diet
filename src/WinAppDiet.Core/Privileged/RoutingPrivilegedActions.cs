using WinAppDiet.Core.Registry;

namespace WinAppDiet.Core.Privileged;

/// <summary>관리자 권한이 필요한 동작만 도우미로 보낸다.</summary>
public sealed class RoutingPrivilegedActions(IPrivilegedActions local, IPrivilegedActions elevated) : IPrivilegedActions
{
    public Task PrepareAsync(AppKey key, CancellationToken ct) => For(key).PrepareAsync(key, ct);

    public Task DeleteKeyAsync(AppKey key, string fingerprint, CancellationToken ct) => For(key).DeleteKeyAsync(key, fingerprint, ct);

    public Task RecycleFolderAsync(AppKey key, string fingerprint, CancellationToken ct) =>
        LocalFirstAsync(key, a => a.RecycleFolderAsync(key, fingerprint, ct));

    public Task RecycleShortcutAsync(AppKey key, string fingerprint, string shortcutPath, CancellationToken ct) =>
        LocalFirstAsync(key, a => a.RecycleShortcutAsync(key, fingerprint, shortcutPath, ct));

    public Task RestoreAsync(string regText, CancellationToken ct) => For(RegFile.Parse(regText).Key).RestoreAsync(regText, ct);

    // 다른 관리자 계정으로 승인하면 HKCU가 바뀌므로 사용자 항목은 항상 이 프로세스가 맡는다.
    private IPrivilegedActions For(AppKey key) => key.Hive == Hive.CurrentUser ? local : elevated;

    private async Task LocalFirstAsync(AppKey key, Func<IPrivilegedActions, Task> action)
    {
        try
        {
            await action(local);
        }
        catch (UnauthorizedAccessException) when (key.Hive != Hive.CurrentUser)
        {
            await action(elevated);
        }
    }
}
