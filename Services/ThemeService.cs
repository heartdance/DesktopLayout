using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using Microsoft.Win32;

namespace DesktopLayout.Services;

/// <summary>Theme choice offered in settings. <see cref="System"/> follows the Windows apps theme.</summary>
public enum AppThemeMode
{
    System,
    Light,
    Dark,
}

/// <summary>
/// Light/dark switching, built the same way as <see cref="Loc"/>: both palettes are preloaded
/// ResourceDictionaries and the merged one is swapped live, so every DynamicResource in the views
/// and control templates repaints without a restart. The non-client title bar is a separate
/// mechanism, pushed onto each window through DWM.
/// </summary>
public static class ThemeService
{
    private const string LightSource = "Theme/Palette.Light.xaml";
    private const string DarkSource = "Theme/Palette.Dark.xaml";

    private const string PersonalizeKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";

    // DWMWA_USE_IMMERSIVE_DARK_MODE is 20 from Windows 10 2004; older 18985+ builds know it as 19.
    private const int DarkModeAttribute = 20;
    private const int DarkModeAttributeLegacy = 19;

    private static ResourceDictionary? _light;
    private static ResourceDictionary? _dark;
    private static ResourceDictionary? _merged;

    /// <summary>What the user picked, which is what the settings dialog has to show again.</summary>
    public static AppThemeMode Preference { get; private set; } = AppThemeMode.System;

    /// <summary>The theme actually shown, after resolving <see cref="AppThemeMode.System"/>.</summary>
    public static AppThemeMode Active { get; private set; } = AppThemeMode.Light;

    public static bool IsDark => Active == AppThemeMode.Dark;

    /// <summary>Raised on the UI thread after the palette dictionary is in place.</summary>
    public static event EventHandler? ThemeChanged;

    /// <summary>
    /// Loads both palettes and selects one. Called from <see cref="Application.OnStartup"/> before
    /// the first window exists, so the DynamicResource references resolve against the right palette
    /// from the very first layout pass.
    /// </summary>
    public static void Initialize(string? preference)
    {
        _light = Load(LightSource);
        _dark = Load(DarkSource);

        try
        {
            SystemEvents.UserPreferenceChanged += OnUserPreferenceChanged;
        }
        catch (Exception)
        {
            // A session without the broadcast hook still gets the theme read once, at startup.
        }

        Apply(ParsePreference(preference), raiseEvent: false);
    }

    public static void Apply(AppThemeMode preference) => Apply(preference, raiseEvent: true);

    public static string PreferenceKey(AppThemeMode mode) => mode switch
    {
        AppThemeMode.Light => "light",
        AppThemeMode.Dark => "dark",
        _ => "system",
    };

    public static AppThemeMode ParsePreference(string? value) => (value ?? string.Empty).Trim().ToLowerInvariant() switch
    {
        "light" => AppThemeMode.Light,
        "dark" => AppThemeMode.Dark,
        _ => AppThemeMode.System,
    };

    /// <summary>
    /// Colors a window's title bar for the current theme, now and on every later switch. Call it
    /// from the window constructor; the hook covers the case where the handle does not exist yet.
    /// </summary>
    public static void AttachWindow(Window window)
    {
        window.SourceInitialized += (_, _) => ApplyTitleBar(window);
        ApplyTitleBar(window);
    }

    private static void Apply(AppThemeMode preference, bool raiseEvent)
    {
        Preference = preference;
        Active = Resolve(preference);

        var active = IsDark ? _dark : _light;
        if (active is null)
        {
            // A palette that failed to load must not strip the app of all its brushes; the other
            // one still renders, just in the wrong colors. (Both are embedded, so this is paranoia.)
            active = IsDark ? _light : _dark;
        }

        SwapMergedDictionary(active);
        if (raiseEvent)
        {
            ThemeChanged?.Invoke(null, EventArgs.Empty);
        }

        ApplyToOpenWindows();
    }

    private static void SwapMergedDictionary(ResourceDictionary? active)
    {
        if (Application.Current is null)
        {
            return;
        }

        var merged = Application.Current.Resources.MergedDictionaries;
        if (_merged is not null)
        {
            merged.Remove(_merged);
            _merged = null;
        }

        if (active is null)
        {
            return;
        }

        _merged = active;
        merged.Add(_merged);
    }

    private static void OnUserPreferenceChanged(object? sender, UserPreferenceChangedEventArgs e)
    {
        if (Preference != AppThemeMode.System)
        {
            return;
        }

        var resolved = Resolve(AppThemeMode.System);
        if (resolved != Active)
        {
            Apply(AppThemeMode.System);
        }
    }

    private static AppThemeMode Resolve(AppThemeMode preference) =>
        preference == AppThemeMode.System
            ? SystemIsDark() ? AppThemeMode.Dark : AppThemeMode.Light
            : preference;

    private static bool SystemIsDark()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(PersonalizeKeyPath);
            return key?.GetValue("AppsUseLightTheme") is int value && value == 0;
        }
        catch (Exception)
        {
            // Windows 10 before 1809 has no such value; light is what those builds ship.
            return false;
        }
    }

    private static void ApplyToOpenWindows()
    {
        if (Application.Current is null)
        {
            return;
        }

        foreach (Window window in Application.Current.Windows)
        {
            ApplyTitleBar(window);
        }
    }

    private static void ApplyTitleBar(Window window)
    {
        var hwnd = new WindowInteropHelper(window).Handle;
        if (hwnd == IntPtr.Zero)
        {
            return;
        }

        uint enabled = IsDark ? 1u : 0u;
        if (DwmSetWindowAttribute(hwnd, DarkModeAttribute, ref enabled, sizeof(uint)) != 0)
        {
            DwmSetWindowAttribute(hwnd, DarkModeAttributeLegacy, ref enabled, sizeof(uint));
        }

        // The caption repaints only once the frame is recomputed; the flags keep the window in place.
        SetWindowPos(hwnd, IntPtr.Zero, 0, 0, 0, 0,
            SWP_NOMOVE | SWP_NOSIZE | SWP_NOZORDER | SWP_NOACTIVATE | SWP_FRAMECHANGED);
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

    private const uint SWP_NOSIZE = 0x0001;
    private const uint SWP_NOZORDER = 0x0004;
    private const uint SWP_NOACTIVATE = 0x0010;
    private const uint SWP_NOMOVE = 0x0002;
    private const uint SWP_FRAMECHANGED = 0x0020;

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref uint value, int size);

    [DllImport("user32.dll")]
    private static extern bool SetWindowPos(IntPtr hwnd, IntPtr insertAfter,
        int x, int y, int width, int height, uint flags);
}
