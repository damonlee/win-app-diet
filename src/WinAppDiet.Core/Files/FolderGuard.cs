using System.Text.RegularExpressions;
using WinAppDiet.Core.Scanning;

namespace WinAppDiet.Core.Files;

public enum GuardResult { Allowed, NotSpecified, InvalidPath, ProtectedFolder, UsedByOtherApp, UnreadableApp, ReparsePoint }

/// <summary>앱 폴더를 통째로 지워도 되는지 판단한다. 확신할 수 없으면 허용하지 않는다.</summary>
public sealed partial class FolderGuard(IFileSystem fs, IReadOnlyList<string> protectedFolders)
{
    private readonly string? _windows = PathRules.Normalize(Environment.GetFolderPath(Environment.SpecialFolder.Windows));
    private readonly string? _profile = PathRules.Normalize(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile));
    private readonly string[] _protected = [.. protectedFolders.Select(PathRules.Normalize).OfType<string>()];

    private Snapshot? _last;

    public static IReadOnlyList<string> SystemFolders()
    {
        var profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        return
        [
            .. Enum.GetValues<Environment.SpecialFolder>().Distinct().Select(Environment.GetFolderPath).Where(p => p.Length > 0),
            Path.Combine(local, "Programs"),
            Path.Combine(profile, "AppData", "LocalLow"),
            KnownFolders.Downloads() ?? Path.Combine(profile, "Downloads"),
        ];
    }

    public GuardResult Check(InstalledApp target, IReadOnlyList<InstalledApp> allApps)
    {
        if (target.InstallLocation is null)
        {
            return GuardResult.NotSpecified;
        }

        var folder = PathRules.Normalize(target.InstallLocation);
        if (folder is null || ShortName().IsMatch(folder))
        {
            return GuardResult.InvalidPath;
        }

        if (folder.Length == 3
            || (_windows is not null && PathRules.IsSameOrInside(folder, _windows))
            || IsInAnotherProfile(folder)
            || _protected.Any(p => PathRules.IsSameOrInside(p, folder)))
        {
            return GuardResult.ProtectedFolder;
        }

        if (allApps.Any(a => a.Key != target.Key && a.IsUnreadable))
        {
            return GuardResult.UnreadableApp;
        }

        var known = Resolve(allApps);
        if (known.Paths.Any(p => p.Key != target.Key && PathRules.Overlaps(folder, p.Path)))
        {
            return GuardResult.UsedByOtherApp;
        }

        // SUBST 드라이브는 링크로 표시되지 않으므로 실제 경로와 비교해야 알 수 있다.
        var real = known.Resolved.TryGetValue(folder, out var found) ? found : fs.ResolveLinks(folder);
        if (!real.Equals(folder, StringComparison.OrdinalIgnoreCase))
        {
            return GuardResult.ReparsePoint;
        }

        for (var path = folder; path is not null; path = Path.GetDirectoryName(path))
        {
            if (fs.IsReparsePoint(path))
            {
                return GuardResult.ReparsePoint;
            }
        }

        return GuardResult.Allowed;
    }

    /// <summary>다른 사용자의 프로필 안인지 확인한다. 공용 프로필은 그 안의 앱 폴더까지 막지는 않는다.</summary>
    private bool IsInAnotherProfile(string folder)
    {
        if (Path.GetDirectoryName(_profile) is not { } profiles || !PathRules.IsSameOrInside(folder, profiles))
        {
            return false;
        }

        var shared = Path.Combine(profiles, "Public");
        return !PathRules.IsSameOrInside(folder, _profile!)
            && (!PathRules.IsSameOrInside(folder, shared) || PathRules.IsSameOrInside(shared, folder));
    }

    /// <summary>연결 폴더로 등록된 앱도 있으므로 적힌 경로와 실제 경로를 모두 본다. 같은 목록으로 여러 앱을 확인할 때는 한 번만 구한다.</summary>
    private Snapshot Resolve(IReadOnlyList<InstalledApp> apps)
    {
        if (_last is { } last && ReferenceEquals(last.Apps, apps))
        {
            return last;
        }

        var resolved = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var paths = new List<(AppKey, string)>();
        foreach (var app in apps)
        {
            foreach (var folder in FoldersOf(app, fs).Distinct(StringComparer.OrdinalIgnoreCase))
            {
                if (!resolved.TryGetValue(folder, out var real))
                {
                    resolved[folder] = real = fs.ResolveLinks(folder);
                }

                paths.Add((app.Key, folder));
                paths.Add((app.Key, real));
            }
        }

        return _last = new Snapshot(apps, [.. paths], resolved);
    }

    internal static IEnumerable<string> FoldersOf(InstalledApp app, IFileSystem fs)
    {
        if (PathRules.Normalize(app.InstallLocation) is { } location)
        {
            yield return location;
        }

        // 설치 위치를 적지 않는 앱이 많아 제거 프로그램과 아이콘의 위치도 본다.
        foreach (var file in new[] { CommandLine.Parse(app.UninstallString, fs)?.Executable, app.DisplayIcon })
        {
            if (Path.GetDirectoryName(PathRules.Normalize(file)) is { } folder)
            {
                yield return folder;
            }
        }
    }

    // LONGNA~1 같은 짧은 이름은 다른 폴더의 별명일 수 있다.
    [GeneratedRegex(@"~\d")]
    private static partial Regex ShortName();

    private sealed record Snapshot(IReadOnlyList<InstalledApp> Apps, (AppKey Key, string Path)[] Paths, IReadOnlyDictionary<string, string> Resolved);
}
