using WinAppDiet.Core.Files;
using WinAppDiet.Core.Msi;

namespace WinAppDiet.Core.Scanning;

public sealed class AppClassifier(IFileSystem fs, IMsiCatalog msi, AttemptStore attempts)
{
    /// <summary>위에서부터 처음 맞는 판정을 쓴다. 확신할 수 없으면 Unknown으로 둔다.</summary>
    public ScannedApp Classify(InstalledApp app)
    {
        var (verdict, reason) = Judge(app);
        return new ScannedApp(app, verdict, reason);
    }

    private (Verdict, Reason) Judge(InstalledApp app)
    {
        var hasCommand = !string.IsNullOrWhiteSpace(app.UninstallString);
        var command = CommandLine.Parse(app.UninstallString, fs);
        var location = Path.IsPathFullyQualified(app.InstallLocation ?? "") ? app.InstallLocation : null;
        PathState? folder = location is null ? null : fs.GetState(location);

        if (Inaccessible(folder) is { } folderReason)
        {
            return (Verdict.Unknown, folderReason);
        }

        if (command?.MsiProductCode is { } code)
        {
            return msi.IsRegistered(code) ? NormalUnlessTried(app)
                : folder == PathState.MissingOnExternalDrive ? (Verdict.Unknown, Reason.MissingOnExternalDrive)
                : (Verdict.Broken, Reason.MsiNotRegistered);
        }

        if (!hasCommand)
        {
            return folder switch
            {
                PathState.Missing => MissingUnlessIconExists(app, Reason.NoUninstallCommand),
                PathState.MissingOnExternalDrive => (Verdict.Unknown, Reason.MissingOnExternalDrive),
                _ => (Verdict.Broken, Reason.NoUninstallCommand),
            };
        }

        if (command is null)
        {
            return (Verdict.Unknown, Reason.UnparsableCommand);
        }

        if (!Path.IsPathFullyQualified(command.Executable))
        {
            return fs.FindCommand(command.Executable) is null
                ? (Verdict.Unknown, Reason.UnparsableCommand)
                : NormalUnlessTried(app);
        }

        var uninstaller = fs.GetState(command.Executable);
        if (Inaccessible(uninstaller) is { } uninstallerReason)
        {
            return (Verdict.Unknown, uninstallerReason);
        }

        if (uninstaller == PathState.Exists && !fs.IsDirectory(command.Executable))
        {
            return NormalUnlessTried(app);
        }

        if (uninstaller == PathState.MissingOnExternalDrive || folder == PathState.MissingOnExternalDrive)
        {
            return (Verdict.Unknown, Reason.MissingOnExternalDrive);
        }

        folder ??= fs.GetState(Path.GetDirectoryName(command.Executable) ?? command.Executable);
        if (Inaccessible(folder) is { } parentReason)
        {
            return (Verdict.Unknown, parentReason);
        }

        return folder == PathState.Missing
            ? MissingUnlessIconExists(app, Reason.UninstallerMissing)
            : (Verdict.Broken, Reason.UninstallerMissing);
    }

    /// <summary>폴더와 제거 프로그램이 없어도 아이콘 파일이 있거나 확인할 수 없으면 "파일 없음"으로 단정하지 않는다.</summary>
    private (Verdict, Reason) MissingUnlessIconExists(InstalledApp app, Reason brokenReason)
    {
        PathState? icon = app.DisplayIcon is { } path ? fs.GetState(path) : null;
        return Inaccessible(icon) is { } reason ? (Verdict.Unknown, reason)
            : icon == PathState.MissingOnExternalDrive ? (Verdict.Unknown, Reason.MissingOnExternalDrive)
            : icon == PathState.Exists ? (Verdict.Broken, brokenReason)
            : (Verdict.MissingFiles, Reason.FolderAndUninstallerMissing);
    }

    private (Verdict, Reason) NormalUnlessTried(InstalledApp app) =>
        attempts.WasTried(app) ? (Verdict.Broken, Reason.UninstallFailed) : (Verdict.Normal, Reason.None);

    private static Reason? Inaccessible(PathState? state) => state switch
    {
        PathState.DriveUnavailable => Reason.DriveUnavailable,
        PathState.AccessDenied => Reason.AccessDenied,
        PathState.DiskError => Reason.DiskError,
        _ => null,
    };
}
