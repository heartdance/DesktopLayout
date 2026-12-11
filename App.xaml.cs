using System.Windows;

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
        new MainWindow().Show();
    }
}
