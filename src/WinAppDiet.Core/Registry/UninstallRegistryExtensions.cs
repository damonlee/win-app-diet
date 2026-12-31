using WinAppDiet.Core.Scanning;

namespace WinAppDiet.Core.Registry;

public static class UninstallRegistryExtensions
{
    /// <summary>숨겨진 구성요소까지 포함한다. 폴더를 함께 쓰는 앱을 빠뜨리지 않기 위해서다.</summary>
    public static IReadOnlyList<InstalledApp> ReadAllApps(this IUninstallRegistry registry) =>
        [.. registry.List()
            .Select(key => registry.Read(key) is { } node ? AppReader.Read(key, node, includeHidden: true) : null)
            .OfType<InstalledApp>()];
}
