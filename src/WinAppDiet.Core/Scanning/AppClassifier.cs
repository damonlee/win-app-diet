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
            return msi.IsRegistered(code) ? NormalUnlessTried(app) : (Verdict.Broken, Reason.MsiNotRegistered);
        }

        if (!hasCommand)
        {
            return folder switch
            {
                PathState.Missing => (Verdict.MissingFiles, Reason.FolderAndUninstallerMissing),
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

        if (uninstaller == PathState.Exists)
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

        var iconExists = app.DisplayIcon is { } icon && fs.GetState(icon) == PathState.Exists;
        return folder == PathState.Missing && !iconExists
            ? (Verdict.MissingFiles, Reason.FolderAndUninstallerMissing)
            : (Verdict.Broken, Reason.UninstallerMissing);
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
