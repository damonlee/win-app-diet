using System.Text.RegularExpressions;
using WinAppDiet.Core.Files;

namespace WinAppDiet.Core.Scanning;

public sealed record ParsedCommand(string Executable, string Arguments, string? MsiProductCode);

public static partial class CommandLine
{
    public static ParsedCommand? Parse(string? text, IFileSystem fs)
    {
        var command = Environment.ExpandEnvironmentVariables(text ?? "").Trim();
        var (exe, args) = command.StartsWith('"') ? SplitQuoted(command) : SplitUnquoted(command, fs);
        if (exe.Length == 0)
        {
            return null;
        }

        var isMsi = Path.GetFileNameWithoutExtension(exe).Equals("msiexec", StringComparison.OrdinalIgnoreCase);
        var code = isMsi ? ProductCode().Match(args) : Match.Empty;
        return new ParsedCommand(exe, args, code.Success ? code.Value : null);
    }

    private static (string, string) SplitQuoted(string command)
    {
        var end = command.IndexOf('"', 1);
        return end < 0
            ? (command[1..].Trim(), "")
            : (command[1..end].Trim(), command[(end + 1)..].Trim());
    }

    /// <summary>따옴표가 없으면 경로 속 공백과 인수의 경계가 모호하므로, 존재하는 후보를 우선한다.</summary>
    private static (string, string) SplitUnquoted(string command, IFileSystem fs)
    {
        var ends = ExecutableEnd().Matches(command).Select(m => m.Index + m.Length).ToList();
        if (ends.Count == 0)
        {
            var space = command.IndexOf(' ');
            return space < 0 ? (command, "") : (command[..space], command[(space + 1)..].Trim());
        }

        var end = ends.Find(e => fs.GetState(command[..e]) == PathState.Exists);
        end = end == 0 ? ends[0] : end;
        return (command[..end], command[end..].Trim());
    }

    [GeneratedRegex(@"\.(exe|cmd|bat)(?=\s|$)", RegexOptions.IgnoreCase)]
    private static partial Regex ExecutableEnd();

    [GeneratedRegex(@"\{[0-9A-F]{8}(-[0-9A-F]{4}){3}-[0-9A-F]{12}\}", RegexOptions.IgnoreCase)]
    private static partial Regex ProductCode();
}
