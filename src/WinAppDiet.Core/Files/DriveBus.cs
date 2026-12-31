using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace WinAppDiet.Core.Files;

/// <summary>드라이브 문자가 다른 장치로 바뀔 수 있는 외장 드라이브인지 확인한다.</summary>
internal static partial class DriveBus
{
    private const uint IoctlStorageQueryProperty = 0x002D1400;
    private const int BusTypeOffset = 28;
    private const int Bus1394 = 4, BusUsb = 7, BusSd = 12, BusMmc = 13;

    public static bool IsExternal(char letter)
    {
        if (new DriveInfo(letter.ToString()).DriveType != DriveType.Fixed)
        {
            return true;
        }

        // 연결 방식을 확인할 수 없으면 안전하게 외장으로 본다.
        return QueryBusType(letter) is null or Bus1394 or BusUsb or BusSd or BusMmc;
    }

    private static int? QueryBusType(char letter)
    {
        using var handle = CreateFile($@"\\.\{letter}:", 0, 3, 0, 3, 0, 0);
        if (handle.IsInvalid)
        {
            return null;
        }

        var query = new byte[12]; // StorageDeviceProperty, PropertyStandardQuery
        var result = new byte[1024];
        return DeviceIoControl(handle, IoctlStorageQueryProperty, query, query.Length, result, result.Length, out var read, 0)
            && read >= BusTypeOffset + 4
                ? BitConverter.ToInt32(result, BusTypeOffset)
                : null;
    }

    [LibraryImport("kernel32.dll", EntryPoint = "CreateFileW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    private static partial SafeFileHandle CreateFile(
        string name, uint access, uint share, nint security, uint disposition, uint flags, nint template);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool DeviceIoControl(
        SafeFileHandle device, uint code, byte[] input, int inputSize, [Out] byte[] output, int outputSize, out int returned, nint overlapped);
}
