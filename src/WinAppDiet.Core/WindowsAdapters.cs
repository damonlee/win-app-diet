using WinAppDiet.Core.Files;
using WinAppDiet.Core.Privileged;
using WinAppDiet.Core.Registry;

namespace WinAppDiet.Core;

/// <summary>메인 앱과 관리자 도우미가 똑같이 쓰는 실제 Windows 부품.</summary>
public sealed class WindowsAdapters
{
    public WindowsUninstallRegistry Registry { get; } = new();
    public WindowsFileSystem Files { get; } = new();
    public FolderGuard Guard { get; }
    public ShortcutFinder Shortcuts { get; }
    public LocalPrivilegedActions Local { get; }

    public WindowsAdapters()
    {
        Guard = new FolderGuard(Files, FolderGuard.SystemFolders());
        Shortcuts = new ShortcutFinder(new WindowsShortcutSource(), Files, Guard);
        Local = new LocalPrivilegedActions(Registry, Guard, Shortcuts, new WindowsRecycleBin());
    }
}
