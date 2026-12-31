using System.Text.RegularExpressions;
using WinAppDiet.Core.Scanning;

namespace WinAppDiet.Core.Files;

public enum GuardResult { Allowed, NotSpecified, InvalidPath, ProtectedFolder, UsedByOtherApp, ReparsePoint }

/// <summary>앱 폴더를 통째로 지워도 되는지 판단한다. 확신할 수 없으면 허용하지 않는다.</summary>
public sealed partial class FolderGuard(IFileSystem fs, IReadOnlyList<string> protectedFolders)
{
    private readonly string? _windows = PathRules.Normalize(Environment.GetFolderPath(Environment.SpecialFolder.Windows));
    private readonly string[] _protected = [.. protectedFolders.Select(PathRules.Normalize).OfType<string>()];

    public static IReadOnlyList<string> SystemFolders()
    {
        var profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        return
        [
            .. Enum.GetValues<Environment.SpecialFolder>().Distinct().Select(Environment.GetFolderPath).Where(p => p.Length > 0),
            Path.Combine(local, "Programs"),
            Path.Combine(profile, "AppData", "LocalLow"),
            Path.Combine(profile, "Downloads"),
        ];
    }

    public GuardResult Check(InstalledApp target, IEnumerable<InstalledApp> allApps)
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
            || _protected.Any(p => PathRules.IsSameOrInside(p, folder)))
        {
            return GuardResult.ProtectedFolder;
        }

        if (allApps.Where(a => a.Key != target.Key).SelectMany(FoldersOf).Any(other => PathRules.Overlaps(folder, other)))
        {
            return GuardResult.UsedByOtherApp;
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

    private IEnumerable<string> FoldersOf(InstalledApp app)
    {
        if (PathRules.Normalize(app.InstallLocation) is { } location)
        {
            yield return location;
        }

        if (PathRules.Normalize(CommandLine.Parse(app.UninstallString, fs)?.Executable) is { } exe
            && Path.GetDirectoryName(exe) is { } folder)
        {
            yield return folder;
        }
    }

    // LONGNA~1 같은 짧은 이름은 다른 폴더의 별명일 수 있다.
    [GeneratedRegex(@"~\d")]
    private static partial Regex ShortName();
}
