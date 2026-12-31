namespace WinAppDiet.Core.Files;

public sealed record Shortcut(string Path, string TargetPath, bool IsCommon);

public interface IShortcutSource
{
    IReadOnlyList<Shortcut> List();
}

public sealed class ShortcutFinder(IShortcutSource source, IFileSystem fs, FolderGuard guard)
{
    /// <summary>앱의 사라진 폴더 안을 가리키는 바로가기만 찾는다.</summary>
    public IReadOnlyList<Shortcut> FindBroken(InstalledApp app, IEnumerable<InstalledApp> allApps)
    {
        if (guard.Check(app, allApps) != GuardResult.Allowed || PathRules.Normalize(app.InstallLocation) is not { } folder)
        {
            return [];
        }

        return [.. source.List().Where(s => PathRules.Normalize(s.TargetPath) is { } target
            && PathRules.IsSameOrInside(target, folder)
            && fs.GetState(target) == PathState.Missing)];
    }
}
