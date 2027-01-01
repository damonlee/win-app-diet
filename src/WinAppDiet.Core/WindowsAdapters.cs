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

    /// <summary>여러 앱을 한 번에 처리할 때 쓴다. 실제로 지우기 직전에는 Local이 다시 읽어 확인한다.</summary>
    public ShortcutFinder CreateBatchShortcutFinder() => new(new CachedShortcutSource(new WindowsShortcutSource()), Files, Guard);

    public WindowsAdapters()
    {
        Guard = new FolderGuard(Files, FolderGuard.SystemFolders());
        Shortcuts = new ShortcutFinder(new WindowsShortcutSource(), Files, Guard);
        Local = new LocalPrivilegedActions(Registry, Guard, Shortcuts, new WindowsProcessInspector(), new WindowsRecycleBin());
    }
}
