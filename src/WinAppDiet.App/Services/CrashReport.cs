using System.Runtime.InteropServices;
using WinAppDiet.App.Localization;

namespace WinAppDiet.App.Services;

/// <summary>
/// 처리하지 못한 오류를 파일로 남기고 알린다.
/// WPF를 읽지 못해 죽을 때도 써야 하므로 WPF를 쓰지 않는다.
/// </summary>
public static partial class CrashReport
{
    private const uint IconError = 0x10, SetForeground = 0x10000;
    private static int _shown;

    public static void Show(string folder, Exception error)
    {
        // 오류가 잇달아 나도 창은 하나만 띄운다.
        var path = Write(folder, error);
        if (Interlocked.Exchange(ref _shown, 1) == 1)
        {
            return;
        }

        var text = Localizer.Instance;
        var message = text.Format("Crash_Message", Cause(error));
        _ = MessageBox(0, path is null ? message : $"{message}\n\n{text.Format("Crash_Log", path)}", "win-app-diet", IconError | SetForeground);
    }

    /// <summary>기록하지 못하면 null. 원래 오류를 알리는 일이 더 중요하므로 예외를 던지지 않는다.</summary>
    public static string? Write(string folder, Exception error)
    {
        try
        {
            Directory.CreateDirectory(folder);
            var path = Path.Combine(folder, $"crash-{DateTime.Now:yyyyMMdd-HHmmss-fff}-{Guid.NewGuid().ToString("N")[..4]}.log");
            File.WriteAllText(path, $"win-app-diet {typeof(CrashReport).Assembly.GetName().Version}\n{Environment.OSVersion}, .NET {Environment.Version}\n\n{error}\n");
            return path;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    public static string Cause(Exception error)
    {
        var root = error.GetBaseException();
        return root.Message.Length > 0 ? root.Message : root.GetType().Name;
    }

    [LibraryImport("user32.dll", EntryPoint = "MessageBoxW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial int MessageBox(nint owner, string text, string caption, uint type);
}
