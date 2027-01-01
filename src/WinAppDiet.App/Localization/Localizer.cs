using System.ComponentModel;
using System.Globalization;
using System.Resources;

namespace WinAppDiet.App.Localization;

public enum AppLanguage { Auto, English, Korean }

/// <summary>화면 문구를 돌려준다. 언어를 바꾸면 바인딩된 문구가 바로 갱신된다.</summary>
public sealed class Localizer : INotifyPropertyChanged
{
    private static readonly CultureInfo English = new("en"), Korean = new("ko");
    private readonly ResourceManager _resources = new("WinAppDiet.App.Localization.Strings", typeof(Localizer).Assembly);
    private CultureInfo _culture = English;

    public static Localizer Instance { get; } = new();

    public event PropertyChangedEventHandler? PropertyChanged;

    public string this[string key] => _resources.GetString(key, _culture) ?? $"!{key}!";

    public string Format(string key, params object[] args) => string.Format(_culture, this[key], args);

    public string Of(Enum value) => this[$"{value.GetType().Name}_{value}"];

    public void SetLanguage(AppLanguage language, CultureInfo windowsUi)
    {
        _culture = language switch
        {
            AppLanguage.Korean => Korean,
            AppLanguage.English => English,
            _ => windowsUi.TwoLetterISOLanguageName == "ko" ? Korean : English,
        };
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs("Item[]"));
    }
}
