using System.Globalization;
using System.Windows;

namespace DesktopLayout.Services;

/// <summary>Language choice offered in settings. <see cref="System"/> follows the Windows display language.</summary>
public enum AppLanguage
{
    System,
    Zh,
    En,
}

/// <summary>
/// User-facing text for both languages. The strings live in two merged ResourceDictionaries so XAML
/// can pick them up with <c>{DynamicResource ...}</c> and switch live, while code and worker threads
/// read an immutable snapshot copy — touching <see cref="Application.Resources"/> off the UI thread
/// is not safe, and a restore runs on one.
/// </summary>
public static class Loc
{
    private const string ChineseSource = "Theme/Strings.zh.xaml";
    private const string EnglishSource = "Theme/Strings.en.xaml";

    private static readonly Dictionary<string, string> Empty = [];

    private static Dictionary<string, string> _table = Empty;
    private static ResourceDictionary? _chinese;
    private static ResourceDictionary? _english;
    private static ResourceDictionary? _merged;

    /// <summary>The language actually shown, after resolving <see cref="AppLanguage.System"/>.</summary>
    public static AppLanguage Active { get; private set; } = AppLanguage.Zh;

    /// <summary>What the user picked, which is what the settings dialog has to show again.</summary>
    public static AppLanguage Preference { get; private set; } = AppLanguage.System;

    /// <summary>Raised on the UI thread after the tables and the merged dictionary are in place.</summary>
    public static event EventHandler? LanguageChanged;

    /// <summary>
    /// Loads both tables and selects one. Called from <see cref="Application.OnStartup"/> before the
    /// first window exists, so every view resolves the right language while its XAML is being parsed.
    /// </summary>
    public static void Initialize(string? preference)
    {
        _chinese = Load(ChineseSource);
        _english = Load(EnglishSource);
        Apply(ParsePreference(preference), raiseEvent: false);
    }

    public static void Apply(AppLanguage preference) => Apply(preference, raiseEvent: true);

    /// <summary>Stores the language the user picked; anything unrecognised means follow the system.</summary>
    public static string PreferenceKey(AppLanguage preference) => preference switch
    {
        AppLanguage.Zh => "zh",
        AppLanguage.En => "en",
        _ => "system",
    };

    public static AppLanguage ParsePreference(string? value) => (value ?? string.Empty).Trim().ToLowerInvariant() switch
    {
        "zh" => AppLanguage.Zh,
        "en" => AppLanguage.En,
        _ => AppLanguage.System,
    };

    public static string Get(string key) => _table.TryGetValue(key, out var text) ? text : key;

    public static string Format(string key, params object[] args) =>
        args.Length == 0 ? Get(key) : string.Format(Get(key), args);

    private static void Apply(AppLanguage preference, bool raiseEvent)
    {
        Preference = preference;
        Active = preference == AppLanguage.System ? SystemDefault() : preference;

        var active = Active == AppLanguage.En ? _english : _chinese;
        var table = BuildTable(_chinese, active);
        if (table.Count == 0)
        {
            // A dictionary that failed to load must not leave the UI with bare key names.
            table = _table;
        }

        _table = table;
        SwapMergedDictionary(active);
        if (raiseEvent)
        {
            LanguageChanged?.Invoke(null, EventArgs.Empty);
        }
    }

    /// <summary>
    /// Replaces the one language dictionary the app merged at startup. English layers Chinese underneath
    /// so a key missing from the English table still renders, in Chinese, rather than blank.
    /// </summary>
    private static void SwapMergedDictionary(ResourceDictionary? active)
    {
        var merged = Application.Current.Resources.MergedDictionaries;
        if (_merged is not null)
        {
            merged.Remove(_merged);
            _merged = null;
        }

        if (_chinese is null && active is null)
        {
            return;
        }

        _merged = new ResourceDictionary();
        if (_chinese is not null)
        {
            _merged.MergedDictionaries.Add(_chinese);
        }

        if (!ReferenceEquals(active, _chinese) && active is not null)
        {
            _merged.MergedDictionaries.Add(active);
        }

        merged.Add(_merged);
    }

    private static Dictionary<string, string> BuildTable(ResourceDictionary? baseDict, ResourceDictionary? overlay)
    {
        var table = new Dictionary<string, string>();
        CopyInto(table, baseDict);
        CopyInto(table, overlay);
        return table;
    }

    private static void CopyInto(Dictionary<string, string> table, ResourceDictionary? dictionary)
    {
        if (dictionary is null)
        {
            return;
        }

        foreach (var key in dictionary.Keys)
        {
            if (key is string name && dictionary[key] is string text)
            {
                table[name] = text;
            }
        }
    }

    private static ResourceDictionary? Load(string source)
    {
        try
        {
            return new ResourceDictionary { Source = new Uri(source, UriKind.Relative) };
        }
        catch (Exception)
        {
            return null;
        }
    }

    private static AppLanguage SystemDefault()
    {
        try
        {
            return string.Equals(CultureInfo.CurrentUICulture.TwoLetterISOLanguageName, "zh",
                StringComparison.OrdinalIgnoreCase) ? AppLanguage.Zh : AppLanguage.En;
        }
        catch (Exception)
        {
            return AppLanguage.Zh;
        }
    }
}
