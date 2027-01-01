using WinAppDiet.Core.Files;
using WinAppDiet.Core.Registry;
using WinAppDiet.Core.Scanning;

namespace WinAppDiet.Core.Privileged;

public sealed class LocalPrivilegedActions(
    IUninstallRegistry registry, FolderGuard guard, ShortcutFinder shortcuts, IProcessInspector processes, IRecycleBin recycleBin) : IPrivilegedActions
{
    public Task PrepareAsync(AppKey key, CancellationToken ct) => Task.CompletedTask;

    public Task DeleteKeyAsync(AppKey key, string fingerprint, CancellationToken ct) => Task.Run(() =>
    {
        ReadVerified(key, fingerprint);
        registry.Delete(key);
    }, ct);

    public Task RecycleFolderAsync(AppKey key, string fingerprint, CancellationToken ct) => Task.Run(() =>
    {
        var app = ReadVerified(key, fingerprint);
        var result = guard.Check(app, registry.ReadAllApps());
        if (result != GuardResult.Allowed)
        {
            throw new IOException($"Folder is not safe to remove: {result}");
        }

        var folder = PathRules.Normalize(app.InstallLocation)!;
        if (processes.FindRunning(folder) is { Count: > 0 } running)
        {
            throw new IOException($"Programs in the folder are running: {string.Join(", ", running)}");
        }

        recycleBin.Send(folder);
    }, ct);

    public Task RecycleShortcutAsync(AppKey key, string fingerprint, string shortcutPath, CancellationToken ct) => Task.Run(() =>
    {
        var app = ReadVerified(key, fingerprint);
        var shortcut = shortcuts.FindBroken(app, registry.ReadAllApps())
            .FirstOrDefault(s => s.Path.Equals(shortcutPath, StringComparison.OrdinalIgnoreCase))
            ?? throw new IOException("Not a broken shortcut of this app.");
        recycleBin.Send(shortcut.Path);
    }, ct);

    public Task RestoreAsync(string regText, CancellationToken ct) => Task.Run(() =>
    {
        var (key, node) = RegFile.Parse(regText);
        registry.Create(key, node);
    }, ct);

    private InstalledApp ReadVerified(AppKey key, string fingerprint)
    {
        var app = registry.Read(key) is { } node ? AppReader.Read(key, node) : null;
        return app?.Fingerprint == fingerprint ? app : throw new IOException("The entry changed after it was checked.");
    }
}
