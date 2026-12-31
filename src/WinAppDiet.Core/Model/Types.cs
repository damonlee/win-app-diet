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
}

public sealed record InstalledApp(
    AppKey Key,
    string DisplayName,
    string? InstallLocation,
    string? UninstallString,
    string? DisplayIcon,
    string Fingerprint);

public sealed record ScannedApp(InstalledApp App, Verdict Verdict, Reason Reason);
