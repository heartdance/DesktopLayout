using System.Windows;
using DesktopLayout.Services;

namespace DesktopLayout;

/// <summary>
/// Application entry. The page and dialogs reach the window through
/// <see cref="Application.Current"/>'s <c>MainWindow</c> (WPF points it at the first window shown).
/// </summary>
public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        // The language tables and the palette have to be merged before the first window parses its XAML.
        var settings = AppSettingsStore.Load();
        Loc.Initialize(settings.Language);
        ThemeService.Initialize(settings.Theme);

        new MainWindow().Show();
    }
}
