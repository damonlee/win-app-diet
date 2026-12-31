using System.Runtime.InteropServices;

namespace WinAppDiet.Core.Files;

/// <summary>Environment.SpecialFolder에 없는 사용자 폴더.</summary>
public static partial class KnownFolders
{
    /// <summary>다른 드라이브로 옮긴 경우에도 실제 위치를 돌려준다. 알 수 없으면 null.</summary>
    public static string? Downloads()
    {
        var result = SHGetKnownFolderPath(new Guid("374DE290-123F-4565-9164-39C4925E467B"), 0, 0, out var path);
        try
        {
            return result == 0 ? Marshal.PtrToStringUni(path) : null;
        }
        finally
        {
            Marshal.FreeCoTaskMem(path);
        }
    }

    [LibraryImport("shell32.dll")]
    private static partial int SHGetKnownFolderPath(in Guid id, uint flags, nint token, out nint path);
}
