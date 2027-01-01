namespace WinAppDiet.Core.Files;

public enum PathState { Exists, Missing, MissingOnExternalDrive, DriveUnavailable, AccessDenied, DiskError }

public interface IFileSystem
{
    PathState GetState(string path);

    bool IsDirectory(string path);

    /// <summary>PATH와 App Paths에서 명령을 찾는다.</summary>
    string? FindCommand(string fileName);

    IReadOnlyList<string> GetDirectories(string path);

    string? FindExe(string directory, int maxDepth);

    /// <summary>링크인지 확인할 수 없으면 링크로 본다.</summary>
    bool IsReparsePoint(string path);

    /// <summary>연결(junction, 심볼릭 링크, SUBST 드라이브)을 따라간 실제 경로. 있는 상위 폴더까지만 따라간다.</summary>
    string ResolveLinks(string path);
}
