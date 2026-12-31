using WinAppDiet.Core.Scanning;

namespace WinAppDiet.Core.Registry;

public static class UninstallRegistryExtensions
{
    /// <summary>숨겨진 구성요소와 읽지 못한 항목까지 포함한다. 폴더를 함께 쓰는 앱을 빠뜨리지 않기 위해서다.</summary>
    public static IReadOnlyList<InstalledApp> ReadAllApps(this IUninstallRegistry registry) =>
        [.. registry.List().Select(registry.ReadForGuard).OfType<InstalledApp>()];

    private static InstalledApp? ReadForGuard(this IUninstallRegistry registry, AppKey key)
    {
        try
        {
            return registry.Read(key) is { } node ? AppReader.Read(key, node, includeHidden: true) : null;
        }
        catch (UnauthorizedAccessException)
        {
            return InstalledApp.Unreadable(key);
        }
    }
}
