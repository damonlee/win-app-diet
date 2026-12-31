namespace WinAppDiet.Core.Files;

public enum PathState { Exists, Missing, MissingOnExternalDrive, DriveUnavailable, AccessDenied }

public interface IFileSystem
{
    PathState GetState(string path);

    /// <summary>PATH와 App Paths에서 명령을 찾는다.</summary>
    string? FindCommand(string fileName);

    IReadOnlyList<string> GetDirectories(string path);

    string? FindExe(string directory, int maxDepth);

    bool IsReparsePoint(string path);
}
