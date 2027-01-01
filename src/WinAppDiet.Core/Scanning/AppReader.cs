using System.Text.RegularExpressions;
using WinAppDiet.Core.Registry;

namespace WinAppDiet.Core.Scanning;

public static partial class AppReader
{
    /// <summary>Windows 앱 목록에 보이는 항목이 아니면 null. includeHidden이면 이름이 없어도 키 이름으로 돌려준다.</summary>
    public static InstalledApp? Read(AppKey key, RegNode node, bool includeHidden = false)
    {
        var name = node.GetString("DisplayName")?.Trim();
        if (string.IsNullOrEmpty(name))
        {
            if (!includeHidden)
            {
                return null;
            }

            name = key.Name;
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
