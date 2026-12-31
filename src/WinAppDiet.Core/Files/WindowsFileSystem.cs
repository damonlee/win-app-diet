using Microsoft.Win32;

namespace WinAppDiet.Core.Files;

public sealed class WindowsFileSystem : IFileSystem
{
    private const int ErrorCantAccessFile = 1920; // winget 같은 앱 실행 별칭
    private static readonly string[] CommandExtensions = [".exe", ".cmd", ".bat", ".com"];

    public PathState GetState(string path)
    {
        if (!Path.IsPathFullyQualified(path))
        {
            return PathState.Missing;
        }

        var isUnc = path.StartsWith(@"\\", StringComparison.Ordinal);
        if (!isUnc && !new DriveInfo(path[..1]).IsReady)
        {
            return PathState.DriveUnavailable;
        }

        try
        {
            File.GetAttributes(path);
            return PathState.Exists;
        }
        catch (UnauthorizedAccessException)
        {
            return PathState.AccessDenied;
        }
        catch (IOException e) when ((e.HResult & 0xFFFF) == ErrorCantAccessFile)
        {
            return PathState.Exists;
        }
        catch (Exception e) when (e is IOException or ArgumentException or NotSupportedException)
        {
            return isUnc || DriveBus.IsExternal(path[0]) ? PathState.MissingOnExternalDrive : PathState.Missing;
        }
    }

    public string? FindCommand(string fileName)
    {
        string[] names = Path.HasExtension(fileName)
            ? [fileName]
            : [.. CommandExtensions.Select(e => fileName + e)];

        var folders = (Environment.GetEnvironmentVariable("PATH") ?? "")
            .Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(f => f.Trim('"'))
            .Prepend(Environment.SystemDirectory);

        return folders.SelectMany(f => names.Select(n => Path.Combine(f, n)))
            .Concat(names.Select(FindAppPath).OfType<string>())
            .FirstOrDefault(p => GetState(p) == PathState.Exists);
    }

    public IReadOnlyList<string> GetDirectories(string path) =>
        Directory.Exists(path)
            ? Directory.GetDirectories(path, "*", new EnumerationOptions { IgnoreInaccessible = true })
            : [];

    public string? FindExe(string directory, int maxDepth) =>
        Directory.Exists(directory)
            ? Directory.EnumerateFiles(directory, "*.exe", new EnumerationOptions
            {
                IgnoreInaccessible = true,
                RecurseSubdirectories = true,
                MaxRecursionDepth = maxDepth,
                AttributesToSkip = FileAttributes.ReparsePoint,
            }).FirstOrDefault()
            : null;

    public bool IsReparsePoint(string path) =>
        new DirectoryInfo(path) is { Exists: true } d && d.Attributes.HasFlag(FileAttributes.ReparsePoint);

    private static string? FindAppPath(string name)
    {
        foreach (var root in new[] { Microsoft.Win32.Registry.CurrentUser, Microsoft.Win32.Registry.LocalMachine })
        {
            using var key = root.OpenSubKey($@"SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths\{name}");
            if (key?.GetValue(null) is string { Length: > 0 } value)
            {
                return value.Trim('"');
            }
        }

        return null;
    }
}
