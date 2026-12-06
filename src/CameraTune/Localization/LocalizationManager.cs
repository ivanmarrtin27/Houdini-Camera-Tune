using System.Windows;

namespace CameraTune.Localization;

/// <summary>
/// Swaps ES/EN string ResourceDictionaries at runtime (Fase 0 stub).
/// </summary>
public static class LocalizationManager
{
    public const string Spanish = "es";
    public const string English = "en";

    private static ResourceDictionary? _stringsDict;
    private static string _current = Spanish;

    public static string CurrentLanguage => _current;

    public static event EventHandler? LanguageChanged;

    public static void Initialize(string language = Spanish)
    {
        SetLanguage(language);
    }

    public static void SetLanguage(string language)
    {
        language = language is English ? English : Spanish;
        var uri = new Uri($"Localization/Strings.{language}.xaml", UriKind.Relative);
        var dict = new ResourceDictionary { Source = uri };

        var merged = Application.Current.Resources.MergedDictionaries;

        if (_stringsDict is not null)
            merged.Remove(_stringsDict);

        merged.Add(dict);
        _stringsDict = dict;
        _current = language;
        LanguageChanged?.Invoke(null, EventArgs.Empty);
    }

    public static void Toggle()
    {
        SetLanguage(_current == Spanish ? English : Spanish);
    }
}
