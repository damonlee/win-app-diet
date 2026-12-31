using WinAppDiet.Core.Registry;

namespace WinAppDiet.Core.Files;

/// <summary>설치 경로를 등록하지 않은 앱의 폴더를 제거 프로그램과 아이콘의 위치로 추정한다. 삭제에는 쓰지 않는다.</summary>
public sealed class FolderGuesser(IFileSystem fs, IReadOnlyList<string> systemFolders)
{
    // 설치 프로그램의 사본이나 브라우저 웹앱의 아이콘을 모아 두는 곳이라 앱 폴더가 아니다.
    private static readonly string[] Caches = [@"\Package Cache\", @"\InstallShield Installation Information\", @"\Web Applications\"];

    private readonly string? _windows = PathRules.Normalize(Environment.GetFolderPath(Environment.SpecialFolder.Windows));
    private readonly string[] _system = [.. systemFolders.Select(PathRules.Normalize).OfType<string>()];

    public IReadOnlyDictionary<AppKey, string> Guess(IReadOnlyList<InstalledApp> allApps)
    {
        var folders = allApps.Select(app => (App: app, Paths: FolderGuard.FoldersOf(app, fs).ToArray())).ToList();
        var result = new Dictionary<AppKey, string>();
        foreach (var (app, paths) in folders.Where(f => string.IsNullOrWhiteSpace(f.App.InstallLocation)))
        {
            // 이름이 같으면 같은 앱이 두 번 등록된 것으로 본다.
            var others = folders.Where(f => f.App.DisplayName != app.DisplayName).SelectMany(f => f.Paths);
            var candidates = paths.Where(IsAppFolder).ToList();
            if (candidates.Count == 0)
            {
                continue;
            }

            // 제거 프로그램, 아이콘 순서다. 한쪽이 다른 쪽을 담고 있으면 바깥 폴더를, 서로 다르면 아이콘 쪽을 고른다.
            var icon = candidates[^1];
            var folder = candidates.Find(c => PathRules.IsSameOrInside(icon, c)) ?? icon;
            if (!others.Any(o => PathRules.Overlaps(folder, o)) && fs.GetState(folder) == PathState.Exists)
            {
                result[app.Key] = folder;
            }
        }

        return result;
    }

    private bool IsAppFolder(string folder) =>
        folder.Length > 3
        && !(_windows is not null && PathRules.IsSameOrInside(folder, _windows))
        && !_system.Any(s => PathRules.IsSameOrInside(s, folder))
        && !Caches.Any(c => (folder + '\\').Contains(c, StringComparison.OrdinalIgnoreCase));
}
