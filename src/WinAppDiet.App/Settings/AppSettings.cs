using System.Text.Json;
using WinAppDiet.App.Localization;

namespace WinAppDiet.App.Settings;

public enum AppTheme { Auto, Light, Dark }

public sealed class AppSettings
{
    private const double DefaultPanelHeight = 240, MinPanelHeight = 100, MaxPanelHeight = 2000;

    public AppLanguage Language { get; set; } = AppLanguage.Auto;

    public AppTheme Theme { get; set; } = AppTheme.Dark;

    public double PanelHeight { get; set; } = DefaultPanelHeight;

    public static AppSettings Load(string path)
    {
        try
        {
            var settings = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(path)) ?? new AppSettings();
            if (!Enum.IsDefined(settings.Language))
            {
                settings.Language = AppLanguage.Auto;
            }

            if (!Enum.IsDefined(settings.Theme))
            {
                settings.Theme = AppTheme.Dark;
            }

            if (settings.PanelHeight is not (>= MinPanelHeight and <= MaxPanelHeight))
            {
                settings.PanelHeight = DefaultPanelHeight;
            }

            return settings;
        }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException)
        {
            return new AppSettings();
        }
    }

    public void Save(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, JsonSerializer.Serialize(this));
    }
}
