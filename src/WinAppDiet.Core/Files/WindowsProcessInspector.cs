using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace WinAppDiet.Core.Files;

/// <summary>프로세스를 열지 않고 실행 경로만 조회하므로, 일반 권한으로도 서비스까지 볼 수 있다.</summary>
public sealed unsafe partial class WindowsProcessInspector : IProcessInspector
{
    private const int SystemProcessIdInformation = 88;
    private const int BufferChars = 32767;
    private readonly Func<int, string?> _getImagePath;

    public WindowsProcessInspector() : this(GetImagePath)
    {
    }

    internal WindowsProcessInspector(Func<int, string?> getImagePath) => _getImagePath = getImagePath;

    public IReadOnlyList<string> FindRunning(string folder)
    {
        var path = PathRules.Normalize(folder) ?? throw new ArgumentException("Expected a full path.", nameof(folder));
        // 자기 자신도 볼 수 없으면 조회 기능이 막힌 것이다. 실행 중인 앱이 없다고 답하면 안 된다.
        if (_getImagePath(Environment.ProcessId) is null)
        {
            throw new IOException("Could not check which programs are running.");
        }

        var devicePath = ToDevicePath(path);
        return [.. Process.GetProcesses().Select(p => { using (p) { return _getImagePath(p.Id); } })
            .OfType<string>()
            .Where(image => PathRules.IsSameOrInside(image, devicePath))
            .Select(image => Path.GetFileName(image))
            .Distinct(StringComparer.OrdinalIgnoreCase)];
    }

    private static string ToDevicePath(string path)
    {
        var buffer = stackalloc char[1024];
        var length = QueryDosDevice(path[..2], buffer, 1024);
        if (length == 0)
        {
            throw new Win32Exception(Marshal.GetLastPInvokeError());
        }

        return new string(buffer).TrimEnd('\\') + path[2..].TrimEnd('\\');
    }

    internal static string? GetImagePath(int processId)
    {
        var buffer = new char[BufferChars];
        fixed (char* chars = buffer)
        {
            var info = new ProcessIdInformation { ProcessId = processId, MaximumLength = BufferChars * 2, Buffer = chars };
            return NtQuerySystemInformation(SystemProcessIdInformation, &info, sizeof(ProcessIdInformation), null) == 0 && info.Length > 0
                ? new string(chars, 0, info.Length / 2)
                : null;
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ProcessIdInformation
    {
        public nint ProcessId;
        public ushort Length;
        public ushort MaximumLength;
        public char* Buffer;
    }

    [LibraryImport("ntdll.dll")]
    private static partial int NtQuerySystemInformation(int infoClass, void* info, int length, int* returned);

    [LibraryImport("kernel32.dll", EntryPoint = "QueryDosDeviceW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    private static partial uint QueryDosDevice(string device, char* target, uint size);
}
