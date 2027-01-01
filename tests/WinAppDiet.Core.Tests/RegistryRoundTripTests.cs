using Microsoft.Win32;
using WinAppDiet.Core.Registry;

namespace WinAppDiet.Core.Tests;

public sealed class RegistryRoundTripTests : IDisposable
{
    private readonly string _base = @"Software\win-app-diet-tests\" + Guid.NewGuid();
    private readonly WindowsUninstallRegistry _registry;
    private readonly AppKey _key = new(Hive.CurrentUser, "A");

    public RegistryRoundTripTests()
    {
        Microsoft.Win32.Registry.CurrentUser.CreateSubKey(_base).Dispose();
        _registry = new(new Dictionary<Hive, RegistryRoot>
        {
            [Hive.CurrentUser] = new(RegistryHive.CurrentUser, RegistryView.Default, _base),
        });
    }

    public void Dispose()
    {
        Microsoft.Win32.Registry.CurrentUser.DeleteSubKeyTree(_base, throwOnMissingSubKey: false);
        using var parent = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\win-app-diet-tests");
        if (parent is { SubKeyCount: 0 })
        {
            Microsoft.Win32.Registry.CurrentUser.DeleteSubKey(@"Software\win-app-diet-tests", throwOnMissingSubKey: false);
        }
    }

    [Fact]
    public void Backup_delete_restore_returns_the_same_key()
    {
        using var temp = new TempFolder();
        var store = new BackupStore(temp.Path);
        _registry.Create(_key, RegFileTests.EveryKind());
        var before = _registry.Read(_key)!;
        Assert.Equal(RegFileTests.EveryKind().ComputeFingerprint(), before.ComputeFingerprint());

        var path = store.Save(Make.App(hive: Hive.CurrentUser), before);
        _registry.Delete(_key);
        Assert.Null(_registry.Read(_key));
        Assert.Empty(_registry.List());

        var (key, node) = store.Load(path);
        _registry.Create(key, node);

        Assert.Equal(before.ComputeFingerprint(), _registry.Read(_key)!.ComputeFingerprint());
    }

    [Fact]
    public void Create_does_not_touch_an_existing_key()
    {
        _registry.Create(_key, Make.Node(("X", "1")));

        Assert.Throws<IOException>(() => _registry.Create(_key, Make.Node(("X", "2"))));
        Assert.Equal("1", _registry.Read(_key)!.GetString("X"));
    }

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData(@"A\B")]
    public void Refuses_names_that_are_not_one_app_key(string name)
    {
        _registry.Create(_key, Make.Node(("X", "1")));

        Assert.Throws<ArgumentException>(() => _registry.Delete(new AppKey(Hive.CurrentUser, name)));
        Assert.NotNull(_registry.Read(_key));
    }

    [Fact]
    public void Marks_unsupported_value_types_as_unknown()
    {
        _registry.Create(_key, Make.Node());
        using (var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey($@"{_base}\A", writable: true)!)
        {
            Native.SetValue(key, "Odd", 8, [1, 2, 3]); // REG_RESOURCE_LIST
        }

        Assert.Equal(RegistryValueKind.Unknown, Assert.Single(_registry.Read(_key)!.Values).Kind);
    }

    private static class Native
    {
        [System.Runtime.InteropServices.DllImport("advapi32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
        private static extern int RegSetValueExW(Microsoft.Win32.SafeHandles.SafeRegistryHandle key, string name, int reserved, int type, byte[] data, int size);

        public static void SetValue(RegistryKey key, string name, int type, byte[] data) =>
            Assert.Equal(0, RegSetValueExW(key.Handle, name, 0, type, data, data.Length));
    }

    [Fact]
    public void A_failed_restore_leaves_nothing_behind()
    {
        var broken = new RegNode("A", [new RegValue("Ok", RegistryValueKind.String, "1"), new RegValue("Bad", RegistryValueKind.DWord, "text")], []);

        Assert.ThrowsAny<Exception>(() => _registry.Create(_key, broken));

        Assert.Null(_registry.Read(_key));
    }

    [Fact]
    public void An_unreadable_key_is_not_reported_as_missing()
    {
        _registry.Create(_key, Make.Node(("X", "1")));
        var me = System.Security.Principal.WindowsIdentity.GetCurrent().User!;
        var deny = new System.Security.AccessControl.RegistryAccessRule(
            me, System.Security.AccessControl.RegistryRights.QueryValues, System.Security.AccessControl.AccessControlType.Deny);
        using var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey($@"{_base}\A", writable: true)!;
        using var acl = Microsoft.Win32.Registry.CurrentUser.OpenSubKey($@"{_base}\A", RegistryKeyPermissionCheck.ReadWriteSubTree,
            System.Security.AccessControl.RegistryRights.ChangePermissions | System.Security.AccessControl.RegistryRights.ReadPermissions)!;
        var security = acl.GetAccessControl();
        security.AddAccessRule(deny);
        acl.SetAccessControl(security);
        try
        {
            Assert.Throws<UnauthorizedAccessException>(() => _registry.Read(_key));
        }
        finally
        {
            security.RemoveAccessRule(deny);
            acl.SetAccessControl(security);
        }
    }
}
