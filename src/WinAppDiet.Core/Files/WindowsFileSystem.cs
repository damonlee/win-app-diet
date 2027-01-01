using System.Runtime.InteropServices;
using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;

namespace WinAppDiet.Core.Files;

public sealed unsafe partial class WindowsFileSystem : IFileSystem
{
    private const int FileNotFound = 2, PathNotFound = 3, InvalidName = 123;
    private const int ErrorCantAccessFile = 1920; // winget 같은 앱 실행 별칭
    private static readonly string[] CommandExtensions = [".exe", ".cmd", ".bat", ".com"];

    public PathState GetState(string path)
    {
        if (!Path.IsPathFullyQualified(path))
        {
            return PathState.Missing;
        }

        // 전체 경로라도 \\server, //server, \??\C:처럼 드라이브 문자로 시작하지 않을 수 있다.
        var hasDrive = path[1] == ':';
        if (hasDrive && !new DriveInfo(path[..1]).IsReady)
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
            var error = e is IOException ? e.HResult & 0xFFFF : InvalidName;
            return StateOf(error, !hasDrive || DriveBus.IsExternal(path[0]));
        }
    }

    /// <summary>Windows가 "없다"고 답한 경우만 없음으로 본다. 디스크가 고장 난 것을 앱이 사라진 것으로 착각하지 않기 위해서다.</summary>
    internal static PathState StateOf(int error, bool isExternal) =>
        isExternal ? PathState.MissingOnExternalDrive
        : error is FileNotFound or PathNotFound or InvalidName ? PathState.Missing
        : PathState.DiskError;

    public bool IsDirectory(string path) => Directory.Exists(path);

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

    public bool IsReparsePoint(string path)
    {
        try
        {
            return File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint);
        }
        catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException)
        {
            return false;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return true;
        }
    }

    public string ResolveLinks(string path)
    {
        for (var existing = path; !string.IsNullOrEmpty(existing); existing = Path.GetDirectoryName(existing))
        {
            if (GetFinalPath(existing) is { } real)
            {
                return (real.TrimEnd('\\') + '\\' + path[existing.Length..].TrimStart('\\')).TrimEnd('\\');
            }
        }

        return path;
    }

    private static string? GetFinalPath(string path)
    {
        const uint ShareAll = 7, OpenExisting = 3, BackupSemantics = 0x02000000;
        const string Prefix = @"\\?\";
        using var handle = CreateFile(path, 0, ShareAll, 0, OpenExisting, BackupSemantics, 0);
        if (handle.IsInvalid)
        {
            return null;
        }

        const int Capacity = 32768;
        var buffer = new char[Capacity];
        fixed (char* chars = buffer)
        {
            var length = GetFinalPathNameByHandle(handle, chars, Capacity, 0);
            var text = length is 0 or >= Capacity ? "" : new string(chars, 0, (int)length);
            return text.StartsWith(Prefix, StringComparison.Ordinal) ? text[Prefix.Length..] : null;
        }
    }

    [LibraryImport("kernel32.dll", EntryPoint = "CreateFileW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial SafeFileHandle CreateFile(
        string name, uint access, uint share, nint security, uint disposition, uint flags, nint template);

    [LibraryImport("kernel32.dll", EntryPoint = "GetFinalPathNameByHandleW")]
    private static partial uint GetFinalPathNameByHandle(SafeFileHandle file, char* path, uint length, uint flags);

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
