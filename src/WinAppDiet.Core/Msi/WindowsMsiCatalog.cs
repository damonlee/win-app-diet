using System.Runtime.InteropServices;

namespace WinAppDiet.Core.Msi;

public sealed partial class WindowsMsiCatalog : IMsiCatalog
{
    private const int InvalidArgument = -2, UnknownProduct = -1;

    public bool IsRegistered(string productCode) =>
        MsiQueryProductState(productCode) is not (InvalidArgument or UnknownProduct);

    [LibraryImport("msi.dll", EntryPoint = "MsiQueryProductStateW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial int MsiQueryProductState(string product);
}
