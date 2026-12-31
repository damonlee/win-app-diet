using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Text;

namespace WinAppDiet.Core.Files;

public sealed class WindowsShortcutSource(IReadOnlyList<(string Folder, bool IsCommon)>? folders = null) : IShortcutSource
{
    private const uint RawPath = 4;

    private readonly IReadOnlyList<(string Folder, bool IsCommon)> _folders = folders ??
    [
        (Environment.GetFolderPath(Environment.SpecialFolder.StartMenu), false),
        (Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), false),
        (Environment.GetFolderPath(Environment.SpecialFolder.CommonStartMenu), true),
        (Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory), true),
    ];

    public IReadOnlyList<Shortcut> List()
    {
        var options = new EnumerationOptions
        {
            IgnoreInaccessible = true,
            RecurseSubdirectories = true,
            AttributesToSkip = FileAttributes.ReparsePoint,
        };
        return [.. _folders.Where(f => Directory.Exists(f.Folder))
            .SelectMany(f => Directory.EnumerateFiles(f.Folder, "*.lnk", options)
                .Select(path => (path, f.IsCommon, target: ReadTarget(path))))
            .Where(x => !string.IsNullOrEmpty(x.target))
            .Select(x => new Shortcut(x.path, x.target!, x.IsCommon))];
    }

    private static string? ReadTarget(string path)
    {
        var link = (IShellLinkW)new ShellLink();
        try
        {
            // Resolve를 부르면 Windows가 대상을 추측해 바꿀 수 있으므로 저장된 값만 읽는다.
            ((IPersistFile)link).Load(path, 0);
            var target = new StringBuilder(1024);
            return link.GetPath(target, target.Capacity, 0, RawPath) == 0
                ? Environment.ExpandEnvironmentVariables(target.ToString())
                : null;
        }
        catch (Exception e) when (e is COMException or IOException or UnauthorizedAccessException or ArgumentException)
        {
            return null;
        }
        finally
        {
            Marshal.FinalReleaseComObject(link);
        }
    }

    [ComImport, Guid("00021401-0000-0000-C000-000000000046")]
    private class ShellLink;

    [ComImport, Guid("000214F9-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellLinkW
    {
        [PreserveSig]
        int GetPath([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder file, int size, nint findData, uint flags);
    }
}
