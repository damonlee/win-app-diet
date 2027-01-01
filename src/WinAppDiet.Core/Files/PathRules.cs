namespace WinAppDiet.Core.Files;

/// <summary>표기가 달라도 같은 폴더를 같게 보는 경로 비교.</summary>
internal static class PathRules
{
    /// <summary>드라이브 문자로 시작하는 전체 경로만 받는다. 판단할 수 없는 경로면 null.</summary>
    public static string? Normalize(string? path)
    {
        var text = Environment.ExpandEnvironmentVariables(path ?? "").Trim(' ', '"').Replace('/', '\\');
        if (text.Length < 3 || !char.IsAsciiLetter(text[0]) || text[1] != ':' || text[2] != '\\'
            || text.AsSpan(2).ContainsAny(":*?\"<>|") || text.Any(char.IsControl))
        {
            return null;
        }

        var full = Path.GetFullPath(text);
        return full.Length == 3 ? full : full.TrimEnd('\\');
    }

    public static bool IsSameOrInside(string path, string folder) =>
        path.Equals(folder, StringComparison.OrdinalIgnoreCase)
        || path.StartsWith(folder.TrimEnd('\\') + '\\', StringComparison.OrdinalIgnoreCase);

    public static bool Overlaps(string a, string b) => IsSameOrInside(a, b) || IsSameOrInside(b, a);
}
