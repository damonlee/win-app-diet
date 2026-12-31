using System.Text.RegularExpressions;
using WinAppDiet.Core.Registry;

namespace WinAppDiet.Core.Scanning;

public static partial class AppReader
{
    /// <summary>Windows 앱 목록에 보이는 항목이 아니면 null.</summary>
    public static InstalledApp? Read(AppKey key, RegNode node, bool includeHidden = false)
    {
        var name = node.GetString("DisplayName")?.Trim();
        if (string.IsNullOrEmpty(name))
        {
            return null;
        }

        var hidden = node.GetInt("SystemComponent") == 1 || !string.IsNullOrEmpty(node.GetString("ParentKeyName"));
        if (hidden && !includeHidden)
        {
            return null;
        }

        return new InstalledApp(
            key,
            name,
            CleanPath(node.GetString("InstallLocation")),
            node.GetString("UninstallString"),
            CleanPath(IconIndex().Replace(node.GetString("DisplayIcon") ?? "", "")),
            node.ComputeFingerprint());
    }

    private static string? CleanPath(string? value)
    {
        var path = Environment.ExpandEnvironmentVariables(value ?? "").Trim(' ', '"');
        return path.Length == 0 ? null : path;
    }

    [GeneratedRegex(@",\s*-?\d+\s*$")]
    private static partial Regex IconIndex();
}
