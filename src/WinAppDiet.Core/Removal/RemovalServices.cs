using WinAppDiet.Core.Files;
using WinAppDiet.Core.Privileged;
using WinAppDiet.Core.Registry;
using WinAppDiet.Core.Scanning;

namespace WinAppDiet.Core.Removal;

public sealed record RemovalServices(
    IUninstallRegistry Registry,
    IFileSystem Files,
    AppClassifier Classifier,
    AttemptStore Attempts,
    BackupStore Backups,
    FolderGuard Guard,
    ShortcutFinder Shortcuts,
    IProcessInspector Processes,
    IPrivilegedActions Actions);
