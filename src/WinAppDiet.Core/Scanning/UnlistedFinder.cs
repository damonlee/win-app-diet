using WinAppDiet.Core.Files;

namespace WinAppDiet.Core.Scanning;

public sealed record UnlistedFolder(string Path, string ExePath);

/// <summary>프로그램 폴더 중 앱 목록의 어떤 항목과도 연결되지 않은 후보를 찾는다.</summary>
public sealed class UnlistedFinder(IFileSystem fs, IReadOnlyList<string> roots)
{
    private const int MaxExeDepth = 2;

    private static readonly HashSet<string> WindowsComponents = new(StringComparer.OrdinalIgnoreCase)
    {
        "Common Files", "dotnet", "Hyper-V", "IIS Express", "Internet Explorer", "Microsoft SDKs",
        "Microsoft Office", "Microsoft Office 15", "ModifiableWindowsApps", "Reference Assemblies",
        "Windows Defender", "Windows Defender Advanced Threat Protection", "Windows Kits", "Windows Mail",
        "Windows Media Player", "Windows NT", "Windows Photo Viewer", "WindowsApps", "WindowsPowerShell", "WSL",
    };

    public static IReadOnlyList<string> DefaultRoots() =>
    [
        Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
        Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs"),
    ];

    /// <param name="all">숨겨진 구성요소까지 포함한 전체 앱.</param>
    public IReadOnlyList<UnlistedFolder> Find(IReadOnlyList<InstalledApp> all)
    {
        var paths = all.SelectMany(PathsOf).ToList();
        var result = new List<UnlistedFolder>();
        foreach (var folder in roots.SelectMany(fs.GetDirectories))
        {
            var name = Path.GetFileName(folder);
            if (WindowsComponents.Contains(name)
                || all.Any(a => a.DisplayName.Contains(name, StringComparison.OrdinalIgnoreCase))
                || paths.Any(p => PathRules.IsSameOrInside(p, folder)))
            {
                continue;
            }

            if (fs.FindExe(folder, MaxExeDepth) is { } exe)
            {
                result.Add(new UnlistedFolder(folder, exe));
            }
        }

        return result;
    }

    private IEnumerable<string> PathsOf(InstalledApp app) =>
        new[] { app.InstallLocation, app.DisplayIcon, CommandLine.Parse(app.UninstallString, fs)?.Executable }
            .Select(PathRules.Normalize)
            .OfType<string>();
}
