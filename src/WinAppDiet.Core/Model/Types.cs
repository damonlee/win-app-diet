namespace WinAppDiet.Core;

public enum Hive { LocalMachine64, LocalMachine32, CurrentUser }

/// <param name="Name">Uninstall 바로 아래의 키 이름.</param>
public readonly record struct AppKey(Hive Hive, string Name);

public enum Verdict { Unknown, MissingFiles, Broken, Normal }

public enum Reason
{
    None,
    DriveUnavailable,
    AccessDenied,
    UnparsableCommand,
    FolderAndUninstallerMissing,
    UninstallerMissing,
    NoUninstallCommand,
    MsiNotRegistered,
    UninstallFailed,
    MissingOnExternalDrive,
    DiskError,
}

public sealed record InstalledApp(
    AppKey Key,
    string DisplayName,
    string? InstallLocation,
    string? UninstallString,
    string? DisplayIcon,
    string Fingerprint)
{
    /// <summary>내용을 읽을 수 없어 어느 폴더를 쓰는지 모르는 항목.</summary>
    public bool IsUnreadable { get; init; }

    public static InstalledApp Unreadable(AppKey key) => new(key, key.Name, null, null, null, "") { IsUnreadable = true };
}

public sealed record ScannedApp(InstalledApp App, Verdict Verdict, Reason Reason)
{
    /// <summary>설치 경로를 등록하지 않은 앱의 추정 폴더. 틀릴 수 있어 보여 주고 열 때만 쓰고 삭제에는 쓰지 않는다.</summary>
    public string? GuessedFolder { get; init; }
}
