using System;
using System.Windows;
using System.Windows.Media.Imaging;
using DesktopLayout.Services;

namespace DesktopLayout;

/// <summary>
/// The application window. It just hosts <see cref="MainPage"/>; the UI and logic live there.
/// The icon is set here from the embedded resource rather than in XAML so a missing file never
/// breaks startup.
/// </summary>
public sealed partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
        ThemeService.AttachWindow(this);

        try
        {
            Icon = BitmapFrame.Create(new Uri("pack://application:,,,/Assets/AppIcon.ico", UriKind.RelativeOrAbsolute));
        }
        catch (Exception)
        {
            // No icon resource: fall back to the default window icon.
        }
    }
}
