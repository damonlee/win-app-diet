using System.Text.RegularExpressions;
using WinAppDiet.Core.Files;

namespace WinAppDiet.Core.Scanning;

public sealed record ParsedCommand(string Executable, string Arguments, string? MsiProductCode);

public static partial class CommandLine
{
    public static ParsedCommand? Parse(string? text, IFileSystem fs)
    {
        var command = Environment.ExpandEnvironmentVariables(text ?? "").Trim();
        var (exe, args) = command.StartsWith('"') ? SplitQuoted(command, fs) : SplitUnquoted(command, fs);
        if (exe.Length == 0)
        {
            return null;
        }

        var isMsi = Path.GetFileNameWithoutExtension(exe).Equals("msiexec", StringComparison.OrdinalIgnoreCase);
        var code = isMsi ? ProductCode().Match(args) : Match.Empty;
        return new ParsedCommand(exe, args, code.Success ? code.Value : null);
    }

    private static (string, string) SplitQuoted(string command, IFileSystem fs)
    {
        var end = command.IndexOf('"', 1);
        var exe = (end < 0 ? command[1..] : command[1..end]).Trim();
        return (FindFile(exe, fs) ?? exe, end < 0 ? "" : command[(end + 1)..].Trim());
    }

    /// <summary>따옴표가 없으면 경로 속 공백과 인수의 경계가 모호하므로, 존재하는 후보를 우선한다.</summary>
    private static (string, string) SplitUnquoted(string command, IFileSystem fs)
    {
        var ends = ExecutableEnd().Matches(command).Select(m => m.Index + m.Length).ToList();
        if (ends.Count == 0)
        {
            var space = command.IndexOf(' ');
            if (space < 0)
            {
                return (FindFile(command, fs) ?? command, "");
            }

            return Path.IsPathFullyQualified(command)
                ? SplitAtExistingFile(command, fs)
                : (command[..space], command[(space + 1)..].Trim());
        }

        var end = ends.Find(e => FileExists(command[..e], fs));
        end = end == 0 ? ends[0] : end;
        return (command[..end], command[end..].Trim());
    }

    /// <summary>실제로 있는 파일로만 경계를 정한다. 없으면 추측하지 않고 빈 값을 돌려준다.</summary>
    private static (string, string) SplitAtExistingFile(string command, IFileSystem fs)
    {
        for (var end = command.Length; end > 0; end = command.LastIndexOf(' ', end - 1))
        {
            if (FindFile(command[..end].TrimEnd(), fs) is { } file)
            {
                return (file, command[end..].Trim());
            }
        }

        return ("", "");
    }

    /// <summary>Windows처럼 확장자 없는 이름에는 .exe를 붙여 찾는다. 확장자 없는 경로 자체는 받지 않는다.</summary>
    private static string? FindFile(string path, IFileSystem fs)
    {
        if (!Path.IsPathFullyQualified(path))
        {
            return null;
        }

        return Path.HasExtension(path) && FileExists(path, fs) ? path
            : FileExists(path + ".exe", fs) ? path + ".exe"
            : null;
    }

    private static bool FileExists(string path, IFileSystem fs) => fs.GetState(path) == PathState.Exists && !fs.IsDirectory(path);

    [GeneratedRegex(@"\.(exe|cmd|bat)(?=\s|$)", RegexOptions.IgnoreCase)]
    private static partial Regex ExecutableEnd();

    [GeneratedRegex(@"\{[0-9A-F]{8}(-[0-9A-F]{4}){3}-[0-9A-F]{12}\}", RegexOptions.IgnoreCase)]
    private static partial Regex ProductCode();
}
