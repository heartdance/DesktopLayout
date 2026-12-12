using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;

namespace DesktopLayout.Services;

/// <summary>
/// The current desktop wallpaper, so the layout preview can sit on the same background the user
/// actually sees. Explorer records the chosen file under HKCU\Control Panel\Desktop; slideshows
/// leave a path that no longer resolves, in which case callers fall back to a plain gradient.
/// </summary>
internal static class DesktopWallpaper
{
    private static string? _loadedPath;
    private static ImageSource? _loaded;

    public static ImageSource? Current()
    {
        string? path = null;
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Control Panel\Desktop");
            path = key?.GetValue("WallPaper") as string;
        }
        catch (Exception)
        {
            return null;
        }

        if (string.IsNullOrWhiteSpace(path) || !System.IO.File.Exists(path))
        {
            return null;
        }

        if (!string.Equals(path, _loadedPath, StringComparison.OrdinalIgnoreCase))
        {
            _loadedPath = path;
            _loaded = Load(path!);
        }

        return _loaded;
    }

    private static ImageSource? Load(string path)
    {
        try
        {
            var bitmap = new BitmapImage();
            bitmap.BeginInit();
            bitmap.CacheOption = BitmapCacheOption.OnLoad;
            bitmap.CreateOptions = BitmapCreateOptions.IgnoreImageCache;
            bitmap.DecodePixelWidth = 1600;
            bitmap.UriSource = new Uri(path, UriKind.Absolute);
            bitmap.EndInit();
            bitmap.Freeze();
            return bitmap;
        }
        catch (Exception)
        {
            return null;
        }
    }
}
