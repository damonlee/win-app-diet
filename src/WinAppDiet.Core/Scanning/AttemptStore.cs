using System.Text.Json;

namespace WinAppDiet.Core.Scanning;

/// <summary>제거를 실행했던 앱을 기억한다. 다시 설치되면 지문이 바뀌어 더는 일치하지 않는다.</summary>
public sealed class AttemptStore(string path)
{
    private readonly record struct Attempt(Hive Hive, string Name, string Fingerprint);

    private readonly HashSet<Attempt> _attempts = Load(path);
    private readonly Lock _lock = new();

    public void MarkTried(InstalledApp app)
    {
        lock (_lock)
        {
            if (_attempts.Add(ToAttempt(app)))
            {
                Save();
            }
        }
    }

    public bool WasTried(InstalledApp app)
    {
        lock (_lock)
        {
            return _attempts.Contains(ToAttempt(app));
        }
    }

    public void Prune(IEnumerable<InstalledApp> current)
    {
        var keep = current.Select(ToAttempt).ToHashSet();
        lock (_lock)
        {
            if (_attempts.RemoveWhere(a => !keep.Contains(a)) > 0)
            {
                Save();
            }
        }
    }

    private static Attempt ToAttempt(InstalledApp app) => new(app.Key.Hive, app.Key.Name, app.Fingerprint);

    private static HashSet<Attempt> Load(string path)
    {
        try
        {
            return JsonSerializer.Deserialize<HashSet<Attempt>>(File.ReadAllText(path)) ?? [];
        }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException)
        {
            return [];
        }
    }

    private void Save()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, JsonSerializer.Serialize(_attempts));
    }
}
