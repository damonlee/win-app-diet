using System.Globalization;
using System.Text;

namespace WinAppDiet.Core.Registry;

public sealed record BackupInfo(string Path, AppKey Key, string DisplayName, DateTime CreatedAt);

public sealed class BackupStore(string directory)
{
    private const int MaxNameLength = 60;

    /// <summary>다시 읽어 원본과 같은 것을 확인한 뒤에만 백업 경로를 돌려준다.</summary>
    public string Save(InstalledApp app, RegNode node)
    {
        var text = RegFile.Write(app.Key, node);
        Directory.CreateDirectory(directory);
        var temp = Path.Combine(directory, $"{Guid.NewGuid():N}.tmp");
        try
        {
            File.WriteAllText(temp, text, Encoding.Unicode);
            var (key, saved) = Load(temp);
            if (key != app.Key || saved.ComputeFingerprint() != node.ComputeFingerprint())
            {
                throw new IOException("Backup verification failed.");
            }

            return MoveToUniqueName(temp, app.DisplayName);
        }
        finally
        {
            File.Delete(temp);
        }
    }

    public IReadOnlyList<BackupInfo> List()
    {
        if (!Directory.Exists(directory))
        {
            return [];
        }

        var backups = new List<BackupInfo>();
        foreach (var path in Directory.EnumerateFiles(directory, "*.reg"))
        {
            try
            {
                var (key, node) = Load(path);
                backups.Add(new BackupInfo(path, key, node.GetString("DisplayName") ?? key.Name, File.GetLastWriteTime(path)));
            }
            catch (Exception e) when (e is FormatException or IOException or UnauthorizedAccessException)
            {
                // 읽을 수 없는 파일 하나 때문에 나머지 백업까지 숨기지 않는다.
            }
        }

        return [.. backups.OrderByDescending(b => b.CreatedAt)];
    }

    public (AppKey Key, RegNode Node) Load(string path) => RegFile.Parse(File.ReadAllText(path));

    private string MoveToUniqueName(string temp, string displayName)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var name = string.Concat(displayName.Take(MaxNameLength).Select(c => invalid.Contains(c) || char.IsSurrogate(c) ? '_' : c));
        var stem = $"{DateTime.Now.ToString("yyyyMMdd-HHmmss-fff", CultureInfo.InvariantCulture)} {name}".TrimEnd(' ', '.');
        for (var i = 1; ; i++)
        {
            var path = Path.Combine(directory, i == 1 ? $"{stem}.reg" : $"{stem} ({i}).reg");
            if (File.Exists(path))
            {
                continue;
            }

            File.Move(temp, path, overwrite: false);
            return path;
        }
    }
}
