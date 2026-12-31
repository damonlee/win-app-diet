using WinAppDiet.Core.Files;

namespace WinAppDiet.Core.Tests;

/// <summary>등록한 경로와 그 상위 폴더만 존재하는 파일 시스템.</summary>
public sealed class FakeFileSystem : IFileSystem
{
    private readonly HashSet<string> _existing = new(StringComparer.OrdinalIgnoreCase);

    public Dictionary<string, PathState> States { get; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<string, string> Commands { get; } = new(StringComparer.OrdinalIgnoreCase);
    public HashSet<string> ReparsePoints { get; } = new(StringComparer.OrdinalIgnoreCase);

    public FakeFileSystem Add(params string[] paths)
    {
        foreach (var path in paths)
        {
            for (var p = path; !string.IsNullOrEmpty(p); p = Path.GetDirectoryName(p))
            {
                _existing.Add(p);
            }
        }

        return this;
    }

    public void Remove(string path) =>
        _existing.RemoveWhere(p => p.Equals(path, StringComparison.OrdinalIgnoreCase)
            || p.StartsWith(path.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase));

    public PathState GetState(string path)
    {
        if (States.TryGetValue(path, out var state))
        {
            return state;
        }

        var root = Path.GetPathRoot(path);
        if (root is not null && States.TryGetValue(root, out var rootState))
        {
            return rootState;
        }

        return _existing.Contains(path) || _existing.Contains(path.TrimEnd('\\'))
            ? PathState.Exists
            : PathState.Missing;
    }

    public string? FindCommand(string fileName) => Commands.GetValueOrDefault(fileName);

    public IReadOnlyList<string> GetDirectories(string path) =>
        [.. _existing.Where(p => string.Equals(Path.GetDirectoryName(p), path.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase)
            && !Path.HasExtension(p)).Order()];

    public string? FindExe(string directory, int maxDepth) =>
        _existing.Where(p => p.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)
            && p.StartsWith(directory.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase)
            && p[(directory.TrimEnd('\\').Length + 1)..].Count(c => c == '\\') <= maxDepth).Order().FirstOrDefault();

    public bool IsReparsePoint(string path) => ReparsePoints.Contains(path);
}
