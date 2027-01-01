using System.Globalization;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using WinAppDiet.App.Localization;
using WinAppDiet.App.Settings;
using WinAppDiet.Core;
using WinAppDiet.Core.Files;
using WinAppDiet.Core.Removal;

namespace WinAppDiet.App.Tests;

public partial class StringsTests
{
    private static readonly Dictionary<string, string> English = Load("Strings.resx"), Korean = Load("Strings.ko.resx");

    private static string AppFolder([System.Runtime.CompilerServices.CallerFilePath] string source = "") =>
        Path.GetFullPath(Path.Combine(Path.GetDirectoryName(source)!, "..", "..", "src", "WinAppDiet.App"));

    private static Dictionary<string, string> Load(string file)
    {
        var path = Path.Combine(AppFolder(), "Localization", file);
        return XDocument.Load(path).Root!.Elements("data").ToDictionary(d => d.Attribute("name")!.Value, d => d.Element("value")!.Value);
    }

    [Fact]
    public void Both_languages_have_the_same_keys() => Assert.Equal(English.Keys.Order(), Korean.Keys.Order());

    [Fact]
    public void No_text_is_blank() => Assert.DoesNotContain(English.Concat(Korean), p => string.IsNullOrWhiteSpace(p.Value));

    [Fact]
    public void Placeholders_match() => Assert.All(English, p =>
        Assert.Equal(Placeholders(p.Value), Placeholders(Korean[p.Key])));

    [Fact]
    public void Every_core_value_has_a_text()
    {
        Type[] types = [typeof(Verdict), typeof(Reason), typeof(Outcome), typeof(GuardResult)];
        Assert.All(types.SelectMany(t => Enum.GetNames(t).Select(n => $"{t.Name}_{n}")), key => Assert.Contains(key, English.Keys));
    }

    [Fact]
    public void Every_key_used_by_the_app_exists()
    {
        var app = AppFolder();
        var used = Directory.EnumerateFiles(app, "*.*", SearchOption.AllDirectories)
            .Where(f => (f.EndsWith(".xaml") || f.EndsWith(".cs")) && !f.Contains(@"\obj\") && !f.Contains(@"\bin\"))
            .SelectMany(f => KeyUse().Matches(File.ReadAllText(f)).Select(m => m.Groups[1].Value));
        Assert.All(used, key => Assert.Contains(key, English.Keys));
    }

    private static IEnumerable<string> Placeholders(string text) => Placeholder().Matches(text).Select(m => m.Value).Order();

    [GeneratedRegex(@"\{\d+\}")]
    private static partial Regex Placeholder();

    [GeneratedRegex(@"(?:\{loc:Loc |_text\[""|_text\.Format\("")([A-Z]\w*)")]
    private static partial Regex KeyUse();
}

public class LocalizerTests
{
    [Theory]
    [InlineData(AppLanguage.Auto, "ko-KR", "파일 없음")]
    [InlineData(AppLanguage.Auto, "en-US", "Missing files")]
    [InlineData(AppLanguage.Auto, "ja-JP", "Missing files")]
    [InlineData(AppLanguage.English, "ko-KR", "Missing files")]
    [InlineData(AppLanguage.Korean, "en-US", "파일 없음")]
    public void Picks_the_language(AppLanguage language, string windows, string expected)
    {
        var text = new Localizer();
        text.SetLanguage(language, new CultureInfo(windows));
        Assert.Equal(expected, text["Tab_Missing"]);
    }

    [Fact]
    public void Announces_a_change()
    {
        var text = new Localizer();
        var changed = new List<string?>();
        text.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        text.SetLanguage(AppLanguage.Korean, CultureInfo.InvariantCulture);

        Assert.Equal(["Item[]"], changed);
        Assert.Equal("3개 선택", text.Format("Selected_Count", 3));
        Assert.Equal("!Nope!", text["Nope"]);
    }
}

public sealed class AppSettingsTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("win-app-diet-tests-").FullName;
    private string FilePath => Path.Combine(_folder, "sub", "settings.json");

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    [Fact]
    public void Round_trips()
    {
        new AppSettings { Language = AppLanguage.Korean, PanelHeight = 300, Theme = AppTheme.Light }.Save(FilePath);
        var loaded = AppSettings.Load(FilePath);
        Assert.Equal((AppLanguage.Korean, 300, AppTheme.Light), (loaded.Language, loaded.PanelHeight, loaded.Theme));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("{broken")]
    [InlineData("null")]
    [InlineData("{\"PanelHeight\":-5,\"Language\":99,\"Theme\":99}")]
    public void Falls_back_to_defaults(string? content)
    {
        if (content is not null)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            File.WriteAllText(FilePath, content);
        }

        var loaded = AppSettings.Load(FilePath);
        Assert.Equal((AppLanguage.Auto, 240, AppTheme.Dark), (loaded.Language, loaded.PanelHeight, loaded.Theme));
    }
}
