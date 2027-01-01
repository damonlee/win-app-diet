namespace WinAppDiet.Core.Files;

public sealed record Shortcut(string Path, string TargetPath, bool IsCommon);

public interface IShortcutSource
{
    IReadOnlyList<Shortcut> List();
}

public sealed class ShortcutFinder(IShortcutSource source, IFileSystem fs, FolderGuard guard)
{
    /// <summary>앱의 사라진 폴더 안을 가리키는 바로가기만 찾는다.</summary>
    public IReadOnlyList<Shortcut> FindBroken(InstalledApp app, IReadOnlyList<InstalledApp> allApps)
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

/// <summary>여러 앱을 한꺼번에 확인할 때 바로가기 수백 개를 앱마다 다시 읽지 않게 한다. 작업 한 번에만 쓰고 버린다.</summary>
public sealed class CachedShortcutSource(IShortcutSource source) : IShortcutSource
{
    private readonly Lazy<IReadOnlyList<Shortcut>> _items = new(source.List);

    public IReadOnlyList<Shortcut> List() => _items.Value;
}
