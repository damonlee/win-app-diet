using System.Security;
using Microsoft.Win32;

namespace WinAppDiet.Core.Registry;

public sealed record RegistryRoot(RegistryHive Hive, RegistryView View, string Path);

public sealed class WindowsUninstallRegistry(IReadOnlyDictionary<Hive, RegistryRoot>? roots = null) : IUninstallRegistry
{
    private const string UninstallPath = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall";

    private readonly IReadOnlyDictionary<Hive, RegistryRoot> _roots = roots ?? new Dictionary<Hive, RegistryRoot>
    {
        [Hive.LocalMachine64] = new(RegistryHive.LocalMachine, RegistryView.Registry64, UninstallPath),
        [Hive.LocalMachine32] = new(RegistryHive.LocalMachine, RegistryView.Registry32, UninstallPath),
        [Hive.CurrentUser] = new(RegistryHive.CurrentUser, RegistryView.Default, UninstallPath),
    };

    public IReadOnlyList<AppKey> List()
    {
        var keys = new List<AppKey>();
        foreach (var hive in _roots.Keys)
        {
            using var root = OpenRoot(hive, writable: false);
            keys.AddRange(root?.GetSubKeyNames().Select(name => new AppKey(hive, name)) ?? []);
        }

        return keys;
    }

    public RegNode? Read(AppKey key)
    {
        Validate(key);
        using var root = OpenRoot(key.Hive, writable: false);
        try
        {
            using var sub = root?.OpenSubKey(key.Name);
            return sub is null ? null : ReadNode(key.Name, sub);
        }
        catch (SecurityException e)
        {
            throw new UnauthorizedAccessException(e.Message, e);
        }
    }

    public void Delete(AppKey key)
    {
        Validate(key);
        using var root = OpenRoot(key.Hive, writable: true);
        try
        {
            root?.DeleteSubKeyTree(key.Name, throwOnMissingSubKey: false);
        }
        catch (SecurityException e)
        {
            throw new UnauthorizedAccessException(e.Message, e);
        }
    }

    public void Create(AppKey key, RegNode node)
    {
        Validate(key);
        using var root = OpenRoot(key.Hive, writable: true) ?? throw new IOException("Uninstall root not found.");
        using (var existing = root.OpenSubKey(key.Name))
        {
            if (existing is not null)
            {
                throw new IOException($"Key already exists: {key.Name}");
            }
        }

        try
        {
            using var created = root.CreateSubKey(key.Name);
            WriteNode(created, node);
        }
        catch
        {
            // 반쯤 만든 키가 남으면 다시 복원할 수 없다.
            root.DeleteSubKeyTree(key.Name, throwOnMissingSubKey: false);
            throw;
        }
    }

    private static void Validate(AppKey key)
    {
        // 빈 이름이나 경로가 들어오면 Uninstall 루트나 다른 키를 건드릴 수 있다.
        if (string.IsNullOrWhiteSpace(key.Name) || key.Name.Contains('\\') || key.Name.Contains('\0'))
        {
            throw new ArgumentException("Invalid app key name.", nameof(key));
        }
    }

    private RegistryKey? OpenRoot(Hive hive, bool writable)
    {
        var root = _roots[hive];
        using var baseKey = RegistryKey.OpenBaseKey(root.Hive, root.View);
        try
        {
            return baseKey.OpenSubKey(root.Path, writable);
        }
        catch (SecurityException e)
        {
            throw new UnauthorizedAccessException(e.Message, e);
        }
    }

    private static RegNode ReadNode(string name, RegistryKey key)
    {
        var children = new List<RegNode>();
        foreach (var childName in key.GetSubKeyNames())
        {
            using var child = key.OpenSubKey(childName);
            if (child is not null)
            {
                children.Add(ReadNode(childName, child));
            }
        }

        return new RegNode(name, [.. key.GetValueNames().Select(n => ReadValue(key, n))], children);
    }

    private static RegValue ReadValue(RegistryKey key, string name)
    {
        var kind = key.GetValueKind(name);
        var data = key.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
        var matches = kind switch
        {
            RegistryValueKind.String or RegistryValueKind.ExpandString => data is string,
            RegistryValueKind.MultiString => data is string[],
            RegistryValueKind.DWord => data is int,
            RegistryValueKind.QWord => data is long,
            RegistryValueKind.Binary or RegistryValueKind.None => data is byte[],
            _ => false,
        };

        // 그대로 되돌릴 수 없는 값은 Unknown으로 표시해 백업 단계에서 거부한다.
        return matches
            ? new RegValue(name, kind, data!)
            : new RegValue(name, RegistryValueKind.Unknown, data as byte[] ?? []);
    }

    private static void WriteNode(RegistryKey key, RegNode node)
    {
        foreach (var value in node.Values)
        {
            key.SetValue(value.Name, value.Data, value.Kind);
        }

        foreach (var child in node.Children)
        {
            using var sub = key.CreateSubKey(child.Name);
            WriteNode(sub, child);
        }
    }
}
