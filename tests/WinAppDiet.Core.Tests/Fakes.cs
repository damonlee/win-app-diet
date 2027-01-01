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

    /// <summary>아래에 다른 항목이 있으면 폴더로 본다.</summary>
    public bool IsDirectory(string path) =>
        _existing.Any(p => p.StartsWith(path.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase));

    public string? FindCommand(string fileName) => Commands.GetValueOrDefault(fileName);

    public IReadOnlyList<string> GetDirectories(string path) =>
        [.. _existing.Where(p => string.Equals(Path.GetDirectoryName(p), path.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase)
            && !Path.HasExtension(p)).Order()];

    public string? FindExe(string directory, int maxDepth) =>
        _existing.Where(p => p.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)
            && p.StartsWith(directory.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase)
            && p[(directory.TrimEnd('\\').Length + 1)..].Count(c => c == '\\') <= maxDepth).Order().FirstOrDefault();

    /// <summary>연결 폴더와 그것이 가리키는 실제 폴더.</summary>
    public Dictionary<string, string> Links { get; } = new(StringComparer.OrdinalIgnoreCase);

    public bool IsReparsePoint(string path) => ReparsePoints.Contains(path) || Links.ContainsKey(path);

    public int Resolved { get; private set; }

    public string ResolveLinks(string path)
    {
        Resolved++;
        return Links.Where(l => path.StartsWith(l.Key + "\\", StringComparison.OrdinalIgnoreCase))
            .Select(l => l.Value + path[l.Key.Length..]).FirstOrDefault(path);
    }
}

public sealed class FakeRegistry : Registry.IUninstallRegistry
{
    public Dictionary<AppKey, Registry.RegNode> Nodes { get; } = [];
    public HashSet<AppKey> Unreadable { get; } = [];

    public IReadOnlyList<AppKey> List() => [.. Nodes.Keys, .. Unreadable];
    public Registry.RegNode? Read(AppKey key) =>
        Unreadable.Contains(key) ? throw new UnauthorizedAccessException() : Nodes.GetValueOrDefault(key);
    public void Delete(AppKey key) => Nodes.Remove(key);

    public void Create(AppKey key, Registry.RegNode node)
    {
        if (!Nodes.TryAdd(key, node))
        {
            throw new IOException("exists");
        }
    }
}

public sealed class FakeMsiCatalog : Msi.IMsiCatalog
{
    public HashSet<string> Registered { get; } = new(StringComparer.OrdinalIgnoreCase);
    public bool IsRegistered(string productCode) => Registered.Contains(productCode);
}

public static class Make
{
    public static AppKey Key(string name = "A", Hive hive = Hive.LocalMachine32) => new(hive, name);

    public static Registry.RegNode Node(params (string Name, object Data)[] values) =>
        new("A", [.. values.Select(v => new Registry.RegValue(v.Name, v.Data switch
        {
            int => Microsoft.Win32.RegistryValueKind.DWord,
            long => Microsoft.Win32.RegistryValueKind.QWord,
            string[] => Microsoft.Win32.RegistryValueKind.MultiString,
            byte[] => Microsoft.Win32.RegistryValueKind.Binary,
            _ => Microsoft.Win32.RegistryValueKind.String,
        }, v.Data))], []);

    public static InstalledApp App(string? location = null, string? uninstall = null, string? icon = null,
        string name = "A", Hive hive = Hive.LocalMachine32, string fingerprint = "F") =>
        new(Key(name, hive), name, location, uninstall, icon, fingerprint);
}

public sealed class TempFolder : IDisposable
{
    public string Path { get; } = Directory.CreateTempSubdirectory("win-app-diet-tests-").FullName;
    public string File(string name) => System.IO.Path.Combine(Path, name);
    public void Dispose() => Directory.Delete(Path, recursive: true);
}
